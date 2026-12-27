using System;
using System.Security.Cryptography;
using System.Text;

namespace MonsterPouch.Local.Updates
{
    [Serializable]
    public sealed class ContentRelease
    {
        public int schema, minAppCode, maxAppCode;
        public string platform, channel, protocol, content, rules, catalog, catalogSha256;
        public string Identity => protocol + "|" + rules + "|" + content + "|" + catalogSha256;
    }

    // This file is independent of Unity so the trust boundary can be exercised outside the Editor.
    public static class ContentReleasePolicy
    {
        public const string Protocol = "mp-2026-10-27-v20-eronya-rules";
        public const string Rules = "embedded-v1";
        public const string PilotLabel = "eronya-pilot";
        public const string PilotAddress = "eronya/pilot/naturalis";

        public static bool IsHttps(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);

        public static bool IsConfiguredEndpoint(string value)
        {
            if (IsHttps(value)) return true;
#if UNITY_EDITOR
            // Reproducible local QA only; the Android player never accepts cleartext endpoints.
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "http" &&
                (uri.Host == "127.0.0.1" || uri.Host == "[::1]") && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);
#else
            return false;
#endif
        }

        public static bool IsUnderRoot(string value, string root)
        {
            if (!IsConfiguredEndpoint(value) || !IsConfiguredEndpoint(root) || !root.EndsWith("/", StringComparison.Ordinal)) return false;
            var uri = new Uri(value); var baseUri = new Uri(root);
            return uri.Scheme == baseUri.Scheme && uri.Host == baseUri.Host && uri.Port == baseUri.Port &&
                uri.AbsolutePath.StartsWith(baseUri.AbsolutePath, StringComparison.Ordinal) && string.IsNullOrEmpty(uri.Query);
        }

        public static string CatalogUrl(ContentRelease release, string root)
        {
            var path = release?.catalog;
            if (string.IsNullOrEmpty(path) || path.StartsWith("/", StringComparison.Ordinal) ||
                path.IndexOfAny(new[] { '\\', ':', '?', '#', '%' }) >= 0) throw new FormatException("Catalog must be a relative object path.");
            foreach (var segment in path.Split('/'))
                if (segment.Length == 0 || segment == "." || segment == "..") throw new FormatException("Invalid object segment.");
            if (!path.EndsWith(".bin", StringComparison.Ordinal) && !path.EndsWith(".json", StringComparison.Ordinal))
                throw new FormatException("Catalog must be .bin or .json.");
            var url = root + path;
            if (!IsUnderRoot(url, root)) throw new FormatException("Catalog escaped configured object root.");
            return url;
        }

        public static bool RequiresApp(ContentRelease release, int appCode) =>
            release != null && (appCode < release.minAppCode || appCode > release.maxAppCode || release.protocol != Protocol);

        public static void Validate(ContentRelease release, string platform, string channel, int appCode, string root)
        {
            if (release == null || release.schema != 1 || release.platform != platform || release.channel != channel ||
                release.minAppCode < 1 || release.maxAppCode < release.minAppCode || string.IsNullOrWhiteSpace(release.content) ||
                release.rules != Rules) throw new FormatException("Unsupported release contract.");
            if (RequiresApp(release, appCode)) throw new InvalidOperationException("Application update required.");
            if (!ValidHash(release.catalogSha256)) throw new FormatException("Missing real catalog SHA-256.");
            CatalogUrl(release, root);
        }

        public static bool ValidHash(string hash)
        {
            if (hash == null || hash.Length != 64) return false;
            bool nonzero = false;
            foreach (char c in hash)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
                nonzero |= c != '0';
            }
            return nonzero;
        }

        public static bool Matches(byte[] bytes, string hash)
        {
            if (!ValidHash(hash) || bytes == null) return false;
            using (var sha = SHA256.Create())
            {
                var text = new StringBuilder(64);
                foreach (var b in sha.ComputeHash(bytes)) text.Append(b.ToString("x2"));
                return string.Equals(text.ToString(), hash, StringComparison.Ordinal);
            }
        }
    }
}
