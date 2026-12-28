using Yarp.ReverseProxy.Transforms;

namespace Kiss.Bff.Config
{
    /// <summary>
    /// The Objects proxies (afdelingen, groepen, vacs, logboek) use one shared token. Without restriction a
    /// user with only read rights on, for example, afdelingen could use any HTTP method and any path to also
    /// modify or delete other objects. This guard only allows the combinations that the frontend uses.
    /// </summary>
    internal static class ObjectsApiRequestGuard
    {
        internal static bool IsAllowed(string route, string method, string? path, bool allowObjectById, params string[] allowedMethods)
        {
            if (!allowedMethods.Contains(method, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            var normalized = (path ?? "").TrimEnd('/');
            var objectsPath = $"/api/{route}/api/v2/objects";

            return normalized.Equals(objectsPath, StringComparison.OrdinalIgnoreCase) || AllowAnyId(normalized);

            bool AllowAnyId(string p) =>
                allowObjectById
                && p.StartsWith(objectsPath + "/", StringComparison.OrdinalIgnoreCase)
                && Guid.TryParseExact(p[(objectsPath.Length + 1)..], "D", out _);
        }

        /// <summary>
        /// Returns false and sets 404 on the response if the request is not allowed; YARP then does not
        /// forward the request.
        /// </summary>
        internal static bool TryAllow(RequestTransformContext context, string route, bool allowObjectById, params string[] allowedMethods)
        {
            var request = context.HttpContext.Request;
            if (IsAllowed(route, request.Method, request.Path.Value, allowObjectById, allowedMethods))
            {
                return true;
            }

            context.HttpContext.Response.StatusCode = StatusCodes.Status404NotFound;
            return false;
        }
    }
}
