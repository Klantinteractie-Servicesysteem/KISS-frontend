using Kiss.Bff.Beheer.Data;
using Kiss.Bff.Intern.Zoeken;
using Microsoft.EntityFrameworkCore;

namespace Kiss.Bff.Extern.Elasticsearch
{
    /// <summary>
    /// How strict a global search is, on a scale of 1 (loose, high recall) to 11 (strict, high precision).
    /// The scale mimics the "precision tuning" of Elastic App Search, which KISS no longer uses.
    /// </summary>
    public static class SearchPrecision
    {
        public const int Min = 1;
        public const int Max = 11;

        // Level 7 matches the query that was hardcoded before this setting existed.
        public const int Default = 7;

        public static bool IsValid(int precision) => precision is >= Min and <= Max;

        public static SearchPrecisionSettings For(int precision)
        {
            var level = IsValid(precision) ? precision : Default;
            return level switch
            {
                // Terms may be spread over different fields, so the query is built per term.
                1 => new("1", Fuzzy: true, TermsInSameField: false, FieldSuffixes.All),
                2 => new("49%", Fuzzy: true, TermsInSameField: false, FieldSuffixes.All),
                3 => new("2<-50%", Fuzzy: true, TermsInSameField: false, FieldSuffixes.All),
                4 => new("3<75%", Fuzzy: true, TermsInSameField: false, FieldSuffixes.All),
                5 => new("4<-1", Fuzzy: true, TermsInSameField: false, FieldSuffixes.All),
                6 => new("100%", Fuzzy: true, TermsInSameField: false, FieldSuffixes.All),
                7 => new("100%", Fuzzy: true, TermsInSameField: true, FieldSuffixes.All),
                8 => new("100%", Fuzzy: false, TermsInSameField: true, FieldSuffixes.All),
                9 => new("100%", Fuzzy: false, TermsInSameField: true, [.. FieldSuffixes.All.Except([".prefix", ".delimiter"])]),
                10 => new("100%", Fuzzy: false, TermsInSameField: true, ["", ".stem"]),
                _ => new("100%", Fuzzy: false, TermsInSameField: true, [""]),
            };
        }
    }

    /// <param name="MinimumShouldMatch">Elasticsearch minimum_should_match for the search terms.</param>
    /// <param name="Fuzzy">Whether typos are tolerated (also applies to the suggestions).</param>
    /// <param name="TermsInSameField">True: all terms must be found in one field (best_fields). False: every term is matched on its own against all fields.</param>
    /// <param name="AllowedFieldSuffixes">Subfield suffixes ("" is the field itself) that are searched.</param>
    public record SearchPrecisionSettings(string MinimumShouldMatch, bool Fuzzy, bool TermsInSameField, string[] AllowedFieldSuffixes)
    {
        public bool IsFieldAllowed(string fieldName)
        {
            var suffix = FieldSuffixes.All.Where(s => s.Length > 0 && fieldName.EndsWith(s, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(s => s.Length)
                .FirstOrDefault("");
            return AllowedFieldSuffixes.Contains(suffix);
        }
    }

    internal static class FieldSuffixes
    {
        public static readonly string[] All = ["", ".stem", ".joined", ".delimiter", ".prefix"];
    }

    public interface ISearchPrecisionProvider
    {
        Task<int> GetPrecision(CancellationToken cancellationToken);
    }

    public class SearchPrecisionProvider(BeheerDbContext context) : ISearchPrecisionProvider
    {
        public async Task<int> GetPrecision(CancellationToken cancellationToken)
        {
            var stored = await context.ZoekInstellingen
                .AsNoTracking()
                .Where(x => x.Id == ZoekInstelling.SingletonId)
                .Select(x => (int?)x.Precision)
                .FirstOrDefaultAsync(cancellationToken);

            return stored is { } p && SearchPrecision.IsValid(p) ? p : SearchPrecision.Default;
        }
    }
}
