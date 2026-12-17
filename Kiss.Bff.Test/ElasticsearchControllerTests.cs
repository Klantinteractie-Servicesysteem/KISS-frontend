using System.Net.Http.Json;
using System.Text.Json;
using Kiss.Bff.Extern.Elasticsearch;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Moq;
using RichardSzalay.MockHttp;

namespace Kiss.Bff.Test
{
    [TestClass]
    public class ElasticsearchControllerTests
    {
        private static (ElasticsearchService service, MockHttpMessageHandler http) BuildService(
            bool isKennisbank = false,
            bool isKcm = true,
            string excludedFields = "",
            int precision = SearchPrecision.Default,
            Dictionary<string, double>? sourceWeights = null)
        {
            var configuration = new Mock<IConfiguration>();
            configuration.Setup(c => c["ELASTIC_EXCLUDED_FIELDS_KENNISBANK"]).Returns(excludedFields);
            var precisionProvider = new Mock<ISearchPrecisionProvider>();
            precisionProvider.Setup(p => p.GetPrecision(It.IsAny<CancellationToken>())).ReturnsAsync(precision);
            var weightProvider = new Mock<ISearchSourceWeightProvider>();
            weightProvider.Setup(p => p.GetWeights(It.IsAny<CancellationToken>()))
                .ReturnsAsync(sourceWeights ?? new Dictionary<string, double>());

            var http = new MockHttpMessageHandler();
            var httpClient = http.ToHttpClient();
            httpClient.BaseAddress = new Uri("https://elasticsearch.example.com");

            var service = new ElasticsearchService(
                httpClient,
                new MemoryCache(new MemoryCacheOptions()),
                _ => isKennisbank,
                _ => isKcm,
                null!,
                configuration.Object,
                precisionProvider.Object,
                weightProvider.Object);

            return (service, http);
        }

        private static void RespondToFieldCaps(MockHttpMessageHandler http, params string[] indices) =>
            RespondToFieldCaps(http, indices, new[] { "title", "body_content" });

        private static void RespondToFieldCaps(MockHttpMessageHandler http, string[] indices, string[] fieldNames)
        {
            var fields = fieldNames.ToDictionary(f => f, _ => new Dictionary<string, object> { ["text"] = new { } });
            http.When(HttpMethod.Get, "https://elasticsearch.example.com/search-*/_field_caps*")
                .Respond("application/json", JsonSerializer.Serialize(new { indices, fields }));
        }

        [TestMethod]
        public async Task GlobalSearch_CallsElasticsearch()
        {
            var (service, http) = BuildService();
            RespondToFieldCaps(http, "search-kennisbank", "search-vac");

            var called = false;
            http.When(HttpMethod.Post, "https://elasticsearch.example.com/*/_search")
                .With(_ => { called = true; return true; })
                .Respond("application/json", JsonSerializer.Serialize(new
                {
                    hits = new { total = new { value = 0 }, hits = Array.Empty<object>() }
                }));

            var result = await service.GlobalSearch(new SearchRequest("hello", 1, []), CancellationToken.None);

            Assert.IsTrue(called);
            Assert.IsNotNull(result);
        }

        [TestMethod]
        public async Task GetSources_ReturnsDiscoveredIndices()
        {
            var (service, http) = BuildService();
            RespondToFieldCaps(http, "search-kennisbank", "search-website");

            var result = await service.GetSources(CancellationToken.None);

            Assert.IsNotNull(result);
            CollectionAssert.AreEquivalent(
                new[] { "search-kennisbank", "search-website" },
                result.Select(s => s.Index).ToArray());
            CollectionAssert.AreEquivalent(
                new[] { "kennisbank", "website" },
                result.Select(s => s.Name).ToArray());
        }

        [TestMethod]
        public async Task SearchMedewerkers_CallsSmoelenboekIndex()
        {
            var (service, http) = BuildService();

            var called = false;
            http.When(HttpMethod.Post, "https://elasticsearch.example.com/search-smoelenboek/_search")
                .With(_ => { called = true; return true; })
                .Respond("application/json", JsonSerializer.Serialize(new
                {
                    hits = new { hits = Array.Empty<object>() }
                }));

            var result = await service.SearchMedewerkers(
                new MedewerkerSearchRequest("jan", null, null),
                CancellationToken.None);

            Assert.IsTrue(called);
            Assert.IsNotNull(result);
        }

        [TestMethod]
        public async Task GlobalSearch_KennisbankOnlyUser_ExcludesConfiguredFieldsFromQueryAndSource()
        {
            var (service, http) = BuildService(
                isKennisbank: true,
                isKcm: false,
                excludedFields: "VAC.toelichting,Kennisbank.vertalingen.deskMemo");

            RespondToFieldCaps(http,
                ["search-kennisbank", "search-vac"],
                ["title", "VAC.toelichting", "VAC.toelichting.stem", "Kennisbank.vertalingen.deskMemo", "Kennisbank.naam"]);

            string? capturedBody = null;
            http.When(HttpMethod.Post, "https://elasticsearch.example.com/*/_search")
                .With(req =>
                {
                    capturedBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                    return true;
                })
                .Respond("application/json", JsonSerializer.Serialize(new
                {
                    hits = new { total = new { value = 0 }, hits = Array.Empty<object>() }
                }));

            await service.GlobalSearch(new SearchRequest("test", 1, []), CancellationToken.None);

            Assert.IsNotNull(capturedBody);
            using var doc = JsonDocument.Parse(capturedBody);

            // Excluded fields must not appear in multi_match fields
            var fields = doc.RootElement
                .GetProperty("query").GetProperty("bool").GetProperty("must").GetProperty("bool")
                .GetProperty("must")[0].GetProperty("bool").GetProperty("should")[0]
                .GetProperty("multi_match").GetProperty("fields");
            var fieldList = fields.EnumerateArray().Select(f => f.GetString()!).ToList();
            Assert.IsFalse(fieldList.Any(f => f.StartsWith("VAC.toelichting")), "VAC.toelichting should be excluded from multi_match fields");
            Assert.IsFalse(fieldList.Any(f => f.StartsWith("Kennisbank.vertalingen.deskMemo")), "Kennisbank.vertalingen.deskMemo should be excluded from multi_match fields");
            Assert.IsTrue(fieldList.Any(f => f.StartsWith("title")), "title should remain in multi_match fields");
            Assert.IsTrue(fieldList.Any(f => f.StartsWith("Kennisbank.naam")), "Kennisbank.naam should remain in multi_match fields");

            // Excluded fields must appear in _source.excludes
            var excludes = doc.RootElement.GetProperty("_source").GetProperty("excludes");
            var excludeList = excludes.EnumerateArray().Select(f => f.GetString()!).ToList();
            CollectionAssert.Contains(excludeList, "VAC.toelichting");
            CollectionAssert.Contains(excludeList, "Kennisbank.vertalingen.deskMemo");
        }

        [TestMethod]
        public async Task GlobalSearch_KcmUser_DoesNotExcludeFields()
        {
            var (service, http) = BuildService(
                isKennisbank: false,
                isKcm: true,
                excludedFields: "VAC.toelichting,Kennisbank.vertalingen.deskMemo");

            RespondToFieldCaps(http,
                ["search-kennisbank", "search-vac"],
                ["title", "VAC.toelichting", "Kennisbank.vertalingen.deskMemo"]);

            string? capturedBody = null;
            http.When(HttpMethod.Post, "https://elasticsearch.example.com/*/_search")
                .With(req =>
                {
                    capturedBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                    return true;
                })
                .Respond("application/json", JsonSerializer.Serialize(new
                {
                    hits = new { total = new { value = 0 }, hits = Array.Empty<object>() }
                }));

            await service.GlobalSearch(new SearchRequest("test", 1, []), CancellationToken.None);

            Assert.IsNotNull(capturedBody);
            using var doc = JsonDocument.Parse(capturedBody);

            var fields = doc.RootElement
                .GetProperty("query").GetProperty("bool").GetProperty("must").GetProperty("bool")
                .GetProperty("must")[0].GetProperty("bool").GetProperty("should")[0]
                .GetProperty("multi_match").GetProperty("fields");
            var fieldList = fields.EnumerateArray().Select(f => f.GetString()!).ToList();
            Assert.IsTrue(fieldList.Any(f => f.StartsWith("VAC.toelichting")), "VAC.toelichting should NOT be excluded for KCM users");
            Assert.IsTrue(fieldList.Any(f => f.StartsWith("Kennisbank.vertalingen.deskMemo")), "Kennisbank.vertalingen.deskMemo should NOT be excluded for KCM users");

            var excludes = doc.RootElement.GetProperty("_source").GetProperty("excludes");
            Assert.AreEqual(0, excludes.GetArrayLength(), "_source.excludes should be empty for KCM users");
        }

        [TestMethod]
        public async Task GlobalSearch_UserWithBothRoles_DoesNotExcludeFields()
        {
            var (service, http) = BuildService(
                isKennisbank: true,
                isKcm: true,
                excludedFields: "VAC.toelichting");

            RespondToFieldCaps(http,
                ["search-kennisbank"],
                ["title", "VAC.toelichting"]);

            string? capturedBody = null;
            http.When(HttpMethod.Post, "https://elasticsearch.example.com/*/_search")
                .With(req =>
                {
                    capturedBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                    return true;
                })
                .Respond("application/json", JsonSerializer.Serialize(new
                {
                    hits = new { total = new { value = 0 }, hits = Array.Empty<object>() }
                }));

            await service.GlobalSearch(new SearchRequest("test", 1, []), CancellationToken.None);

            Assert.IsNotNull(capturedBody);
            using var doc = JsonDocument.Parse(capturedBody);

            var fields = doc.RootElement
                .GetProperty("query").GetProperty("bool").GetProperty("must").GetProperty("bool")
                .GetProperty("must")[0].GetProperty("bool").GetProperty("should")[0]
                .GetProperty("multi_match").GetProperty("fields");
            var fieldList = fields.EnumerateArray().Select(f => f.GetString()!).ToList();
            Assert.IsTrue(fieldList.Any(f => f.StartsWith("VAC.toelichting")), "VAC.toelichting should NOT be excluded when user has both roles");

            var excludes = doc.RootElement.GetProperty("_source").GetProperty("excludes");
            Assert.AreEqual(0, excludes.GetArrayLength(), "_source.excludes should be empty when user has both roles");
        }

        private static JsonElement BuildQuery(string query, int? precision, string[]? fields = null)
        {
            var request = new SearchRequest(query, 1, []);
            fields ??= ["title^1"];
            var built = precision is { } p
                ? QueryBuilder.BuildGlobalSearchQuery(request, fields, [], p)
                : QueryBuilder.BuildGlobalSearchQuery(request, fields, []);
            return JsonSerializer.SerializeToElement(built);
        }

        private static JsonElement ShouldBool(JsonElement root) => root
            .GetProperty("query").GetProperty("bool").GetProperty("must").GetProperty("bool")
            .GetProperty("must")[0].GetProperty("bool");

        [TestMethod]
        public void DefaultPrecision_IsLegacyQuery()
        {
            Assert.AreEqual(7, SearchPrecision.Default);

            var root = BuildQuery("foo bar", null);
            var multiMatch = ShouldBool(root).GetProperty("should")[0].GetProperty("multi_match");

            Assert.AreEqual("foo bar", multiMatch.GetProperty("query").GetString());
            Assert.AreEqual("100%", multiMatch.GetProperty("minimum_should_match").GetString());
            Assert.AreEqual("AUTO", multiMatch.GetProperty("fuzziness").GetString());
            Assert.AreEqual("best_fields", multiMatch.GetProperty("type").GetString());
            Assert.IsTrue(root.GetProperty("suggest").GetProperty("suggestions").GetProperty("completion").TryGetProperty("fuzzy", out _));
        }

        [TestMethod]
        public void StrictPrecision_DisablesFuzziness()
        {
            var root = BuildQuery("foo", 8);
            var multiMatch = ShouldBool(root).GetProperty("should")[0].GetProperty("multi_match");

            Assert.IsFalse(multiMatch.TryGetProperty("fuzziness", out _));
            Assert.IsFalse(root.GetProperty("suggest").GetProperty("suggestions").GetProperty("completion").TryGetProperty("fuzzy", out _));
        }

        [TestMethod]
        public void LoosePrecision_MatchesEveryTermSeparately()
        {
            var perTerm = ShouldBool(BuildQuery("foo bar baz", 3)).GetProperty("should")[0].GetProperty("bool");

            var terms = perTerm.GetProperty("should").EnumerateArray()
                .Select(s => s.GetProperty("multi_match").GetProperty("query").GetString())
                .ToArray();
            CollectionAssert.AreEqual(new[] { "foo", "bar", "baz" }, terms);
            Assert.AreEqual("2<-50%", perTerm.GetProperty("minimum_should_match").GetString());
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(3)]
        [DataRow(6)]
        public void LoosePrecision_KeepsLevel7QueryAsAlternative(int precision)
        {
            // stopwords can be dropped by the analyzers, so only the full query is guaranteed to match like level 7
            var alternative = ShouldBool(BuildQuery("de fiets", precision)).GetProperty("should")[1].GetProperty("multi_match");

            Assert.AreEqual("de fiets", alternative.GetProperty("query").GetString());
            Assert.AreEqual("100%", alternative.GetProperty("minimum_should_match").GetString());
            Assert.AreEqual("AUTO", alternative.GetProperty("fuzziness").GetString());
        }

        [TestMethod]
        public void LoosePrecision_IgnoresTermsWithoutLettersOrDigits()
        {
            var perTerm = ShouldBool(BuildQuery("fiets ! bike", 6)).GetProperty("should")[0].GetProperty("bool");

            var terms = perTerm.GetProperty("should").EnumerateArray()
                .Select(s => s.GetProperty("multi_match").GetProperty("query").GetString())
                .ToArray();
            CollectionAssert.AreEqual(new[] { "fiets", "bike" }, terms);
        }

        [TestMethod]
        public void LoosePrecision_WithOnlyPunctuation_UsesFullQuery()
        {
            var should = ShouldBool(BuildQuery("!", 6)).GetProperty("should");

            Assert.AreEqual(1, should.GetArrayLength());
            Assert.AreEqual("!", should[0].GetProperty("multi_match").GetProperty("query").GetString());
        }

        [TestMethod]
        public void NoSourceWeights_KeepsLegacyIndicesBoost()
        {
            var boost = BuildQuery("foo", null).GetProperty("indices_boost");

            Assert.AreEqual("""[{"*":10}]""", boost.GetRawText());
        }

        [TestMethod]
        public void SourceWeights_AreListedBeforeFallback()
        {
            var request = new SearchRequest("foo", 1, []);
            var weights = new Dictionary<string, double>
            {
                ["search-vac"] = 0.5,
                ["search-kennisbank"] = 2,
                ["search-unchanged"] = 1,
            };
            var root = JsonSerializer.SerializeToElement(
                QueryBuilder.BuildGlobalSearchQuery(request, ["title^1"], [], SearchPrecision.Default, weights));

            Assert.AreEqual(
                """[{"search-kennisbank":20},{"search-vac":5},{"*":10}]""",
                root.GetProperty("indices_boost").GetRawText());
        }

        [TestMethod]
        public async Task GlobalSearch_IgnoresWeightsOfUnknownIndices()
        {
            var (service, http) = BuildService(sourceWeights: new()
            {
                ["search-vac"] = 2,
                ["search-deleted"] = 3,
            });
            RespondToFieldCaps(http, "search-vac");

            string? body = null;
            http.When(HttpMethod.Post, "https://elasticsearch.example.com/*/_search")
                .With(r => { body = r.Content!.ReadAsStringAsync().Result; return true; })
                .Respond("application/json", JsonSerializer.Serialize(new
                {
                    hits = new { total = new { value = 0 }, hits = Array.Empty<object>() }
                }));

            await service.GlobalSearch(new SearchRequest("foo", 1, []), CancellationToken.None);

            Assert.IsNotNull(body);
            StringAssert.Contains(body, "\"search-vac\":20");
            Assert.IsFalse(body.Contains("search-deleted"));
        }

        [TestMethod]
        [DataRow(0.1, true)]
        [DataRow(1, true)]
        [DataRow(10, true)]
        [DataRow(0.09, false)]
        [DataRow(10.1, false)]
        [DataRow(double.NaN, false)]
        public void SourceWeight_IsValidWithinRange(double weight, bool expected)
        {
            Assert.AreEqual(expected, SearchSourceWeight.IsValid(weight));
        }

        [TestMethod]
        public void InvalidPrecision_FallsBackToDefault()
        {
            Assert.AreEqual(SearchPrecision.For(SearchPrecision.Default), SearchPrecision.For(0));
            Assert.AreEqual(SearchPrecision.For(SearchPrecision.Default), SearchPrecision.For(12));
            Assert.IsFalse(SearchPrecision.IsValid(0));
            Assert.IsFalse(SearchPrecision.IsValid(12));
        }

        [TestMethod]
        [DataRow(7, new[] { "title", "title.stem", "title.joined", "title.delimiter", "title.prefix" })]
        [DataRow(9, new[] { "title", "title.stem", "title.joined" })]
        [DataRow(10, new[] { "title", "title.stem" })]
        [DataRow(11, new[] { "title" })]
        public void HighPrecision_LimitsSearchedFields(int precision, string[] expected)
        {
            var settings = SearchPrecision.For(precision);
            var all = new[] { "title", "title.stem", "title.joined", "title.delimiter", "title.prefix" };

            CollectionAssert.AreEqual(expected, all.Where(settings.IsFieldAllowed).ToArray());
        }
    }
}
