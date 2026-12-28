using Microsoft.AspNetCore.Http.Features;

namespace Kiss.Bff.Config
{
    /// <summary>
    /// Rejects API requests whose path contains encoded separators (%2F, %5C, %3F, %23, %2E, %25).
    /// Kestrel does not decode %2F, but a backend system (for example Django/Open Zaak) does.
    /// That allowed a path such as <c>zaken%2F{uuid}</c> to bypass a route with access control. No
    /// legitimate KISS API route needs such characters in the path.
    /// </summary>
    internal static class EncodedPathGuard
    {
        private static readonly string[] ForbiddenSequences = ["%2f", "%5c", "%3f", "%23", "%2e", "%25", "%00"];

        internal static bool IsForbidden(string? rawTarget, string? decodedPath)
        {
            var rawPath = rawTarget ?? "";
            var queryStart = rawPath.IndexOf('?');
            if (queryStart >= 0) rawPath = rawPath[..queryStart];

            if (ForbiddenSequences.Any(s => rawPath.Contains(s, StringComparison.OrdinalIgnoreCase))) return true;

            var path = decodedPath ?? "";
            return path.Contains('\\') || path.Contains('\0') || path.Split('/').Contains("..");
        }

        internal static IApplicationBuilder UseKissEncodedPathGuard(this IApplicationBuilder app)
            => app.Use(async (context, next) =>
            {
                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    var rawTarget = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
                    if (IsForbidden(rawTarget, context.Request.Path.Value))
                    {
                        context.Response.StatusCode = StatusCodes.Status400BadRequest;
                        return;
                    }
                }

                await next();
            });
    }
}
