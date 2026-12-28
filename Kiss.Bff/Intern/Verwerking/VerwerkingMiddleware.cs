using System.Security.Claims;
using Kiss.Bff.Beheer.Data;

namespace Kiss.Bff.Beheer.Verwerking
{
    public static class VerwerkingMiddleware
    {
        public static IServiceCollection AddVerwerkingMiddleware(this IServiceCollection services) => services.AddScoped<IKissHttpClientMiddleware, VerwerkingsHttpClientMiddleware>();

        public class VerwerkingsHttpClientMiddleware : IKissHttpClientMiddleware
        {
            private readonly BeheerDbContext _db;
            private readonly ClaimsPrincipal _user;
            private readonly ILogger<VerwerkingsHttpClientMiddleware> _logger;

            public VerwerkingsHttpClientMiddleware(BeheerDbContext db, ClaimsPrincipal user, ILogger<VerwerkingsHttpClientMiddleware> logger)
            {
                _db = db;
                _user = user;
                _logger = logger;
            }

            public bool IsEnabled(string? clusterId) => true;

            public async Task<HttpResponseMessage> SendAsync(SendRequestMessageAsync next, HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var result = await next(request, cancellationToken);

                // no need to log unsuccessful calls
                if (!result.IsSuccessStatusCode) return result;

                try
                {
                    var apiEndpoint = new UriBuilder(request.RequestUri!)
                    {
                        // query string could contain sensitive data
                        Query = string.Empty
                    }.Uri.ToString();

                    var querySummary = SummarizeQuery(request.RequestUri!.Query);
                    if (querySummary.Length > 0) apiEndpoint += "?" + querySummary;

                    var userId = _user?.GetId();
                    var logging = new VerwerkingsLog { ApiEndpoint = apiEndpoint, Method = request.Method.Method, UserId = userId };
                    await _db.AddAsync(logging, cancellationToken);
                    await _db.SaveChangesAsync(cancellationToken);
                }
                // the request should not fail if we can't log (for now)
                catch (Exception e)
                {
                    _logger.LogError(e, "Could not save VerwerkingsLog");
                }

                return result;
            }

            // Parameters whose value is a case/document URL (no personal data) and that we want
            // to see again so we can check which case was requested.
            private static readonly HashSet<string> LoggedValueKeys = new(StringComparer.OrdinalIgnoreCase) { "zaak", "informatieobject" };

            /// <summary>
            /// Records WHICH parameters were used (so that, for example, a search on BSN is visible),
            /// but not their value, unless it is a case URL.
            /// </summary>
            internal static string SummarizeQuery(string? query)
            {
                if (string.IsNullOrEmpty(query)) return string.Empty;

                var parsed = System.Web.HttpUtility.ParseQueryString(query);
                var parts = new List<string>();

                foreach (var key in parsed.AllKeys.Where(k => !string.IsNullOrEmpty(k)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    parts.Add(LoggedValueKeys.Contains(key!) ? $"{key}={parsed[key]}" : key!);
                }

                return string.Join("&", parts);
            }
        }
    }
}
