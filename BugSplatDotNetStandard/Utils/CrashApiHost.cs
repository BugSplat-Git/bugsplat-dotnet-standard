using System;
using System.Text.RegularExpressions;

namespace BugSplatDotNetStandard.Utils
{
    /// <summary>
    /// Base URL for the crash API calls made against a database's host (getCrashUploadUrl and
    /// commitS3CrashUpload). Honors the BUGSPLAT_HOST environment variable so crash posts can go
    /// to a local BugSplat backend instead of the default https://{database}.bugsplat.com.
    ///
    /// The server reads the database from the host's first label, as in production, so the
    /// override keeps the database subdomain. For a local backend on port 8080, add a hosts-file
    /// rule "127.0.0.1 fred.bugsplat.com" and set BUGSPLAT_HOST=http://fred.bugsplat.com:8080.
    /// Without BUGSPLAT_HOST, request URLs are unchanged.
    ///
    /// SECURITY: the override's host must be bugsplat.com or a subdomain of it. Crash reports
    /// carry stack traces, attachments and minidumps, so an unrestricted override would let
    /// anyone able to set an environment variable redirect them to an arbitrary host. A value
    /// with any other host, or one that isn't exactly http[s]://host[:port], is ignored and the
    /// default is used.
    /// </summary>
    internal static class CrashApiHost
    {
        public const string EnvironmentVariableName = "BUGSPLAT_HOST";

        // The only shape a base URL can take, since the API path is appended to it: a scheme,
        // a DNS host and an optional port. No path, query, fragment or userinfo.
        private static readonly Regex BaseUrlShape = new Regex(
            @"^https?://[a-z0-9.-]+(:[0-9]{1,5})?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
        );

        public static string GetBaseUrl(string database)
        {
            return GetBaseUrl(database, Environment.GetEnvironmentVariable(EnvironmentVariableName));
        }

        public static string GetBaseUrl(string database, string hostOverride)
        {
            return ParseOverride(hostOverride) ?? $"https://{database}.bugsplat.com";
        }

        /// <summary>
        /// The override trimmed of trailing '/', when it is a well-formed http[s]://host[:port]
        /// base URL with a bugsplat.com host; otherwise null.
        /// </summary>
        public static string ParseOverride(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            var trimmed = value.TrimEnd('/');
            if (!BaseUrlShape.IsMatch(trimmed))
            {
                return null;
            }

            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
                || uri.HostNameType != UriHostNameType.Dns
                || uri.Port <= 0
                || uri.Port > 65535)
            {
                return null;
            }

            return IsBugSplatHost(uri.Host) ? trimmed : null;
        }

        // True when host is bugsplat.com or *.bugsplat.com. Checked on the host Uri parsed out,
        // not on the raw string, so a path or query can't spoof the domain.
        private static bool IsBugSplatHost(string host)
        {
            const string apex = "bugsplat.com";
            const string suffix = "." + apex;
            var lower = host.ToLowerInvariant();
            return lower == apex
                || (lower.Length > suffix.Length && lower.EndsWith(suffix, StringComparison.Ordinal));
        }
    }
}
