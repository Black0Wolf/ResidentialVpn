using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ResidentialVpnConfig;

/// <summary>
/// Small state file of the companion tool only. It never overwrites anything the
/// app owns; the only shared file it touches is settings.json, and that one is
/// edited in place with every unknown key preserved.
/// </summary>
public sealed class CompanionState
{
    public string PortKey { get; set; } = "localProxyPort";
    public int? LastPort { get; set; }
    public bool ProxyBackupTaken { get; set; }

    public static CompanionState Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var doc = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
                if (doc is not null)
                {
                    return new CompanionState
                    {
                        PortKey = doc["portKey"]?.GetValue<string>() ?? "localProxyPort",
                        LastPort = doc["lastPort"] is JsonValue v && v.TryGetValue<int>(out var p) ? p : null,
                        ProxyBackupTaken = doc["proxyBackupTaken"]?.GetValue<bool>() ?? false
                    };
                }
            }
        }
        catch (Exception)
        {
            // A damaged state file is not worth reporting; defaults are fine.
        }

        return new CompanionState();
    }

    public void Save(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var doc = new JsonObject
            {
                ["version"] = 1,
                ["portKey"] = PortKey,
                ["lastPort"] = LastPort is null ? null : JsonValue.Create(LastPort.Value),
                ["proxyBackupTaken"] = ProxyBackupTaken
            };

            File.WriteAllText(path, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // Losing the remembered selection is harmless.
        }
    }
}
