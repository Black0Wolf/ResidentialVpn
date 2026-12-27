using System;
using System.IO;

namespace ResidentialVpnConfig;

/// <summary>
/// Where Residential VPN keeps its per-user state.
///
/// The app resolves its config directory the same way on Windows:
///   %APPDATA%\Residential VPN\Residential VPN\
/// and allows the RESIDENTIAL_VPN_CONFIG environment variable to point at a
/// different location (either the config file itself or the directory).
/// </summary>
public static class AppPaths
{
    public const string EnvVarName = "RESIDENTIAL_VPN_CONFIG";

    public static string DataDirectory { get; } = ResolveDataDirectory();

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    /// <summary>Backup of the registry values the companion tool changed.</summary>
    public static string ProxyBackupFile => Path.Combine(DataDirectory, "companion-proxy-backup.json");

    /// <summary>State of the companion tool itself (chosen port, toggles).</summary>
    public static string CompanionStateFile => Path.Combine(DataDirectory, "companion-state.json");

    /// <summary>Runtime proxy description written by the app while connected, if any.</summary>
    public static string AppProxyFile => Path.Combine(DataDirectory, "proxy.json");

    public static string? EnvOverride => Environment.GetEnvironmentVariable(EnvVarName);

    private static string ResolveDataDirectory()
    {
        var env = Environment.GetEnvironmentVariable(EnvVarName)?.Trim().Trim('"');
        if (!string.IsNullOrEmpty(env))
        {
            try
            {
                var looksLikeFile = env.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                                    || env.Contains('\\') || env.Contains('/');

                if (looksLikeFile)
                {
                    var full = Path.GetFullPath(env);
                    if (File.Exists(full))
                    {
                        var dir = Path.GetDirectoryName(full);
                        if (!string.IsNullOrEmpty(dir)) return dir;
                    }
                }
                else if (Directory.Exists(env))
                {
                    return Path.GetFullPath(env);
                }
            }
            catch (Exception)
            {
                // A malformed override is ignored; fall through to the default.
            }
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Residential VPN",
            "Residential VPN");
    }
}
