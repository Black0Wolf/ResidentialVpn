using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace ResidentialVpnConfig;

/// <summary>
/// The Windows per-user proxy settings that Residential VPN itself manipulates
/// while it is connected, and that browsers read.
///
/// The app's own Dart code writes these four values under
///   HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings
/// (ProxyEnable, ProxyServer, ProxyOverride, AutoConfigURL), snapshots the
/// previous ones into proxy-backup.json next to restore-proxy.ps1, and restores
/// them on quit / on the next logon through a RunOnce entry.
///
/// This class does the same thing by hand, but keeps its own snapshot so the
/// user can put their machine back the way it was from inside the tool.
/// </summary>
public static class SystemProxy
{
    public const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

    private static readonly string[] Tracked = { "ProxyEnable", "ProxyServer", "ProxyOverride", "AutoConfigURL" };

    // WinINet refresh, the same two calls the app's embedded PowerShell makes.
    private const int INTERNET_OPTION_REFRESH = 37;
    private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;

    [DllImport("wininet.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool InternetSetOptionW(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

    public static void NotifyWinInet()
    {
        try
        {
            InternetSetOptionW(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
            InternetSetOptionW(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
        }
        catch (Exception)
        {
            // Refreshing is best effort; the registry values are already written.
        }
    }

    public sealed class Snapshot
    {
        public bool ProxyEnableSet { get; init; }
        public bool ProxyEnable { get; init; }
        public string? ProxyServer { get; init; }
        public string? ProxyOverride { get; init; }
        public string? AutoConfigUrl { get; init; }

        public bool HasProxyServer => ProxyServer is not null;
    }

    public static Snapshot Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: false);
        if (key is null) return new Snapshot();

        var enableRaw = key.GetValue("ProxyEnable");
        return new Snapshot
        {
            ProxyEnableSet = enableRaw is not null,
            ProxyEnable = enableRaw is int i && i != 0,
            ProxyServer = key.GetValue("ProxyServer") as string,
            ProxyOverride = key.GetValue("ProxyOverride") as string,
            AutoConfigUrl = key.GetValue("AutoConfigURL") as string
        };
    }

    /// <summary>Points the Windows system proxy at a local port and refreshes WinINet.</summary>
    public static void ApplyToLocalPort(int port, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);

            key.SetValue("ProxyServer", "127.0.0.1:" + port.ToString(), RegistryValueKind.String);
            key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
            NotifyWinInet();
        }
        catch (Exception ex)
        {
            error = "Could not write the proxy settings: " + ex.Message;
        }
    }

    public static void Disable(out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);

            key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
            NotifyWinInet();
        }
        catch (Exception ex)
        {
            error = "Could not write the proxy settings: " + ex.Message;
        }
    }

    // ---- self-managed backup ------------------------------------------------

    private sealed class BackupValue
    {
        public bool Exists { get; set; }
        public string? Kind { get; set; }   // String | DWord
        public JsonNode? Data { get; set; }
    }

    public static bool HasBackup(string backupPath) => File.Exists(backupPath);

    /// <summary>Snapshots the four tracked values into a JSON file.</summary>
    public static void SaveBackup(string backupPath, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: false);
            var values = new JsonObject();

            foreach (var name in Tracked)
            {
                var raw = key?.GetValue(name);
                var value = new JsonObject { ["exists"] = raw is not null };

                if (raw is null)
                {
                    values[name] = value;
                    continue;
                }

                if (raw is int i)
                {
                    value["kind"] = "DWord";
                    value["data"] = i;
                }
                else if (raw is string s)
                {
                    value["kind"] = "String";
                    value["data"] = s;
                }
                else
                {
                    value["kind"] = "Other";
                    value["data"] = Convert.ToString(raw);
                }

                values[name] = value;
            }

            var doc = new JsonObject
            {
                ["version"] = 1,
                ["savedAt"] = DateTimeOffset.Now.ToString("o"),
                ["values"] = values
            };

            var dir = Path.GetDirectoryName(backupPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            File.WriteAllText(backupPath, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            error = "Could not save the proxy backup: " + ex.Message;
        }
    }

    /// <summary>Puts the snapshotted values back exactly as they were.</summary>
    public static void RestoreBackup(string backupPath, out string? error)
    {
        error = null;
        try
        {
            if (!File.Exists(backupPath))
            {
                error = "There is no backup to restore from.";
                return;
            }

            var doc = JsonNode.Parse(File.ReadAllText(backupPath)) as JsonObject;
            if (doc?["values"] is not JsonObject values)
            {
                error = "The backup file is not in the expected format.";
                return;
            }

            using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);

            foreach (var name in Tracked)
            {
                if (values[name] is not JsonObject entry) continue;

                var exists = entry["exists"]?.GetValue<bool>() ?? false;
                if (!exists)
                {
                    key.DeleteValue(name, throwOnMissingValue: false);
                    continue;
                }

                var kind = entry["kind"]?.GetValue<string>();
                var data = entry["data"];

                if (kind == "DWord" && data is not null)
                {
                    key.SetValue(name, data.GetValue<int>(), RegistryValueKind.DWord);
                }
                else if (data is not null)
                {
                    key.SetValue(name, data.GetValue<string>(), RegistryValueKind.String);
                }
            }

            NotifyWinInet();
        }
        catch (Exception ex)
        {
            error = "Could not restore the proxy backup: " + ex.Message;
        }
    }

    public static string Describe(Snapshot s)
    {
        var parts = new List<string>
        {
            "ProxyEnable = " + (s.ProxyEnableSet ? (s.ProxyEnable ? "1" : "0") : "(not set)")
        };
        parts.Add("ProxyServer = " + (s.ProxyServer ?? "(not set)"));
        parts.Add("ProxyOverride = " + (s.ProxyOverride ?? "(not set)"));
        parts.Add("AutoConfigURL = " + (s.AutoConfigUrl ?? "(not set)"));
        return string.Join(Environment.NewLine, parts);
    }
}
