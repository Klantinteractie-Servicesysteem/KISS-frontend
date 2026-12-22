using System.Text.Json;
using Kiss.Bff.Extern.Pabc;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

namespace Kiss.Bff.Extern.ZaakGerichtWerken.Zaaksysteem
{
    [ApiController]
    public class ZaaksysteemController(
        RegistryConfig registryConfig,
        ILogger<ZaaksysteemController> logger,
        ZaaksysteemClient zaaksysteemClient,
        PabcClient? pabcClient = null) : ControllerBase
    {

        /// <summary>
        /// Haalt zakenlijst op, verrijkt met zaaktype details.
        /// Wanneer PABC geconfigureerd is, worden zaken gefilterd op toegestane zaaktypes.
        /// </summary>
        [HttpGet("api/zaken/zaken")]
        public async Task<IActionResult> GetZakenList([FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
        {
            var config = registryConfig.GetRegistrySystem(systemIdentifier)?.ZaaksysteemRegistry;
            if (config == null) return LogAndReturnConfigError(systemIdentifier);

            try
            {
                var zakenUrl = $"{config.ZakenBaseUrl.TrimEnd('/')}/zaken{Request.QueryString.Value ?? ""}";
                var zakenResponse = await zaaksysteemClient.GetAsync<ZakenPaginatedResponse>(zakenUrl, User, config, cancellationToken);

                var zaaktypeByUrl = await FetchZaaktypenAsync(config, zakenResponse.Results, cancellationToken);

                // PABC filtering alleen als PABC geconfigureerd is én dit zaaksysteem PABC gebruikt
                var allowedZaaktypenIds = pabcClient != null && config.UsePabc
                    ? await GetAllowedZaaktypenIdsAsync(cancellationToken)
                    : null;

                var enrichedZaken = EnrichAndFilterZaken(zakenResponse.Results, zaaktypeByUrl, allowedZaaktypenIds);
                zakenResponse.Results = enrichedZaken;

                if (allowedZaaktypenIds != null)
                {
                    // The zaaksysteem paginates before the PABC filter. Count/next/previous then also refer to
                    // the hidden cases and would reveal their existence. Therefore we recalculate count
                    // and do not pass on pagination links.
                    zakenResponse.Count = enrichedZaken.Count;
                    zakenResponse.Next = null;
                    zakenResponse.Previous = null;
                }

                return Ok(zakenResponse);
            }
            catch (ZaaksysteemException ex)
            {
                logger.LogError(ex, "Fout bij ophalen van zaken");
                return new ContentResult
                {
                    StatusCode = (int?)ex.StatusCode ?? 502,
                    Content = ex.ResponseBody,
                    ContentType = ex.ContentType
                };
            }
        }

        /// <summary>
        /// Haalt een enkele zaak op, verrijkt met zaaktype en controleert PABC toegang.
        /// </summary>
        [HttpGet("api/zaken/zaken/{uuid:guid}")]
        public async Task<IActionResult> GetSingleZaak(Guid uuid, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
        {
            var config = registryConfig.GetRegistrySystem(systemIdentifier)?.ZaaksysteemRegistry;
            if (config == null) return LogAndReturnConfigError(systemIdentifier);

            try
            {
                var zaakUrl = $"{config.ZakenBaseUrl.TrimEnd('/')}/zaken/{uuid}";
                var zaak = await zaaksysteemClient.GetAsync<ZaakResource>(zaakUrl, User, config, cancellationToken);

                var zaaktypeUrl = $"{config.CatalogiBaseUrl.TrimEnd('/')}/zaaktypen/{zaak.Zaaktype.TrimEnd('/').Split('/').Last()}";
                var zaaktype = await zaaksysteemClient.GetAsync<ZaaktypeResource>(zaaktypeUrl, User, config, cancellationToken);

                // PABC toegangscontrole alleen als PABC geconfigureerd is én dit zaaksysteem PABC gebruikt
                if (pabcClient != null && config.UsePabc)
                {
                    var allowedZaaktypenIds = await GetAllowedZaaktypenIdsAsync(cancellationToken);
                    if (zaaktype.Omschrijving == null || !allowedZaaktypenIds.Contains(zaaktype.Omschrijving))
                    {
                        return Problem(title: "Geen toegang", detail: "U heeft geen toegang tot dit zaaktype.", statusCode: 403);
                    }
                }

                zaak.ZaaktypeDetails = zaaktype;
                return Ok(zaak);
            }
            catch (ZaaksysteemException ex)
            {
                logger.LogError(ex, "Fout bij ophalen van zaak");
                return new ContentResult
                {
                    StatusCode = (int?)ex.StatusCode ?? 502,
                    Content = ex.ResponseBody,
                    ContentType = ex.ContentType
                };
            }
        }

        // There are deliberately NO catch-all routes ({**path}) any more. Only the routes below that the
        // frontend actually uses are forwarded, each with a PABC check on the
        // zaaktype of the associated case. A new path is therefore closed by default.

        /// <summary>
        /// Status of a case. Access follows the zaaktype of the case the status belongs to.
        /// The status is fetched once: its zaak is needed for the PABC check, and the same response is returned
        /// to the caller (so unlike the other routes this one does not proxy a second request).
        /// </summary>
        [HttpGet("api/zaken/statussen/{uuid:guid}")]
        public async Task<IActionResult> GetStatus(Guid uuid, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
        {
            var config = registryConfig.GetRegistrySystem(systemIdentifier)?.ZaaksysteemRegistry;
            if (config == null) return LogAndReturnConfigError(systemIdentifier);

            try
            {
                // 1. fetch the status
                var status = await zaaksysteemClient.GetAsync<JsonElement>($"{config.ZakenBaseUrl.TrimEnd('/')}/statussen/{uuid}", User, config, cancellationToken);

                // 2. check the zaaktype of the zaak the status belongs to
                if (IsPabcActive(config) && await CheckZaakAccessAsync(config, GetZaakIdOfStatus(status), cancellationToken) is { } noAccess)
                {
                    return noAccess;
                }

                // 3. return what we already fetched
                return Ok(status);
            }
            catch (ZaaksysteemException ex)
            {
                return ZaaksysteemErrorResult(ex);
            }
        }

        private static Guid? GetZaakIdOfStatus(JsonElement status)
            => status.ValueKind == JsonValueKind.Object
               && status.TryGetProperty("zaak", out var zaak)
               && zaak.ValueKind == JsonValueKind.String
               && ZaaksysteemUrls.TryGetResourceId(zaak.GetString(), "zaken", out var zaakId)
                ? zaakId
                : null;

        /// <summary>
        /// Rollen of a case. Only retrievable per case (?zaak=&lt;url&gt;); searching by, for example, BSN across
        /// all cases is not forwarded.
        /// </summary>
        [HttpGet("api/zaken/rollen")]
        public Task<IActionResult> GetRollen(
            [FromQuery(Name = "zaak")] StringValues zaak,
            [FromQuery(Name = "page")] StringValues page,
            [FromHeader(Name = "systemIdentifier")] string systemIdentifier,
            CancellationToken cancellationToken)
            => AuthorizeAndProxyZaakListAsync(systemIdentifier, "rollen", zaak, page, cancellationToken);

        /// <summary>
        /// Zaakinformatieobjecten of a case. Only retrievable per case (?zaak=&lt;url&gt;).
        /// </summary>
        [HttpGet("api/zaken/zaakinformatieobjecten")]
        public Task<IActionResult> GetZaakInformatieObjecten(
            [FromQuery(Name = "zaak")] StringValues zaak,
            [FromQuery(Name = "page")] StringValues page,
            [FromHeader(Name = "systemIdentifier")] string systemIdentifier,
            CancellationToken cancellationToken)
            => AuthorizeAndProxyZaakListAsync(systemIdentifier, "zaakinformatieobjecten", zaak, page, cancellationToken);

        /// <summary>
        /// Statustype from the catalogi API (contains no personal data and is not case-bound).
        /// </summary>
        [HttpGet("api/catalogi/statustypen/{uuid:guid}")]
        public Task<IActionResult> GetStatustype(Guid uuid, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => AuthorizeAndProxyAsync(systemIdentifier, "catalogi", $"statustypen/{uuid}", query: "", getZaakId: null, cancellationToken);

        /// <summary>
        /// Metadata of a document, retrieved in the context of a case. Access follows the zaaktype of that case.
        /// </summary>
        [HttpGet("api/zaken/{zaakId:guid}/documenten/{documentId:guid}")]
        public Task<IActionResult> GetDocument(Guid zaakId, Guid documentId, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => AuthorizeAndProxyAsync(systemIdentifier, "documenten", $"enkelvoudiginformatieobjecten/{documentId}", query: "",
                config => GetZaakIdIfDocumentBelongsToZaakAsync(config, zaakId, documentId, cancellationToken), cancellationToken);

        /// <summary>
        /// Download of a document, in the context of a case. Same access control as the metadata.
        /// </summary>
        [HttpGet("api/zaken/{zaakId:guid}/documenten/{documentId:guid}/download")]
        public Task<IActionResult> GetDocumentDownload(Guid zaakId, Guid documentId, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => AuthorizeAndProxyAsync(systemIdentifier, "documenten", $"enkelvoudiginformatieobjecten/{documentId}/download", query: "",
                config => GetZaakIdIfDocumentBelongsToZaakAsync(config, zaakId, documentId, cancellationToken), cancellationToken);

        #region Zaken ophalen en verrijken

        /// <summary>
        /// Haalt zaaktype details op uit catalogi voor alle unieke zaaktype URLs in de zakenlijst.
        /// Gebruikt GetOrDefaultAsync: als een zaaktype niet opgehaald kan worden, wordt het overgeslagen.
        /// </summary>
        private async Task<Dictionary<string, ZaaktypeResource>> FetchZaaktypenAsync(
            ZaaksysteemRegistry config, List<ZaakResource> zaken, CancellationToken cancellationToken)
        {
            var zaaktypeUrls = zaken
                .Select(z => z.Zaaktype)
                .Distinct()
                .ToList();

            var result = new Dictionary<string, ZaaktypeResource>();
            var catalogiBaseUrl = config.CatalogiBaseUrl.TrimEnd('/');

            var tasks = zaaktypeUrls.Select(async zaaktypeUrl =>
            {
                var uuid = zaaktypeUrl.TrimEnd('/').Split('/').Last();
                var url = $"{catalogiBaseUrl}/zaaktypen/{uuid}";
                var zaaktype = await zaaksysteemClient.GetOrDefaultAsync<ZaaktypeResource>(url, User, config, cancellationToken);
                return (zaaktypeUrl, zaaktype);
            });

            var resolved = await Task.WhenAll(tasks);

            foreach (var (zaaktypeUrl, zaaktype) in resolved)
            {
                if (zaaktype != null)
                {
                    result[zaaktypeUrl] = zaaktype;
                }
            }

            return result;
        }

        private static List<ZaakResource> EnrichAndFilterZaken(
            List<ZaakResource> zaken, Dictionary<string, ZaaktypeResource> zaaktypeByUrl,
            IReadOnlySet<string>? allowedZaaktypenIds)
        {
            var result = new List<ZaakResource>();

            foreach (var zaak in zaken)
            {
                if (!zaaktypeByUrl.TryGetValue(zaak.Zaaktype, out var zaaktype)) continue;

                // PABC toegangscontrole/filtering: skip zaken waarvan het zaaktype niet is toegestaan
                if (allowedZaaktypenIds != null)
                {
                    if (zaaktype.Omschrijving == null || !allowedZaaktypenIds.Contains(zaaktype.Omschrijving))
                        continue;
                }

                zaak.ZaaktypeDetails = zaaktype;
                result.Add(zaak);
            }

            return result;
        }

        #endregion

        #region PABC

        private async Task<IReadOnlySet<string>> GetAllowedZaaktypenIdsAsync(CancellationToken cancellationToken)
        {
            var response = await pabcClient!.GetApplicationRolesPerEntityTypeAsync(User, cancellationToken);

            if (response?.Results == null)
            {
                return new HashSet<string>();
            }

            // case-sensitive matching (default comparer)
            var allowedZaaktypen = new HashSet<string>();

            foreach (var result in response.Results)
            {
                if (result.EntityType?.Type?.Equals("zaaktype", StringComparison.OrdinalIgnoreCase) != true)
                    continue;

                var hasMatchingRole = result.ApplicationRoles.Any(role =>
                    role.Name.Equals(PabcConfig.KlantContactMedewerkerZaaktypeFilterRole, StringComparison.OrdinalIgnoreCase) &&
                    role.Application.Equals(PabcConfig.ApplicationName, StringComparison.OrdinalIgnoreCase));

                if (hasMatchingRole && result.EntityType.Id is not null)
                {
                    allowedZaaktypen.Add(result.EntityType.Id);
                }
            }

            return allowedZaaktypen;
        }

        #endregion

        #region Generic proxy

        private static readonly HashSet<string> AllowedScopedListQueryKeys = new(StringComparer.Ordinal) { "zaak", "page" };

        /// <summary>
        /// For lists that may only be retrieved per case (rollen, zaakinformatieobjecten).
        /// The request is only proxied when it asks for exactly one valid zaak; the user must then be
        /// allowed to see the zaaktype of that zaak (checked in <see cref="AuthorizeAndProxyAsync"/>).
        /// </summary>
        private Task<IActionResult> AuthorizeAndProxyZaakListAsync(string systemIdentifier, string path, StringValues zaak, StringValues page, CancellationToken cancellationToken)
        {
            var error = TryBuildZaakScopedQuery(Request.Query.Keys, zaak, page, out var zaakId, out var forwardedQuery);
            if (error != null)
            {
                return Task.FromResult<IActionResult>(Problem(title: "Ongeldig verzoek", detail: error, statusCode: 400));
            }

            // The zaak is already known from the query, so no lookup is needed to find out which zaak this belongs to.
            Task<Guid?> GetZaakId(ZaaksysteemRegistry _) => Task.FromResult<Guid?>(zaakId);

            return AuthorizeAndProxyAsync(systemIdentifier, "zaken", path, forwardedQuery, GetZaakId, cancellationToken);
        }

        /// <summary>
        /// Validates the query string of a zaak-scoped list request and builds the query that is sent to the zaaksysteem.
        /// Nothing from the original query is forwarded as-is: only <c>zaak</c> and <c>page</c> are accepted, and the
        /// forwarded query is rebuilt from the validated values (so no other filter, such as a BSN, can be added).
        /// </summary>
        /// <returns>An error message for the client if the query is invalid; otherwise <c>null</c>.</returns>
        private static string? TryBuildZaakScopedQuery(IEnumerable<string> queryKeys, StringValues zaak, StringValues page, out Guid zaakId, out string forwardedQuery)
        {
            zaakId = Guid.Empty;
            forwardedQuery = "";

            // 1. Exactly one parameter 'zaak', which must be the URL of a zaak, and no parameters other than 'zaak' and 'page'.
            //    Model binding only gives us the two known parameters, so the other keys are checked on the raw query.
            var hasOnlyAllowedKeys = queryKeys.All(AllowedScopedListQueryKeys.Contains);

            if (!hasOnlyAllowedKeys || zaak.Count != 1 || !ZaaksysteemUrls.TryGetResourceId(zaak[0], "zaken", out zaakId))
            {
                return "Geef precies één geldige zaak-URL op via de parameter 'zaak'.";
            }

            forwardedQuery = "?zaak=" + Uri.EscapeDataString(zaak[0]!);

            // 2. The parameter 'page' is optional, but if present it must be a single positive number.
            //    (an empty StringValues means the parameter was not given)
            if (page.Count > 0)
            {
                if (page.Count != 1 || !int.TryParse(page[0], out var pageNumber) || pageNumber < 1)
                {
                    return "Ongeldige waarde voor 'page'.";
                }

                forwardedQuery += "&page=" + pageNumber;
            }

            return null;
        }

        /// <summary>
        /// Forwards a GET to the zaaksysteem. When PABC is active it is first determined which case
        /// the requested result belongs to (<paramref name="getZaakId"/>), and the zaaktype of that case must be allowed.
        /// If it cannot be determined which case it belongs to (<paramref name="getZaakId"/> returns <c>null</c>), access is denied.
        /// Pass <c>null</c> for <paramref name="getZaakId"/> for resources that are not bound to a case: no PABC check is done.
        /// </summary>
        private async Task<IActionResult> AuthorizeAndProxyAsync(
            string systemIdentifier,
            string apiType,
            string relativePath,
            string query,
            Func<ZaaksysteemRegistry, Task<Guid?>>? getZaakId,
            CancellationToken cancellationToken)
        {
            var config = registryConfig.GetRegistrySystem(systemIdentifier)?.ZaaksysteemRegistry;
            if (config == null) return LogAndReturnConfigError(systemIdentifier);

            if (getZaakId != null && IsPabcActive(config))
            {
                try
                {
                    var noAccess = await CheckZaakAccessAsync(config, await getZaakId(config), cancellationToken);
                    if (noAccess != null) return noAccess;
                }
                catch (ZaaksysteemException ex)
                {
                    return ZaaksysteemErrorResult(ex);
                }
            }

            var baseUrl = GetBaseUrlForApiType(config, apiType);

            return new ProxyResult(() =>
            {
                var url = $"{baseUrl.TrimEnd('/')}/{relativePath}{query}";
                var message = new HttpRequestMessage(HttpMethod.Get, url);
                config.ApplyHeaders(message.Headers, User);
                return message;
            });
        }

        private bool IsPabcActive(ZaaksysteemRegistry config) => pabcClient != null && config.UsePabc;

        /// <summary>
        /// Checks that the user's PABC rights allow the zaaktype of the given zaak.
        /// Returns <c>null</c> if access is allowed, otherwise the result to return (403). No zaak (<c>null</c>) means no access.
        /// Throws <see cref="ZaaksysteemException"/> if the zaaksysteem cannot be queried.
        /// </summary>
        private async Task<IActionResult?> CheckZaakAccessAsync(ZaaksysteemRegistry config, Guid? zaakId, CancellationToken cancellationToken)
        {
            if (zaakId == null)
            {
                return NoAccess();
            }

            var allowedZaaktypenIds = await GetAllowedZaaktypenIdsAsync(cancellationToken);

            return await IsZaakAllowedAsync(config, zaakId.Value, allowedZaaktypenIds, cancellationToken) ? null : NoAccess();
        }

        /// <summary>Passes the error response of the zaaksysteem on to the caller.</summary>
        private ContentResult ZaaksysteemErrorResult(ZaaksysteemException ex)
        {
            logger.LogError(ex, "Fout bij controleren van toegang");
            return new ContentResult
            {
                StatusCode = (int?)ex.StatusCode ?? 502,
                Content = ex.ResponseBody,
                ContentType = ex.ContentType
            };
        }

        private async Task<bool> IsZaakAllowedAsync(ZaaksysteemRegistry config, Guid zaakId, IReadOnlySet<string> allowedZaaktypenIds, CancellationToken cancellationToken)
        {
            var zaak = await zaaksysteemClient.GetAsync<ZaakResource>($"{config.ZakenBaseUrl.TrimEnd('/')}/zaken/{zaakId}", User, config, cancellationToken);
            var zaaktypeUrl = $"{config.CatalogiBaseUrl.TrimEnd('/')}/zaaktypen/{zaak.Zaaktype.TrimEnd('/').Split('/').Last()}";
            var zaaktype = await zaaksysteemClient.GetAsync<ZaaktypeResource>(zaaktypeUrl, User, config, cancellationToken);
            return zaaktype.Omschrijving != null && allowedZaaktypenIds.Contains(zaaktype.Omschrijving);
        }

        /// <summary>
        /// The caller names the case the document is requested for, so only the zaaktype of THAT case is checked by PABC.
        /// That is only safe if the document really belongs to that case: otherwise any document id could be
        /// combined with a case the user is allowed to see. We check this with one call: the zaakinformatieobjecten
        /// of the case must contain the document. Returns the case id if so, and null (= no access) if not.
        /// </summary>
        private async Task<Guid?> GetZaakIdIfDocumentBelongsToZaakAsync(ZaaksysteemRegistry config, Guid zaakId, Guid documentId, CancellationToken cancellationToken)
        {
            var zaakUrl = $"{config.ZakenBaseUrl.TrimEnd('/')}/zaken/{zaakId}";

            var infoObjecten = await zaaksysteemClient.GetAsync<List<ZaakInformatieObjectResource>>(
                $"{config.ZakenBaseUrl.TrimEnd('/')}/zaakinformatieobjecten?zaak={Uri.EscapeDataString(zaakUrl)}", User, config, cancellationToken);

            var isLinked = infoObjecten.Any(infoObject =>
                ZaaksysteemUrls.TryGetResourceId(infoObject.InformatieObject, "enkelvoudiginformatieobjecten", out var linkedDocumentId)
                && linkedDocumentId == documentId);

            return isLinked ? zaakId : null;
        }

        private ObjectResult NoAccess() => Problem(title: "Geen toegang", detail: "U heeft geen toegang tot dit zaaktype.", statusCode: 403);

        private ObjectResult LogAndReturnConfigError(string systemIdentifier)
        {
            var sanitizedSystemIdentifier = systemIdentifier.Replace("\n", "").Replace("\r", "").Replace("\t", "");
            logger.LogError("Geen zaaksysteem gevonden voor ZaaksysteemId {ZaaksysteemId}",
                sanitizedSystemIdentifier[..(sanitizedSystemIdentifier.Length < 15 ? sanitizedSystemIdentifier.Length - 1 : 15)] + "...");
            return Problem(
                title: "Configuratieprobleem",
                detail: "Geen zaaksysteem gevonden voor ZaaksysteemId " + systemIdentifier,
                statusCode: 500
            );
        }

        private static string GetBaseUrlForApiType(ZaaksysteemRegistry config, string apiType)
        {
            return apiType switch
            {
                "zaken" => config.ZakenBaseUrl,
                "catalogi" => config.CatalogiBaseUrl,
                "documenten" => config.DocumentenBaseUrl,
                _ => throw new ArgumentException($"Unknown API type: {apiType}", nameof(apiType))
            };
        }

        #endregion
    }
}
