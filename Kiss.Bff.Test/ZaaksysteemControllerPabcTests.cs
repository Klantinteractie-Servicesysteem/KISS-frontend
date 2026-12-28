using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Kiss.Bff.Beheer.Verwerking;
using Kiss.Bff.Config;
using Kiss.Bff.Extern;
using Kiss.Bff.Extern.Pabc;
using Kiss.Bff.Extern.ZaakGerichtWerken.Zaaksysteem;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;

namespace Kiss.Bff.Test
{
    /// <summary>
    /// Regression tests for GHSA-9pg6-5mm7-3mm2: the zaaksysteem routes must not bypass the PABC zaaktype check.
    /// </summary>
    [TestClass]
    public class ZaaksysteemControllerPabcTests
    {
        private const string Zrc = "https://zrc.example/zaken/api/v1";
        private const string Ztc = "https://ztc.example/catalogi/api/v1";
        private const string Drc = "https://drc.example/documenten/api/v1";

        private static readonly Guid AllowedZaak = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid HiddenZaak = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid AllowedType = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid HiddenType = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly Guid Doc = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid Status = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static string ZaakUrl(Guid id) => $"{Zrc}/zaken/{id}";

        private sealed class FakeHandler : HttpMessageHandler
        {
            public Dictionary<string, string> Responses { get; } = new();
            public List<string> Requests { get; } = new();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri!.AbsoluteUri;
                Requests.Add(url);
                if (Responses.TryGetValue(url, out var body))
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
            }
        }

        private static FakeHandler CreateZaaksysteem()
        {
            var h = new FakeHandler();
            h.Responses[ZaakUrl(AllowedZaak)] = JsonSerializer.Serialize(new { url = ZaakUrl(AllowedZaak), zaaktype = $"{Ztc}/zaaktypen/{AllowedType}" });
            h.Responses[ZaakUrl(HiddenZaak)] = JsonSerializer.Serialize(new { url = ZaakUrl(HiddenZaak), zaaktype = $"{Ztc}/zaaktypen/{HiddenType}" });
            h.Responses[$"{Ztc}/zaaktypen/{AllowedType}"] = JsonSerializer.Serialize(new { omschrijving = "LAB toegestaan" });
            h.Responses[$"{Ztc}/zaaktypen/{HiddenType}"] = JsonSerializer.Serialize(new { omschrijving = "LAB geheim" });
            return h;
        }

        private static PabcClient CreatePabcClient(FakeHandler? handler = null)
        {
            var body = JsonSerializer.Serialize(new
            {
                results = new[]
                {
                    new
                    {
                        entityType = new { id = "LAB toegestaan", name = "LAB toegestaan", type = "zaaktype" },
                        applicationRoles = new[] { new { name = PabcConfig.KlantContactMedewerkerZaaktypeFilterRole, application = PabcConfig.ApplicationName } }
                    }
                }
            });
            handler ??= new FakeHandler();
            // PABC is called with POST; the fake handler matches on URL
            handler.Responses["https://pabc.example/api/v1/application-roles-per-entity-type"] = body;
            return new PabcClient(new HttpClient(handler) { BaseAddress = new Uri("https://pabc.example/") }, Mock.Of<ILogger<PabcClient>>());
        }

        private static ZaaksysteemController CreateController(FakeHandler zaaksysteem, bool pabcConfigured, string query = "", FakeHandler? pabcHandler = null)
        {
            var registry = new RegistryConfig
            {
                Systemen =
                [
                    new RegistrySystem
                    {
                        Identifier = "sys",
                        ZaaksysteemRegistry = new ZaaksysteemRegistry
                        {
                            ClientId = "client",
                            ClientSecret = "0123456789012345678901234567890123456789",
                            ZakenBaseUrl = Zrc,
                            CatalogiBaseUrl = Ztc,
                            DocumentenBaseUrl = Drc,
                            UsePabc = true
                        }
                    }
                ]
            };

            var factory = new Mock<IHttpClientFactory>();
            factory.Setup(f => f.CreateClient("default")).Returns(() => new HttpClient(zaaksysteem, disposeHandler: false));

            var client = new ZaaksysteemClient(factory.Object, Mock.Of<ILogger<ZaaksysteemClient>>());
            var controller = new ZaaksysteemController(registry, Mock.Of<ILogger<ZaaksysteemController>>(), client, pabcConfigured ? CreatePabcClient(pabcHandler) : null);

            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "KCM")], "test"))
            };
            http.Request.QueryString = new QueryString(query);
            controller.ControllerContext = new ControllerContext { HttpContext = http };
            return controller;
        }

        // what model binding does for [FromQuery(Name = ...)] parameters
        private static Microsoft.Extensions.Primitives.StringValues Q(ZaaksysteemController c, string name)
            => c.Request.Query.TryGetValue(name, out var v) ? v : default;

        private static void AssertForbidden(IActionResult result) => AssertStatus(result, 403);

        private static void AssertStatus(IActionResult result, int status)
        {
            var objectResult = result as ObjectResult;
            Assert.IsNotNull(objectResult, $"Verwacht {status}, kreeg {result.GetType().Name}");
            Assert.AreEqual(status, objectResult.StatusCode);
        }

        // ---------- rollen / zaakinformatieobjecten (claim 1: catch-all without PABC) ----------

        [TestMethod]
        public async Task Rollen_HiddenZaak_IsForbidden()
        {
            var c = CreateController(CreateZaaksysteem(), pabcConfigured: true, $"?zaak={Uri.EscapeDataString(ZaakUrl(HiddenZaak))}");
            AssertForbidden(await c.GetRollen(Q(c, "zaak"), Q(c, "page"), "sys", default));
        }

        [TestMethod]
        public async Task Rollen_AllowedZaak_IsProxiedWithCanonicalQuery()
        {
            var c = CreateController(CreateZaaksysteem(), pabcConfigured: true, $"?zaak={Uri.EscapeDataString(ZaakUrl(AllowedZaak))}&page=2");
            var result = await c.GetRollen(Q(c, "zaak"), Q(c, "page"), "sys", default);

            var proxy = result as ProxyResult;
            Assert.IsNotNull(proxy);
            using var request = proxy.RequestFactory();
            Assert.AreEqual($"{Zrc}/rollen?zaak={Uri.EscapeDataString(ZaakUrl(AllowedZaak))}&page=2", request.RequestUri!.OriginalString);
        }

        [TestMethod]
        public async Task Rollen_SearchByBsnWithoutZaak_IsRejected()
        {
            // the PoC from the advisory: which cases does a citizen have, regardless of zaaktype
            var c = CreateController(CreateZaaksysteem(), pabcConfigured: true, "?betrokkeneIdentificatie__natuurlijkPersoon__inpBsn=999990408");
            AssertStatus(await c.GetRollen(Q(c, "zaak"), Q(c, "page"), "sys", default), 400);
        }

        [TestMethod]
        public async Task Rollen_BsnFilterNextToAllowedZaak_IsNotForwarded()
        {
            var c = CreateController(CreateZaaksysteem(), pabcConfigured: true,
                $"?zaak={Uri.EscapeDataString(ZaakUrl(AllowedZaak))}&betrokkeneIdentificatie__natuurlijkPersoon__inpBsn=999990408");
            var result = await c.GetRollen(Q(c, "zaak"), Q(c, "page"), "sys", default);

            var proxy = result as ProxyResult;
            Assert.IsNotNull(proxy);
            using var request = proxy.RequestFactory();
            // the query is rebuilt from zaak and page only, so the BSN filter never reaches the zaaksysteem
            Assert.AreEqual($"{Zrc}/rollen?zaak={Uri.EscapeDataString(ZaakUrl(AllowedZaak))}&page=1", request.RequestUri!.OriginalString);
        }

        [TestMethod]
        [DataRow("https://zrc.example/zaken/api/v1/zaken/11111111-1111-1111-1111-111111111111?x=1")]
        [DataRow("https://zrc.example/zaken/api/v1/zaken/11111111-1111-1111-1111-111111111111/../22222222-2222-2222-2222-222222222222")]
        [DataRow("https://zrc.example/zaken/api/v1/zaken%2F22222222-2222-2222-2222-222222222222")]
        [DataRow("https://zrc.example/zaken/api/v1/rollen/22222222-2222-2222-2222-222222222222")]
        [DataRow("not-a-url")]
        public async Task Rollen_InvalidZaakUrl_IsRejected(string zaakUrl)
        {
            var c = CreateController(CreateZaaksysteem(), pabcConfigured: true, $"?zaak={Uri.EscapeDataString(zaakUrl)}");
            AssertStatus(await c.GetRollen(Q(c, "zaak"), Q(c, "page"), "sys", default), 400);
        }

        [TestMethod]
        public async Task Zaakinformatieobjecten_HiddenZaak_IsForbidden()
        {
            var c = CreateController(CreateZaaksysteem(), pabcConfigured: true, $"?zaak={Uri.EscapeDataString(ZaakUrl(HiddenZaak))}");
            AssertForbidden(await c.GetZaakInformatieObjecten(Q(c, "zaak"), "sys", default));
        }

        [TestMethod]
        public async Task Rollen_PabcNotConfigured_StillRequiresValidZaak()
        {
            var c = CreateController(CreateZaaksysteem(), pabcConfigured: false, "?betrokkeneIdentificatie__natuurlijkPersoon__inpBsn=999990408");
            AssertStatus(await c.GetRollen(Q(c, "zaak"), Q(c, "page"), "sys", default), 400);
        }

        [TestMethod]
        public async Task Rollen_PabcNotConfigured_ValidZaakIsProxiedWithoutZaaksysteemLookups()
        {
            var zaaksysteem = CreateZaaksysteem();
            var c = CreateController(zaaksysteem, pabcConfigured: false, $"?zaak={Uri.EscapeDataString(ZaakUrl(HiddenZaak))}");
            Assert.IsInstanceOfType<ProxyResult>(await c.GetRollen(Q(c, "zaak"), Q(c, "page"), "sys", default));
            Assert.AreEqual(0, zaaksysteem.Requests.Count);
        }

        // ---------- statussen ----------

        [TestMethod]
        public async Task Status_OfHiddenZaak_IsForbidden()
        {
            var z = CreateZaaksysteem();
            z.Responses[$"{Zrc}/statussen/{Status}"] = JsonSerializer.Serialize(new { zaak = ZaakUrl(HiddenZaak) });
            AssertForbidden(await CreateController(z, true).GetStatus(Status, "sys", default));
        }

        [TestMethod]
        public async Task Status_OfAllowedZaak_IsProxied()
        {
            var z = CreateZaaksysteem();
            z.Responses[$"{Zrc}/statussen/{Status}"] = JsonSerializer.Serialize(new { zaak = ZaakUrl(AllowedZaak), statustype = $"{Ztc}/statustypen/x" });

            var result = await CreateController(z, true).GetStatus(Status, "sys", default) as OkObjectResult;

            // the complete status is returned (the frontend needs statustype), and it is fetched only once
            var status = (System.Text.Json.JsonElement)result!.Value!;
            Assert.AreEqual($"{Ztc}/statustypen/x", status.GetProperty("statustype").GetString());
            Assert.AreEqual(1, z.Requests.Count(r => r.EndsWith($"/statussen/{Status}")));
        }

        // ---------- statustype (not bound to a zaak) ----------

        [TestMethod]
        public async Task Statustype_IsProxiedWithoutAnyPabcOrZaaksysteemCalls()
        {
            var zaaksysteem = CreateZaaksysteem();
            var pabc = new FakeHandler();
            var c = CreateController(zaaksysteem, pabcConfigured: true, pabcHandler: pabc);

            var result = await c.GetStatustype(Guid.NewGuid(), "sys", default);

            Assert.IsInstanceOfType<ProxyResult>(result);
            Assert.AreEqual(0, pabc.Requests.Count, "no PABC call expected");
            Assert.AreEqual(0, zaaksysteem.Requests.Count, "no zaaksysteem lookup expected");
        }

        // ---------- documenten (requested in the context of a zaak) ----------

        /// <summary>The zaaksysteem links the document to the given zaken.</summary>
        private static FakeHandler CreateDocument(params Guid[] linkedZaken)
        {
            var z = CreateZaaksysteem();
            z.Responses[$"{Zrc}/zaakinformatieobjecten?zaak={Uri.EscapeDataString(ZaakUrl(AllowedZaak))}"] = ZaakInformatieObjecten(linkedZaken.Contains(AllowedZaak));
            z.Responses[$"{Zrc}/zaakinformatieobjecten?zaak={Uri.EscapeDataString(ZaakUrl(HiddenZaak))}"] = ZaakInformatieObjecten(linkedZaken.Contains(HiddenZaak));
            return z;
        }

        private static string ZaakInformatieObjecten(bool containsDocument)
            => JsonSerializer.Serialize(containsDocument
                ? new[] { new { informatieobject = $"{Drc}/enkelvoudiginformatieobjecten/{Doc}" } }
                : []);

        [TestMethod]
        public async Task Document_OfHiddenZaak_IsForbidden_ForMetadataAndDownload()
        {
            var z = CreateDocument(HiddenZaak);
            AssertForbidden(await CreateController(z, true).GetDocument(HiddenZaak, Doc, "sys", default));
            AssertForbidden(await CreateController(z, true).GetDocumentDownload(HiddenZaak, Doc, "sys", default));
        }

        [TestMethod]
        public async Task Document_OfAllowedZaak_IsProxied()
        {
            var z = CreateDocument(AllowedZaak);
            Assert.IsInstanceOfType<ProxyResult>(await CreateController(z, true).GetDocument(AllowedZaak, Doc, "sys", default));
            Assert.IsInstanceOfType<ProxyResult>(await CreateController(z, true).GetDocumentDownload(AllowedZaak, Doc, "sys", default));
        }

        [TestMethod]
        public async Task Document_OfHiddenZaak_CannotBeRequestedViaAnAllowedZaak()
        {
            // the user may see AllowedZaak, but the document only belongs to HiddenZaak
            var z = CreateDocument(HiddenZaak);
            AssertForbidden(await CreateController(z, true).GetDocument(AllowedZaak, Doc, "sys", default));
            AssertForbidden(await CreateController(z, true).GetDocumentDownload(AllowedZaak, Doc, "sys", default));
        }

        [TestMethod]
        public async Task Document_LinkedToAllowedAndHiddenZaak_IsAvailableViaTheAllowedZaak()
        {
            var z = CreateDocument(AllowedZaak, HiddenZaak);
            Assert.IsInstanceOfType<ProxyResult>(await CreateController(z, true).GetDocument(AllowedZaak, Doc, "sys", default));
            AssertForbidden(await CreateController(z, true).GetDocument(HiddenZaak, Doc, "sys", default));
        }

        [TestMethod]
        public async Task Document_WithoutAnyZaak_IsForbidden()
        {
            AssertForbidden(await CreateController(CreateDocument(), true).GetDocument(AllowedZaak, Doc, "sys", default));
        }

        // ---------- case list (claim 3: count leaks the total) ----------

        [TestMethod]
        public async Task ZakenList_RecalculatesCountAndDropsPaginationLinks()
        {
            var z = CreateZaaksysteem();
            z.Responses[$"{Zrc}/zaken"] = JsonSerializer.Serialize(new
            {
                count = 2,
                next = "https://zrc.example/zaken/api/v1/zaken?page=2",
                previous = (string?)null,
                results = new object[]
                {
                    new { url = ZaakUrl(AllowedZaak), zaaktype = $"{Ztc}/zaaktypen/{AllowedType}" },
                    new { url = ZaakUrl(HiddenZaak), zaaktype = $"{Ztc}/zaaktypen/{HiddenType}" },
                }
            });

            var result = await CreateController(z, true).GetZakenList("sys", default) as OkObjectResult;
            var page = result?.Value as ZakenListResponse;

            Assert.IsNotNull(page);
            Assert.AreEqual(1, page.Results.Count);
            Assert.AreEqual(1, page.Count);
            var json = JsonSerializer.SerializeToElement(page);
            Assert.IsFalse(json.TryGetProperty("next", out _));
            Assert.IsFalse(json.TryGetProperty("previous", out _));
        }

        [TestMethod]
        public async Task ZakenList_ForwardsOnlyAllowedParameters()
        {
            // expand would inline related cases and their rollen, without a PABC check on those cases
            var z = CreateZaaksysteem();
            const string bsn = "rol__betrokkeneIdentificatie__natuurlijkPersoon__inpBsn=999990408";
            var query = $"?{bsn}&ordering=-startdatum&identificatie=ZAAK%201%26expand%3Drollen&page=2"
                + "&expand=hoofdzaak.rollen,deelzaken.rollen&Expand=rollen&onbekend=1";

            await CreateController(z, true, query).GetZakenList("sys", default);

            var forwarded = new Uri(z.Requests.Single()).Query.TrimStart('?').Split('&');
            CollectionAssert.AreEquivalent(
                new[] { bsn, "ordering=-startdatum", "identificatie=ZAAK%201%26expand%3Drollen", "page=2" },
                forwarded);
        }

        // ---------- URL-helper ----------

        [TestMethod]
        public void TryGetResourceId_AcceptsOnlyStrictResourceUrls()
        {
            Assert.IsTrue(ZaaksysteemUrls.TryGetResourceId(ZaakUrl(AllowedZaak), "zaken", out var id));
            Assert.AreEqual(AllowedZaak, id);
            Assert.IsTrue(ZaaksysteemUrls.TryGetResourceId(ZaakUrl(AllowedZaak) + "/", "zaken", out _));

            Assert.IsFalse(ZaaksysteemUrls.TryGetResourceId(null, "zaken", out _));
            Assert.IsFalse(ZaaksysteemUrls.TryGetResourceId($"{Zrc}/zaken/{AllowedZaak}#x", "zaken", out _));
            Assert.IsFalse(ZaaksysteemUrls.TryGetResourceId($"https://user@zrc.example/zaken/{AllowedZaak}", "zaken", out _));
            Assert.IsFalse(ZaaksysteemUrls.TryGetResourceId($"ftp://zrc.example/zaken/{AllowedZaak}", "zaken", out _));
            Assert.IsFalse(ZaaksysteemUrls.TryGetResourceId($"{Zrc}/rollen/{AllowedZaak}", "zaken", out _));
        }

        // ---------- encoded path guard (claims 2, 5 and B) ----------

        [TestMethod]
        [DataRow("/api/zaken/zaken%2F9203fde7-0000-0000-0000-000000000000")]
        [DataRow("/api/zaken/zaken%2f9203fde7-0000-0000-0000-000000000000")]
        [DataRow("/api/zaken/..%2Fcatalogi/zaaktypen")]
        [DataRow("/api/zaken/rollen%3Fzaak=x")]
        [DataRow("/api/zaken/zaken%252F123")]
        [DataRow("/api/zaken/%2e%2e/zaken")]
        [DataRow("/api/zaken/zaken%5C123")]
        public void EncodedPathGuard_RejectsEncodedSeparators(string rawTarget)
        {
            Assert.IsTrue(EncodedPathGuard.IsForbidden(rawTarget, Uri.UnescapeDataString(rawTarget).Replace("%2F", "%2F")));
        }

        [TestMethod]
        public void EncodedPathGuard_RejectsDotSegmentsAndBackslashInDecodedPath()
        {
            Assert.IsTrue(EncodedPathGuard.IsForbidden("/api/zaken/../x", "/api/zaken/../x"));
            Assert.IsTrue(EncodedPathGuard.IsForbidden("/api/zaken\\x", "/api/zaken\\x"));
        }

        [TestMethod]
        public void EncodedPathGuard_AllowsNormalRequests_AndEncodedCharactersInTheQuery()
        {
            Assert.IsFalse(EncodedPathGuard.IsForbidden("/api/zaken/zaken/11111111-1111-1111-1111-111111111111", "/api/zaken/zaken/11111111-1111-1111-1111-111111111111"));
            Assert.IsFalse(EncodedPathGuard.IsForbidden("/api/zaken/rollen?zaak=https%3A%2F%2Fzrc.example%2Fzaken%2F1", "/api/zaken/rollen"));
        }

        // ---------- processing log (claim 4) ----------

        [TestMethod]
        public void VerwerkingsLog_RecordsWhichParametersWereUsed_ButNotTheirValues()
        {
            var summary = VerwerkingMiddleware.VerwerkingsHttpClientMiddleware.SummarizeQuery(
                "?rol__betrokkeneIdentificatie__natuurlijkPersoon__inpBsn=999990408&ordering=-startdatum");

            Assert.AreEqual("rol__betrokkeneIdentificatie__natuurlijkPersoon__inpBsn&ordering", summary);
            Assert.IsFalse(summary.Contains("999990408"));
        }

        [TestMethod]
        public void VerwerkingsLog_RecordsTheRequestedZaakUrl()
        {
            var summary = VerwerkingMiddleware.VerwerkingsHttpClientMiddleware.SummarizeQuery($"?zaak={Uri.EscapeDataString(ZaakUrl(HiddenZaak))}");
            Assert.AreEqual($"zaak={ZaakUrl(HiddenZaak)}", summary);
        }
    }
}
