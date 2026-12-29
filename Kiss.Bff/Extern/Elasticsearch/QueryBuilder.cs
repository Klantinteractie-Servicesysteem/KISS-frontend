namespace Kiss.Bff.Extern.Elasticsearch
{
    /// <summary>
    /// Builds Elasticsearch query DSL using anonymous objects.
    /// Anonymous objects serialize to JSON exactly as written, with camelCase property names
    /// preserved (System.Text.Json default), making the shape easy to read against ES docs.
    /// </summary>
    internal static class QueryBuilder
    {
        private const int PageSize = 10;

        public static object BuildGlobalSearchQuery(SearchRequest request, string[] fields, string[] excludedSourceFields, int precision = SearchPrecision.Default, IReadOnlyDictionary<string, double>? sourceWeights = null)
        {
            var page = Math.Max(1, request.Page);
            var settings = SearchPrecision.For(precision);

            object MultiMatch(string query, string? minimumShouldMatch)
            {
                var multiMatch = new Dictionary<string, object> { ["query"] = query };
                if (minimumShouldMatch != null) multiMatch["minimum_should_match"] = minimumShouldMatch;
                if (settings.Fuzzy) multiMatch["fuzziness"] = "AUTO";
                multiMatch["type"] = "best_fields";
                multiMatch["fields"] = fields;
                return new { multi_match = multiMatch };
            }

            // terms without letters or digits (e.g. "!") are removed by the analyzers, so they could never match
            var terms = request.Query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Any(char.IsLetterOrDigit))
                .ToArray();
            object shouldBool;
            if (settings.TermsInSameField || terms.Length == 0)
            {
                shouldBool = new { should = new[] { MultiMatch(request.Query, settings.MinimumShouldMatch) } };
            }
            else
            {
                // Every term is matched on its own, so terms can be found in different fields.
                // The analyzers can also drop terms (e.g. stopwords), which makes such a term impossible to match.
                // The level 7 query is therefore an alternative, so a loose level never finds less than level 7.
                shouldBool = new
                {
                    should = new object[]
                    {
                        new
                        {
                            @bool = new
                            {
                                should = terms.Select(t => MultiMatch(t, null)).ToArray(),
                                minimum_should_match = settings.MinimumShouldMatch,
                            }
                        },
                        MultiMatch(request.Query, SearchPrecision.For(SearchPrecision.Default).MinimumShouldMatch),
                    },
                };
            }

            // matches the original App Search template shape:
            //   bool.must.bool.must.[bool.should.[multi_match]]
            var baseQuery = new
            {
                @bool = new
                {
                    must = new
                    {
                        @bool = new
                        {
                            must = new[]
                            {
                                new
                                {
                                    @bool = shouldBool
                                }
                            }
                        }
                    }
                }
            };

            var completion = new Dictionary<string, object>
            {
                ["field"] = "_completion",
                ["skip_duplicates"] = true,
            };
            if (settings.Fuzzy) completion["fuzzy"] = new { };

            // the base boost of 10 applies to every index; sources with their own weight are listed
            // first, so they take precedence over the "*" fallback
            const int BaseIndexBoost = 10;
            var indicesBoost = (sourceWeights ?? new Dictionary<string, double>())
                .Where(kv => kv.Value != SearchSourceWeight.Default)
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => new Dictionary<string, double> { [kv.Key] = kv.Value * BaseIndexBoost })
                .Append(new Dictionary<string, double> { ["*"] = BaseIndexBoost })
                .ToArray();

            return new
            {
                from = (page - 1) * PageSize,
                size = PageSize,
                _source = new { excludes = excludedSourceFields },
                indices_boost = indicesBoost,
                suggest = new
                {
                    suggestions = new
                    {
                        prefix = request.Query,
                        completion
                    }
                },
                query = baseQuery,
            };
        }

        public static object BuildMedewerkerQuery(MedewerkerSearchRequest request)
        {
            var mustClauses = new List<object>();

            if (!string.IsNullOrWhiteSpace(request.Search))
                mustClauses.Add(new
                {
                    simple_query_string = new { query = request.Search, default_operator = "and" }
                });

            if (!string.IsNullOrWhiteSpace(request.FilterField) && !string.IsNullOrWhiteSpace(request.FilterValue))
                // TODO(PC-2385 follow-up): FilterField comes from the request body and is
                // interpolated directly into the ES field name. An authenticated user can pass
                // any field name and probe the smoelenboek index. Constrain to an allowlist of
                // fields the frontend actually uses (e.g. afdelingen, groepen).
                mustClauses.Add(new Dictionary<string, object>
                {
                    ["match"] = new Dictionary<string, string> { [$"{request.FilterField}.enum"] = request.FilterValue }
                });

            return new
            {
                from = 0,
                size = 30,
                sort = new[]
                {
                    new Dictionary<string, object> { ["Smoelenboek.achternaam.enum"] = new { order = "asc" } }
                },
                query = new { @bool = new { must = mustClauses } }
            };
        }

    }
}
