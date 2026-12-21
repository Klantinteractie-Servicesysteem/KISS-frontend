using Kiss.Bff.Extern.Pabc;
using Microsoft.AspNetCore.Mvc;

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
        /// </summary>
        [HttpGet("api/zaken/statussen/{uuid:guid}")]
        public Task<IActionResult> GetStatus(Guid uuid, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => AuthorizeAndProxyAsync(systemIdentifier, "zaken", $"statussen/{uuid}", query: "", async config =>
            {
                var status = await zaaksysteemClient.GetAsync<StatusResource>($"{config.ZakenBaseUrl.TrimEnd('/')}/statussen/{uuid}", User, config, cancellationToken);
                return ZaaksysteemUrls.TryGetResourceId(status.Zaak, "zaken", out var zaakId) ? [zaakId] : [];
            }, cancellationToken);

        /// <summary>
        /// Rollen of a case. Only retrievable per case (?zaak=&lt;url&gt;); searching by, for example, BSN across
        /// all cases is not forwarded.
        /// </summary>
        [HttpGet("api/zaken/rollen")]
        public Task<IActionResult> GetRollen([FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => ProxyZaakScopedListAsync(systemIdentifier, "rollen", cancellationToken);

        /// <summary>
        /// Zaakinformatieobjecten of a case. Only retrievable per case (?zaak=&lt;url&gt;).
        /// </summary>
        [HttpGet("api/zaken/zaakinformatieobjecten")]
        public Task<IActionResult> GetZaakInformatieObjecten([FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => ProxyZaakScopedListAsync(systemIdentifier, "zaakinformatieobjecten", cancellationToken);

        /// <summary>
        /// Statustype from the catalogi API (contains no personal data and is not case-bound).
        /// </summary>
        [HttpGet("api/catalogi/statustypen/{uuid:guid}")]
        public Task<IActionResult> GetStatustype(Guid uuid, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => AuthorizeAndProxyAsync(systemIdentifier, "catalogi", $"statustypen/{uuid}", query: "", getZaakIds: null, cancellationToken);

        /// <summary>
        /// Metadata of a document. Access follows the zaaktype of all cases the document is linked to.
        /// </summary>
        [HttpGet("api/documenten/enkelvoudiginformatieobjecten/{uuid:guid}")]
        public Task<IActionResult> GetDocument(Guid uuid, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => AuthorizeAndProxyAsync(systemIdentifier, "documenten", $"enkelvoudiginformatieobjecten/{uuid}", query: "",
                config => GetZaakIdsOfDocumentAsync(config, uuid, cancellationToken), cancellationToken);

        /// <summary>
        /// Download of a document. Same access control as the metadata.
        /// </summary>
        [HttpGet("api/documenten/enkelvoudiginformatieobjecten/{uuid:guid}/download")]
        public Task<IActionResult> GetDocumentDownload(Guid uuid, [FromHeader(Name = "systemIdentifier")] string systemIdentifier, CancellationToken cancellationToken)
            => AuthorizeAndProxyAsync(systemIdentifier, "documenten", $"enkelvoudiginformatieobjecten/{uuid}/download", query: "",
                config => GetZaakIdsOfDocumentAsync(config, uuid, cancellationToken), cancellationToken);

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
        private Task<IActionResult> ProxyZaakScopedListAsync(string systemIdentifier, string path, CancellationToken cancellationToken)
        {
            var error = TryBuildZaakScopedQuery(Request.Query, out var zaakId, out var forwardedQuery);
            if (error != null)
            {
                return Task.FromResult<IActionResult>(Problem(title: "Ongeldig verzoek", detail: error, statusCode: 400));
            }

            // The zaak is already known from the query, so no lookup is needed to find out which zaak this belongs to.
            Task<IReadOnlyCollection<Guid>> GetZaakIds(ZaaksysteemRegistry _) => Task.FromResult<IReadOnlyCollection<Guid>>([zaakId]);

            return AuthorizeAndProxyAsync(systemIdentifier, "zaken", path, forwardedQuery, GetZaakIds, cancellationToken);
        }

        /// <summary>
        /// Validates the query string of a zaak-scoped list request and builds the query that is sent to the zaaksysteem.
        /// Nothing from the original query is forwarded as-is: only <c>zaak</c> and <c>page</c> are accepted, and the
        /// forwarded query is rebuilt from the validated values (so no other filter, such as a BSN, can be added).
        /// </summary>
        /// <returns>An error message for the client if the query is invalid; otherwise <c>null</c>.</returns>
        private static string? TryBuildZaakScopedQuery(IQueryCollection query, out Guid zaakId, out string forwardedQuery)
        {
            zaakId = Guid.Empty;
            forwardedQuery = "";

            // 1. Exactly one parameter 'zaak', which must be the URL of a zaak, and no parameters other than 'zaak' and 'page'.
            var hasOnlyAllowedKeys = query.Keys.All(AllowedScopedListQueryKeys.Contains);
            var hasSingleZaak = query.TryGetValue("zaak", out var zaakValues) && zaakValues.Count == 1;

            if (!hasOnlyAllowedKeys || !hasSingleZaak || !ZaaksysteemUrls.TryGetResourceId(zaakValues[0], "zaken", out zaakId))
            {
                return "Geef precies één geldige zaak-URL op via de parameter 'zaak'.";
            }

            forwardedQuery = "?zaak=" + Uri.EscapeDataString(zaakValues[0]!);

            // 2. The parameter 'page' is optional, but if present it must be a single positive number.
            if (query.TryGetValue("page", out var pageValues))
            {
                if (pageValues.Count != 1 || !int.TryParse(pageValues[0], out var page) || page < 1)
                {
                    return "Ongeldige waarde voor 'page'.";
                }

                forwardedQuery += "&page=" + page;
            }

            return null;
        }

        /// <summary>
        /// Forwards a GET to the zaaksysteem. When PABC is active it is first determined which cases
        /// the requested result belongs to, and the zaaktype of ALL those cases must be allowed.
        /// If it cannot be determined which case it belongs to, access is denied.
        /// </summary>
        private async Task<IActionResult> AuthorizeAndProxyAsync(
            string systemIdentifier,
            string apiType,
            string relativePath,
            string query,
            Func<ZaaksysteemRegistry, Task<IReadOnlyCollection<Guid>>>? getZaakIds,
            CancellationToken cancellationToken)
        {
            var config = registryConfig.GetRegistrySystem(systemIdentifier)?.ZaaksysteemRegistry;
            if (config == null) return LogAndReturnConfigError(systemIdentifier);

            if (getZaakIds != null && pabcClient != null && config.UsePabc)
            {
                try
                {
                    var zaakIds = await getZaakIds(config);
                    var allowedZaaktypenIds = await GetAllowedZaaktypenIdsAsync(cancellationToken);

                    if (zaakIds.Count == 0)
                    {
                        return NoAccess();
                    }

                    foreach (var zaakId in zaakIds.Distinct())
                    {
                        if (!await IsZaakAllowedAsync(config, zaakId, allowedZaaktypenIds, cancellationToken))
                        {
                            return NoAccess();
                        }
                    }
                }
                catch (ZaaksysteemException ex)
                {
                    logger.LogError(ex, "Fout bij controleren van toegang");
                    return new ContentResult
                    {
                        StatusCode = (int?)ex.StatusCode ?? 502,
                        Content = ex.ResponseBody,
                        ContentType = ex.ContentType
                    };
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

        private async Task<bool> IsZaakAllowedAsync(ZaaksysteemRegistry config, Guid zaakId, IReadOnlySet<string> allowedZaaktypenIds, CancellationToken cancellationToken)
        {
            var zaak = await zaaksysteemClient.GetAsync<ZaakResource>($"{config.ZakenBaseUrl.TrimEnd('/')}/zaken/{zaakId}", User, config, cancellationToken);
            var zaaktypeUrl = $"{config.CatalogiBaseUrl.TrimEnd('/')}/zaaktypen/{zaak.Zaaktype.TrimEnd('/').Split('/').Last()}";
            var zaaktype = await zaaksysteemClient.GetAsync<ZaaktypeResource>(zaaktypeUrl, User, config, cancellationToken);
            return zaaktype.Omschrijving != null && allowedZaaktypenIds.Contains(zaaktype.Omschrijving);
        }

        /// <summary>
        /// Finds the cases a document is linked to. The document itself does not know its case; the relation
        /// is in the zaakinformatieobjecten of the zaaksysteem. We use the URL that the
        /// document register itself returns, so that the link matches the setup of the zaaksysteem.
        /// </summary>
        private async Task<IReadOnlyCollection<Guid>> GetZaakIdsOfDocumentAsync(ZaaksysteemRegistry config, Guid documentId, CancellationToken cancellationToken)
        {
            var document = await zaaksysteemClient.GetAsync<InformatieObjectResource>(
                $"{config.DocumentenBaseUrl.TrimEnd('/')}/enkelvoudiginformatieobjecten/{documentId}", User, config, cancellationToken);

            if (string.IsNullOrWhiteSpace(document.Url)) return [];

            var infoObjecten = await zaaksysteemClient.GetAsync<List<ZaakInformatieObjectResource>>(
                $"{config.ZakenBaseUrl.TrimEnd('/')}/zaakinformatieobjecten?informatieobject={Uri.EscapeDataString(document.Url)}", User, config, cancellationToken);

            var ids = new List<Guid>();
            foreach (var infoObject in infoObjecten)
            {
                // a case we cannot trace means: no access
                if (!ZaaksysteemUrls.TryGetResourceId(infoObject.Zaak, "zaken", out var zaakId)) return [];
                ids.Add(zaakId);
            }

            return ids;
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
