namespace Kiss.Bff.Extern.Elasticsearch
{
    /// <summary>
    /// Decides whether the TLS certificate of Elasticsearch is validated, based on the
    /// <c>ELASTIC_SSL_VERIFY</c> setting.
    /// </summary>
    /// <remarks>
    /// The code is secure by default: it validates unless the setting is explicitly "false". The default that
    /// applies in a Helm installation is <c>settings.elastic.sslVerify</c> in the chart (<c>false</c>, because
    /// Elasticsearch is often internal with a self-signed certificate), which is passed on as
    /// <c>ELASTIC_SSL_VERIFY</c>. Without the chart, set the environment variable to "false" to turn validation off.
    /// </remarks>
    internal static class ElasticTlsSettings
    {
        /// <summary>
        /// True unless <paramref name="setting"/> is "false" (case-insensitive, surrounding spaces ignored).
        /// A missing, empty or unrecognised value therefore means: validate the certificate.
        /// </summary>
        internal static bool ShouldVerify(string? setting) => !string.Equals(setting?.Trim(), "false", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Creates the primary handler for the Elasticsearch <see cref="HttpClient"/>. Only when
        /// <see cref="ShouldVerify"/> is false does it accept any server certificate.
        /// </summary>
        internal static HttpClientHandler CreateHandler(string? setting)
        {
            var handler = new HttpClientHandler();
            if (!ShouldVerify(setting))
            {
                handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
            }
            return handler;
        }
    }
}
