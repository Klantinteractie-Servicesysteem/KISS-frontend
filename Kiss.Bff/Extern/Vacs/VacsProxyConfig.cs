using System.Net.Http.Headers;
using Kiss.Bff.Config;
using Kiss.Bff.Config.Permissions;
using Microsoft.AspNetCore.Authorization;
using Yarp.ReverseProxy.Transforms;

namespace Kiss.Bff.Vacs
{
    public static class VacsExtensions
    {
        public static IServiceCollection AddVacsProxy(this IServiceCollection services, string destination, string token, string objectTypeUrl, string typeVersion)
        {
            return services.AddSingleton(s =>
            {
                var authorizationService = s.GetRequiredService<IAuthorizationService>();
                var policyProvider = s.GetRequiredService<IAuthorizationPolicyProvider>();

                return new VacsProxyConfig(destination, token, objectTypeUrl, typeVersion, authorizationService, policyProvider);
            })
                .AddSingleton<IKissProxyRoute>(s => s.GetRequiredService<VacsProxyConfig>());
        }
    }

    public class VacsProxyConfig : IKissProxyRoute
    {
        private readonly IAuthorizationService _authorizationService;
        private readonly IAuthorizationPolicyProvider _policyProvider;
        private readonly string _token;

        public VacsProxyConfig(string destination, string token, string objectTypeUrl, string typeVersion,
            IAuthorizationService authorizationService,
            IAuthorizationPolicyProvider policyProvider)
        {
            Destination = destination;
            ObjectTypeUrl = objectTypeUrl;
            TypeVersion = string.IsNullOrWhiteSpace(typeVersion) ? "1" : typeVersion;
            _authorizationService = authorizationService;
            _policyProvider = policyProvider;
            _token = token;
        }

        public string Route => "vacs";

        public string Destination { get; }
        public string ObjectTypeUrl { get; }
        public string TypeVersion { get; }
        public RequirePermissionTo[]? RequirePermissions => [RequirePermissionTo.vacsbeheer];

        public ValueTask ApplyRequestTransform(RequestTransformContext context)
        {
            // only the objects endpoints that vac management uses
            if (!ObjectsApiRequestGuard.TryAllow(context, Route, allowObjectById: true,
                    HttpMethods.Get, HttpMethods.Post, HttpMethods.Put, HttpMethods.Delete))
            {
                return new ValueTask();
            }

            ApplyHeaders(context.ProxyRequest.Headers);

            var request = context.HttpContext.Request;
            var isObjectsEndpoint = request.Path.Value?.AsSpan().TrimEnd('/').EndsWith("objects") ?? false;
            if (request.Method == HttpMethods.Get && isObjectsEndpoint)
            {
                context.Query.Collection["type"] = new(ObjectTypeUrl);
            }

            return new ValueTask();
        }

        public void ApplyHeaders(HttpRequestHeaders headers)
        {
            headers.Authorization = new AuthenticationHeaderValue("Token", _token);
            headers.Add("Content-Crs", "EPSG:4326");
        }
    }
}
