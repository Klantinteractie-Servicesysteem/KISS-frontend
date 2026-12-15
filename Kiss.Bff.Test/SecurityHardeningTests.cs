using System.Net;
using System.Security.Claims;
using System.Text;
using Kiss.Bff.Config;
using Kiss.Bff.Extern.Elasticsearch;
using Kiss.Bff.Extern.Pabc;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace Kiss.Bff.Test
{
    /// <summary>
    /// Regression tests for the remaining findings of GHSA-9pg6-5mm7-3mm2 (items 7-13).
    /// </summary>
    [TestClass]
    public class SecurityHardeningTests
    {
        // ---------- item 7: PABC fail-closed ----------

        private static bool AddPabc(Dictionary<string, string?> settings)
            => new ServiceCollection().AddPabcClient(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());

        [TestMethod]
        public void Pabc_NothingConfigured_MeansPabcIsOff()
        {
            Assert.IsFalse(AddPabc(new()));
            Assert.IsFalse(AddPabc(new() { ["PABC_BASE_URL"] = "", ["PABC_API_KEY"] = "  " }));
        }

        [TestMethod]
        public void Pabc_FullyConfigured_IsOn()
        {
            Assert.IsTrue(AddPabc(new() { ["PABC_BASE_URL"] = "https://pabc.example", ["PABC_API_KEY"] = "key" }));
        }

        [TestMethod]
        public void Pabc_PartiallyConfigured_FailsStartupInsteadOfFallingBackToIdpRoles()
        {
            Assert.ThrowsException<InvalidOperationException>(() => AddPabc(new() { ["PABC_BASE_URL"] = "https://pabc.example" }));
            Assert.ThrowsException<InvalidOperationException>(() => AddPabc(new() { ["PABC_API_KEY"] = "key" }));
        }

        [TestMethod]
        [DataRow("not a url")]
        [DataRow("ftp://pabc.example")]
        [DataRow("/relative")]
        public void Pabc_InvalidBaseUrl_FailsStartup(string baseUrl)
        {
            Assert.ThrowsException<InvalidOperationException>(() => AddPabc(new() { ["PABC_BASE_URL"] = baseUrl, ["PABC_API_KEY"] = "key" }));
        }

        // ---------- item 8: PABC receives the functional roles ----------

        private static readonly string[] KnownRoles = ["Redacteur", "Beheerder", "Klantcontactmedewerker", "Kennisbank"];

        [TestMethod]
        public void PabcRoleClaims_ReplacesIdpRolesButKeepsThemAsFunctionalRoles()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "KCC-team-A"), new Claim(ClaimTypes.Role, "Zaken-lezer")], "test");

            PabcRoleClaims.Apply(identity, new HashSet<string> { "Klantcontactmedewerker" }, KnownRoles);

            CollectionAssert.AreEquivalent(new[] { "Klantcontactmedewerker" }, identity.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray());
            CollectionAssert.AreEquivalent(new[] { "KCC-team-A", "Zaken-lezer" }, identity.FindAll(PabcConfig.FunctionalRoleClaimType).Select(c => c.Value).ToArray());
        }

        [TestMethod]
        public void PabcRoleClaims_IsIdempotentForFunctionalRoles()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "KCC-team-A")], "test");
            PabcRoleClaims.Apply(identity, new HashSet<string>(), KnownRoles);
            PabcRoleClaims.Apply(identity, new HashSet<string>(), KnownRoles);

            Assert.AreEqual(1, identity.FindAll(PabcConfig.FunctionalRoleClaimType).Count());
        }

        private sealed class CapturingHandler : HttpMessageHandler
        {
            public string? Body { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"results\":[]}", Encoding.UTF8, "application/json") };
            }
        }

        [TestMethod]
        public async Task PabcClient_AfterLogin_SendsFunctionalRolesAndNotTheKissRoles()
        {
            var handler = new CapturingHandler();
            var client = new PabcClient(new HttpClient(handler) { BaseAddress = new Uri("https://pabc.example/") }, Mock.Of<ILogger<PabcClient>>());

            // as the user looks after logging in
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Klantcontactmedewerker")], "test");
            identity.AddClaim(new Claim(PabcConfig.FunctionalRoleClaimType, "KCC-team-A"));

            await client.GetApplicationRolesPerEntityTypeAsync(new ClaimsPrincipal(identity));

            StringAssert.Contains(handler.Body, "KCC-team-A");
            Assert.IsFalse(handler.Body!.Contains("Klantcontactmedewerker"));
        }

        [TestMethod]
        public async Task PabcClient_AtLogin_UsesTheRoleClaimsOfTheIdentityProvider()
        {
            var handler = new CapturingHandler();
            var client = new PabcClient(new HttpClient(handler) { BaseAddress = new Uri("https://pabc.example/") }, Mock.Of<ILogger<PabcClient>>());

            await client.GetKissApplicationRolesAsync(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "KCC-team-A")], "test")));

            StringAssert.Contains(handler.Body, "KCC-team-A");
        }

        [TestMethod]
        public async Task PabcClient_AfterLogin_WithoutStoredFunctionalRoles_DeniesAndDoesNotSendTheKissRoles()
        {
            var handler = new CapturingHandler();
            var client = new PabcClient(new HttpClient(handler) { BaseAddress = new Uri("https://pabc.example/") }, Mock.Of<ILogger<PabcClient>>());

            // e.g. a cookie from before the claim existed: only KISS roles
            var result = await client.GetApplicationRolesPerEntityTypeAsync(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Klantcontactmedewerker")], "test")));

            Assert.IsNull(result);
            Assert.IsNull(handler.Body, "PABC must not be called with KISS roles");
        }

        // ---------- item 10: Objects proxies ----------

        [TestMethod]
        public void ObjectsGuard_AfdelingenAndGroepen_OnlyAllowReadingTheList()
        {
            Assert.IsTrue(ObjectsApiRequestGuard.IsAllowed("afdelingen", "GET", "/api/afdelingen/api/v2/objects", false, "GET"));
            Assert.IsTrue(ObjectsApiRequestGuard.IsAllowed("afdelingen", "GET", "/api/afdelingen/api/v2/objects/", false, "GET"));

            foreach (var method in new[] { "POST", "PUT", "PATCH", "DELETE" })
                Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("afdelingen", method, "/api/afdelingen/api/v2/objects", false, "GET"), method);

            Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("afdelingen", "GET", "/api/afdelingen/api/v2/objects/11111111-1111-1111-1111-111111111111", false, "GET"));
            Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("afdelingen", "GET", "/api/afdelingen/api/v2/objecttypes", false, "GET"));
            Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("afdelingen", "GET", "/api/afdelingen/api/v2/objects/search", false, "GET"));
            Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("afdelingen", "GET", "/api/afdelingen/api/v1/objects", false, "GET"));
        }

        [TestMethod]
        public void ObjectsGuard_Vacs_AllowsOnlyObjectsAndObjectById()
        {
            string[] methods = ["GET", "POST", "PUT", "DELETE"];
            Assert.IsTrue(ObjectsApiRequestGuard.IsAllowed("vacs", "PUT", "/api/vacs/api/v2/objects/11111111-1111-1111-1111-111111111111", true, methods));
            Assert.IsTrue(ObjectsApiRequestGuard.IsAllowed("vacs", "DELETE", "/api/vacs/api/v2/objects/11111111-1111-1111-1111-111111111111", true, methods));
            Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("vacs", "PATCH", "/api/vacs/api/v2/objects/11111111-1111-1111-1111-111111111111", true, methods));
            Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("vacs", "GET", "/api/vacs/api/v2/objects/not-a-guid", true, methods));
            Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("vacs", "GET", "/api/vacs/api/v2/objects/11111111-1111-1111-1111-111111111111/extra", true, methods));
        }

        [TestMethod]
        public void ObjectsGuard_RouteMustMatch()
        {
            Assert.IsFalse(ObjectsApiRequestGuard.IsAllowed("groepen", "GET", "/api/afdelingen/api/v2/objects", false, "GET"));
        }

        // ---------- item 11: open redirect ----------

        [TestMethod]
        [DataRow("/zaken/123", "/zaken/123")]
        [DataRow("/zaken/123?zaaksysteemId=a%20b", "/zaken/123?zaaksysteemId=a%20b")]
        [DataRow("/", "/")]
        public void SafeRedirect_AllowsLocalPaths(string input, string expected)
        {
            Assert.AreEqual(expected, AuthenticationSetupExtensions.GetSafeRedirectPath(input));
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("https://evil.example")]
        [DataRow("//evil.example")]
        [DataRow("/\\evil.example")]
        [DataRow("/%5Cevil.example")]
        [DataRow("/%2F/evil.example")]
        [DataRow("/\t/evil.example")]
        [DataRow("/%09/evil.example")]
        [DataRow("/\n/evil.example")]
        [DataRow("evil.example")]
        [DataRow("/a/../b")]
        [DataRow("/a\\b")]
        public void SafeRedirect_FallsBackToRootForEverythingElse(string? input)
        {
            Assert.AreEqual("/", AuthenticationSetupExtensions.GetSafeRedirectPath(input));
        }

        // ---------- item 13: Elasticsearch TLS ----------

        [TestMethod]
        public void ElasticTls_VerifiesUnlessExplicitlyDisabled()
        {
            Assert.IsTrue(ElasticTlsSettings.ShouldVerify(null));
            Assert.IsTrue(ElasticTlsSettings.ShouldVerify(""));
            Assert.IsTrue(ElasticTlsSettings.ShouldVerify("true"));
            Assert.IsTrue(ElasticTlsSettings.ShouldVerify("nonsense"));
            Assert.IsFalse(ElasticTlsSettings.ShouldVerify("false"));
            Assert.IsFalse(ElasticTlsSettings.ShouldVerify(" FALSE "));

            Assert.IsNull(ElasticTlsSettings.CreateHandler(null).ServerCertificateCustomValidationCallback);
            Assert.IsNotNull(ElasticTlsSettings.CreateHandler("false").ServerCertificateCustomValidationCallback);
        }
    }
}
