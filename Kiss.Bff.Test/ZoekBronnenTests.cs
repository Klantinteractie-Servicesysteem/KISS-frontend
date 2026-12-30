using System.Text.Json;
using Kiss.Bff.Beheer.Data;
using Kiss.Bff.Extern.Elasticsearch;
using Kiss.Bff.Intern.Zoeken;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Moq;
using RichardSzalay.MockHttp;

namespace Kiss.Bff.Test
{
    [TestClass]
    public class ZoekBronnenTests : TestHelper
    {
        [TestInitialize]
        public void Initialize()
        {
            InitializeDatabase();
        }

        private static ZoekBronnenController CreateController(BeheerDbContext context)
        {
            var http = new MockHttpMessageHandler();
            http.When(HttpMethod.Get, "https://elasticsearch.example.com/search-*/_field_caps*")
                .Respond("application/json", JsonSerializer.Serialize(new
                {
                    indices = new[] { "search-kennisbank", "search-vac", "search-smoelenboek" },
                    fields = new Dictionary<string, object>(),
                }));
            var httpClient = http.ToHttpClient();
            httpClient.BaseAddress = new Uri("https://elasticsearch.example.com");

            var service = new ElasticsearchService(
                httpClient,
                new MemoryCache(new MemoryCacheOptions()),
                _ => false,
                _ => true,
                null!,
                new Mock<IConfiguration>().Object,
                Mock.Of<ISearchPrecisionProvider>(),
                Mock.Of<ISearchSourceWeightProvider>());

            return new ZoekBronnenController(context, service);
        }

        private async Task Seed(params (string index, double weight)[] weights)
        {
            using var context = new BeheerDbContext(_dbContextOptions);
            context.ZoekBronInstellingen.AddRange(weights.Select(w => new ZoekBronInstelling { Index = w.index, Weight = w.weight }));
            await context.SaveChangesAsync();
        }

        private async Task<Dictionary<string, double>> Stored()
        {
            using var context = new BeheerDbContext(_dbContextOptions);
            return await context.ZoekBronInstellingen.ToDictionaryAsync(x => x.Index, x => x.Weight);
        }

        private async Task<IActionResult> Put(ZoekBronWeightModel[] model)
        {
            using var context = new BeheerDbContext(_dbContextOptions);
            return await CreateController(context).Put(model, CancellationToken.None);
        }

        [TestMethod]
        public async Task Put_InsertsAndUpdatesWeights()
        {
            await Seed(("search-vac", 2));

            var result = await Put([new("search-vac", 3), new("search-kennisbank", 0.5)]);

            Assert.IsInstanceOfType(result, typeof(NoContentResult));
            CollectionAssert.AreEquivalent(
                new Dictionary<string, double> { ["search-vac"] = 3, ["search-kennisbank"] = 0.5 },
                await Stored());
        }

        [TestMethod]
        public async Task Put_StoresSourcesAtDefaultWeight()
        {
            await Seed(("search-vac", 2), ("search-kennisbank", 3));

            var result = await Put([new("search-vac", SearchSourceWeight.Default), new("search-kennisbank", 3)]);

            Assert.IsInstanceOfType(result, typeof(NoContentResult));
            CollectionAssert.AreEquivalent(
                new Dictionary<string, double> { ["search-vac"] = SearchSourceWeight.Default, ["search-kennisbank"] = 3 },
                await Stored());
        }

        [TestMethod]
        public async Task Put_RemovesSourcesThatAreNotInTheRequest()
        {
            await Seed(("search-vac", 2), ("search-kennisbank", 3), ("search-deleted", 4));

            var result = await Put([new("search-vac", 2)]);

            Assert.IsInstanceOfType(result, typeof(NoContentResult));
            CollectionAssert.AreEquivalent(new Dictionary<string, double> { ["search-vac"] = 2 }, await Stored());
        }

        [TestMethod]
        public async Task Put_WithUnknownSource_ReturnsConflictAndKeepsStoredWeights()
        {
            await Seed(("search-vac", 2));

            var result = await Put([new("search-unknown", 2)]);

            Assert.IsInstanceOfType(result, typeof(ConflictObjectResult));
            CollectionAssert.AreEquivalent(new Dictionary<string, double> { ["search-vac"] = 2 }, await Stored());
        }

        [TestMethod]
        public void UniqueSources_RejectsDuplicateIndices()
        {
            var attribute = new UniqueSourcesAttribute();

            Assert.IsFalse(attribute.IsValid(new[] { new ZoekBronWeightModel("search-vac", 2), new ZoekBronWeightModel("search-vac", 3) }));
            Assert.IsTrue(attribute.IsValid(new[] { new ZoekBronWeightModel("search-vac", 2), new ZoekBronWeightModel("search-kennisbank", 2) }));
        }

        [TestMethod]
        public void UniqueSources_RejectsNullEntries()
        {
            var attribute = new UniqueSourcesAttribute();

            Assert.IsFalse(attribute.IsValid(new ZoekBronWeightModel[] { null! }));
        }

        [TestMethod]
        public async Task Put_WithWeightOutOfRange_ReturnsBadRequestAndKeepsStoredWeights()
        {
            await Seed(("search-vac", 2));

            var invalidRequests = new[]
            {
                new[] { new ZoekBronWeightModel("search-kennisbank", SearchSourceWeight.Max + 1) },
                new[] { new ZoekBronWeightModel("search-kennisbank", SearchSourceWeight.Min / 2) },
            };

            foreach (var request in invalidRequests)
            {
                var result = await Put(request);

                Assert.IsInstanceOfType(result, typeof(BadRequestObjectResult));
                CollectionAssert.AreEquivalent(new Dictionary<string, double> { ["search-vac"] = 2 }, await Stored());
            }
        }
    }
}
