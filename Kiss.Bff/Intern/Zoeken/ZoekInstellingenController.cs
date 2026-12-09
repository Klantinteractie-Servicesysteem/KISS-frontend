using Kiss.Bff.Beheer.Data;
using Kiss.Bff.Config.Permissions;
using Kiss.Bff.Extern.Elasticsearch;
using Microsoft.AspNetCore.Mvc;

namespace Kiss.Bff.Intern.Zoeken
{
    [Route("api/zoekinstellingen/precisie")]
    [ApiController]
    public class ZoekInstellingenController(BeheerDbContext context, ISearchPrecisionProvider precisionProvider) : ControllerBase
    {
        [HttpGet]
        [RequirePermission(RequirePermissionTo.zoekinstellingenbeheer)]
        public async Task<ActionResult<ZoekInstellingenModel>> Get(CancellationToken token)
        {
            return new ZoekInstellingenModel(await precisionProvider.GetPrecision(token));
        }

        [HttpPut]
        [RequirePermission(RequirePermissionTo.zoekinstellingenbeheer)]
        public async Task<IActionResult> Put(ZoekInstellingenModel model, CancellationToken token)
        {
            if (!SearchPrecision.IsValid(model.Precision))
            {
                return BadRequest($"Precision moet een geheel getal zijn tussen {SearchPrecision.Min} en {SearchPrecision.Max}.");
            }

            var entity = await context.ZoekInstellingen.FindAsync([ZoekInstelling.SingletonId], token);
            if (entity == null)
            {
                context.ZoekInstellingen.Add(new ZoekInstelling { Precision = model.Precision, DateUpdated = DateTimeOffset.UtcNow });
            }
            else
            {
                entity.Precision = model.Precision;
                entity.DateUpdated = DateTimeOffset.UtcNow;
            }

            await context.SaveChangesAsync(token);
            return NoContent();
        }
    }

    public record ZoekInstellingenModel(int Precision);
}
