using Kiss.Bff.Beheer.Data;
using Microsoft.EntityFrameworkCore;

namespace Kiss.Bff.Extern.Elasticsearch
{
    public static class SearchSourceWeight
    {
        public const double Min = 0.1;
        public const double Max = 10;
        public const double Default = 1;

        public static bool IsValid(double weight) => double.IsFinite(weight) && weight >= Min && weight <= Max;
    }

    public interface ISearchSourceWeightProvider
    {
        /// <summary>Weights per index name, only for sources that deviate from the default.</summary>
        Task<IReadOnlyDictionary<string, double>> GetWeights(CancellationToken cancellationToken);
    }

    public class SearchSourceWeightProvider(BeheerDbContext context) : ISearchSourceWeightProvider
    {
        public async Task<IReadOnlyDictionary<string, double>> GetWeights(CancellationToken cancellationToken)
        {
            var stored = await context.ZoekBronInstellingen
                .AsNoTracking()
                .Select(x => new { x.Index, x.Weight })
                .ToListAsync(cancellationToken);

            return stored
                .Where(x => SearchSourceWeight.IsValid(x.Weight) && x.Weight != SearchSourceWeight.Default)
                .ToDictionary(x => x.Index, x => x.Weight, StringComparer.Ordinal);
        }
    }
}
