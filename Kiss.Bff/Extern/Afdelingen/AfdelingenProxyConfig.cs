using System.Net.Http.Headers;
using Kiss.Bff.Config;
using Kiss.Bff.Config.Permissions;
using Yarp.ReverseProxy.Transforms;

namespace Kiss.Bff.Afdelingen
{
    public static class AfdelingenExtensions
    {
        public static IServiceCollection AddAfdelingenProxy(this IServiceCollection services, string destination, string token, string objectTypeUrl, string clientId, string clientSecret)
            => services.AddSingleton<IKissProxyRoute>(new AfdelingenProxyConfig(destination, token, objectTypeUrl, clientId, clientSecret));
    }

    public class AfdelingenProxyConfig : IKissProxyRoute
    {
        private readonly AuthenticationHeaderProvider _authHeaderProvider;

        public AfdelingenProxyConfig(string destination, string token, string objectTypeUrl, string clientId, string clientSecret)
        {
            Destination = destination;
            ObjectTypeUrl = objectTypeUrl;

            _authHeaderProvider = new AuthenticationHeaderProvider(token, clientId, clientSecret);
        }

        public string Route => "afdelingen";

        public string Destination { get; }
        public string ObjectTypeUrl { get; }
        public RequirePermissionTo[]? RequirePermissions => [RequirePermissionTo.afdelingen];


        public ValueTask ApplyRequestTransform(RequestTransformContext context)
        {
            // only read the list of objects; the frontend never writes here
            /*
             * This line addresses finding F in the analysis (item 10, "Objecten proxies").
               
               The problem: the YARP route for /api/afdelingen/{*any} matches every HTTP method and every path under it. Every request is sent upstream with the same shared Objecten token. The old transform only forced type=<afdelingen type> on GET .../objects. Anything else went through untouched. A user whose only right was afdelingen, which is meant to be read-only, could therefore:
               - POST, PUT, PATCH or DELETE objects, including objects of other types that the token can reach.
               - GET api/v2/objects/{uuid} or other endpoints on the same Objecten API, without the type restriction.
               
               What the line does: ObjectsApiRequestGuard.TryAllow(context, Route, allowObjectById: false, HttpMethods.Get) runs first in the transform and allows only GET on the list /api/afdelingen/api/v2/objects. It rejects object-by-id requests too, because the frontend never uses them here. Anything else gets a 404 on the response, and YARP does not forward it. When the guard returns false, the transform exits early with return new ValueTask(). Without that, the code below it would still attach the credentials and rewrite the query.
               
               The same guard is applied to GroepenProxyConfig and LogboekProxyConfig (also GET list only) and to VacsProxyConfig. Vacs allows GET/POST/PUT/DELETE on objects and objects/{guid}, because the vac-beheer screen writes. I did not add type-checking for vacs writes. A user with vacsbeheer can still write other object types if the token allows it, so the token should only have the rights it needs.
               
               This is covered by the ObjectsApiRequestGuard tests in SecurityHardeningTests.cs. It has not been run against a real Objecten API, so a quick check with the afdelingen screen in the frontend is worth doing before release.
             */
            if (!ObjectsApiRequestGuard.TryAllow(context, Route, allowObjectById: false, HttpMethods.Get))
            {
                return new ValueTask();
            }
            else
            {
                ApplyHeaders(context.ProxyRequest.Headers, context.HttpContext.User);
                var request = context.HttpContext.Request;
                var isObjectsEndpoint = request.Path.Value?.AsSpan().TrimEnd('/').EndsWith("objects") ?? false;
                if (request.Method == HttpMethods.Get && isObjectsEndpoint)
                {
                    context.Query.Collection["type"] = new(ObjectTypeUrl);
                }

                return new();
            }
        }

        public void ApplyHeaders(HttpRequestHeaders headers, System.Security.Claims.ClaimsPrincipal user)
        {
            _authHeaderProvider.ApplyAuthorizationHeader(headers, user);
            headers.Add("Content-Crs", "EPSG:4326");
        }
    }
}
