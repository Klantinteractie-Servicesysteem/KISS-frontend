using Kiss.Bff.Beheer.Data;
using Kiss.Bff.Config.Permissions;
using Kiss.Bff.Extern.Elasticsearch;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Kiss.Bff.Intern.Zoeken
{
    [Route("api/zoekinstellingen/bronnen")]
    [ApiController]
    public class ZoekBronnenController(BeheerDbContext context, ElasticsearchService elasticsearchService) : ControllerBase
    {
        [HttpGet]
        [RequirePermission(RequirePermissionTo.zoekinstellingenbeheer)]
        public async Task<ActionResult<ZoekBronModel[]>> Get(CancellationToken token)
        {
            var sources = await elasticsearchService.GetSources(token);
            var stored = await context.ZoekBronInstellingen
                .AsNoTracking()
                .ToDictionaryAsync(x => x.Index, x => x.Weight, StringComparer.Ordinal, token);

            return sources
                .Select(s => new ZoekBronModel(
                    s.Index,
                    s.Name,
                    stored.TryGetValue(s.Index, out var w) && SearchSourceWeight.IsValid(w) ? w : SearchSourceWeight.Default))
                .ToArray();
        }

        [HttpPut]
        [RequirePermission(RequirePermissionTo.zoekinstellingenbeheer)]
        public async Task<IActionResult> Put([UniqueSources] ZoekBronWeightModel[] model, CancellationToken token)
        {
            var knownIndices = (await elasticsearchService.GetSources(token)).Select(s => s.Index).ToHashSet(StringComparer.Ordinal);

            // the available sources can change in Elasticsearch after the page was loaded
            if (model.Any(m => m.Index == null || !knownIndices.Contains(m.Index)))
            {
                return Conflict("Onbekende bron.");
            }
            if (model.Any(m => !SearchSourceWeight.IsValid(m.Weight)))
            {
                return BadRequest($"Het gewicht moet tussen {SearchSourceWeight.Min} en {SearchSourceWeight.Max} liggen.");
            }

            // the request holds the complete set, so it replaces everything that is stored
            var now = DateTimeOffset.UtcNow;
            context.ZoekBronInstellingen.RemoveRange(await context.ZoekBronInstellingen.ToListAsync(token));
            context.ZoekBronInstellingen.AddRange(model.Select(m => new ZoekBronInstelling { Index = m.Index, Weight = m.Weight, DateUpdated = now }));

            await context.SaveChangesAsync(token);
            return NoContent();
        }
    }

    public record ZoekBronModel(string Index, string Name, double Weight);

    public record ZoekBronWeightModel(string Index, double Weight);
}
