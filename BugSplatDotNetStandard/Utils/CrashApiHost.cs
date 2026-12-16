using System;

namespace BugSplatDotNetStandard.Utils
{
    /// <summary>
    /// Builds the crash API base URL. BUGSPLAT_SCHEME and BUGSPLAT_PORT override the scheme and port
    /// for testing against a local backend. The host is deliberately not configurable: the server
    /// uses it to choose the database a report is filed under.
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
