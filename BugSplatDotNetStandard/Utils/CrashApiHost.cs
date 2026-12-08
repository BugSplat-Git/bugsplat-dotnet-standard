using System;

namespace BugSplatDotNetStandard.Utils
{
    /// <summary>
    /// Base URL for the crash API calls made against a database's host (getCrashUploadUrl and
    /// commitS3CrashUpload): {scheme}://{database}.bugsplat.com[:port].
    ///
    /// BUGSPLAT_SCHEME (http or https) and BUGSPLAT_PORT (1 to 65535) change the scheme and port,
    /// for testing against a local BugSplat backend: map local.bugsplat.com to 127.0.0.1 in the
    /// hosts file, post to database "local", and set BUGSPLAT_SCHEME=http and BUGSPLAT_PORT=8080.
    /// Without them, request URLs are https://{database}.bugsplat.com as before.
    ///
    /// SECURITY: the host can't be changed. The server files a report under the database named
    /// by the host's first label, so a host override would let anyone able to set an environment
    /// variable send reports into another database. Each variable is checked on its own: an
    /// invalid scheme falls back to https and an invalid port to the scheme's default. This
    /// library has no logger, so ignored values are not reported. bugsplat-windows and
    /// bugsplat-native read the same two variables.
    /// </summary>
    internal static class CrashApiHost
    {
        public const string SchemeVariableName = "BUGSPLAT_SCHEME";
        public const string PortVariableName = "BUGSPLAT_PORT";

        public static string GetBaseUrl(string database)
        {
            return GetBaseUrl(
                database,
                Environment.GetEnvironmentVariable(SchemeVariableName),
                Environment.GetEnvironmentVariable(PortVariableName)
            );
        }

        public static string GetBaseUrl(string database, string scheme, string port)
        {
            var validPort = ParsePort(port);
            return $"{ParseScheme(scheme)}://{database}.bugsplat.com"
                + (validPort.HasValue ? $":{validPort.Value}" : "");
        }

        /// <summary>"http" or "https" (case-insensitive) lowercased; otherwise "https".</summary>
        public static string ParseScheme(string value)
        {
            var lower = value?.ToLowerInvariant();
            return lower == "http" || lower == "https" ? lower : "https";
        }

        /// <summary>The port when value is 1 to 5 ASCII digits from 1 to 65535; otherwise null.</summary>
        public static int? ParsePort(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 5)
            {
                return null;
            }

            var port = 0;
            foreach (var c in value)
            {
                if (c < '0' || c > '9')
                {
                    return null;
                }
                port = port * 10 + (c - '0');
            }

            return port >= 1 && port <= 65535 ? port : (int?)null;
        }
    }
}
