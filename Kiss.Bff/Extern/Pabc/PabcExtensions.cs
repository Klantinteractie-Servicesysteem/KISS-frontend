namespace Kiss.Bff.Extern.Pabc
{
    public static class PabcExtensions
    {
        /// <summary>
        /// Registers the PABC service if the required configuration is present.
        /// Returns true if PABC is configured, false otherwise.
        /// </summary>
        public static bool AddPabcClient(this IServiceCollection services, IConfiguration configuration)
        {
            var baseUrl = configuration["PABC_BASE_URL"];
            var apiKey = configuration["PABC_API_KEY"];

            var hasBaseUrl = !string.IsNullOrWhiteSpace(baseUrl);
            var hasApiKey = !string.IsNullOrWhiteSpace(apiKey);

            // Both empty: PABC is not in use.
            if (!hasBaseUrl && !hasApiKey)
            {
                return false;
            }

            // Only one of the two, or an invalid URL: that is a configuration error. We then do not start up,
            // instead of silently falling back to the unfiltered roles of the identity provider.
            if (hasBaseUrl != hasApiKey)
            {
                throw new InvalidOperationException("PABC is onvolledig geconfigureerd: PABC_BASE_URL en PABC_API_KEY moeten beide worden ingevuld, of beide leeg blijven.");
            }

            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException("PABC_BASE_URL is geen geldige http(s)-URL.");
            }

            var trimmedBaseUrl = baseUrl.TrimEnd('/');

            services.AddHttpClient<PabcClient>(client =>
            {
                client.BaseAddress = new Uri(trimmedBaseUrl + "/");
                client.DefaultRequestHeaders.Add("X-API-KEY", apiKey);
            });

            return true;
        }
    }
}
