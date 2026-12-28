namespace Kiss.Bff.Extern.ZaakGerichtWerken.Zaaksysteem
{
    internal static class ZaaksysteemUrls
    {
        /// <summary>
        /// Reads the id from a zaaksysteem resource URL, for example
        /// <c>https://host/zaken/api/v1/zaken/{guid}</c>. Only a strictly valid URL is accepted:
        /// http(s), no query, fragment or user info, and the last path segment is a GUID that directly follows
        /// <paramref name="resourceSegment"/>. This way an access check on this id cannot be
        /// bypassed with a URL that points to a different resource upstream.
        /// </summary>
        internal static bool TryGetResourceId(string? url, string resourceSegment, out Guid id)
        {
            id = Guid.Empty;

            // Zaaksysteem resource URLs never contain dot segments, backslashes or percent-encoding.
            // Uri normalises those away, but the original text is sometimes still forwarded; better to reject.
            if (url == null || url.Contains("..") || url.Contains('\\') || url.Contains('%'))
            {
                return false;
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return false;
            }

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }
            
            if (!string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                return false;
            }

            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2)
            {
                return false;
            }

            if (!string.Equals(segments[^2], resourceSegment, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return Guid.TryParse(segments[^1], out id);
        }
    }
}
