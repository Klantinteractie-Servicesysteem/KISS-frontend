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
        public async Task<IActionResult> Put(ZoekBronWeightModel[] model, CancellationToken token)
        {
            var knownIndices = (await elasticsearchService.GetSources(token)).Select(s => s.Index).ToHashSet(StringComparer.Ordinal);

            if (model.Any(m => m.Index == null || !knownIndices.Contains(m.Index)))
            {
                return BadRequest("Onbekende bron.");
            }
            if (model.GroupBy(m => m.Index).Any(g => g.Count() > 1))
            {
                return BadRequest("Een bron mag maar één keer voorkomen.");
            }
            if (model.Any(m => !SearchSourceWeight.IsValid(m.Weight)))
            {
                return BadRequest($"Het gewicht moet tussen {SearchSourceWeight.Min} en {SearchSourceWeight.Max} liggen.");
            }

            // the request holds the complete set: sources at the default weight and sources that are no longer known are removed
            var desired = model
                .Where(m => m.Weight != SearchSourceWeight.Default)
                .ToDictionary(m => m.Index, m => m.Weight, StringComparer.Ordinal);

            var existing = await context.ZoekBronInstellingen.ToListAsync(token);
            var now = DateTimeOffset.UtcNow;

            foreach (var entity in existing)
            {
                if (desired.Remove(entity.Index, out var weight))
                {
                    if (entity.Weight != weight)
                    {
                        entity.Weight = weight;
                        entity.DateUpdated = now;
                    }
                }
                else
                {
                    context.ZoekBronInstellingen.Remove(entity);
                }
            }

            foreach (var (index, weight) in desired)
            {
                context.ZoekBronInstellingen.Add(new ZoekBronInstelling { Index = index, Weight = weight, DateUpdated = now });
            }

            await context.SaveChangesAsync(token);
            return NoContent();
        }
    }

    public record ZoekBronModel(string Index, string Name, double Weight);

    public record ZoekBronWeightModel(string Index, double Weight);
}
