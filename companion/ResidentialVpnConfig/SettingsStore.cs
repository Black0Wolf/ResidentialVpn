using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ResidentialVpnConfig;

/// <summary>
/// Reads and writes Residential VPN's settings.json without disturbing anything
/// it does not understand.
///
/// The shipping app writes this file atomically (settings.json.tmp then a rename)
/// and stores a small camelCase schema:
///   { "version": 1, "consentVersion": "...", "connectOnLaunch": false,
///     "bypassHosts": [], "lastCountry": "us", "language": null }
///
/// This tool edits the parsed JSON tree in place, so every key it does not know
/// about is preserved exactly, including their values.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string Path { get; }
    public bool Exists => File.Exists(Path);

    /// <summary>Keys found in the file the last time it was loaded.</summary>
    public List<string> Keys { get; } = new();

    public SettingsStore(string path) => Path = path;

    /// <summary>Loads the document, or returns a fresh one when the file is absent.</summary>
    public JsonObject Load(out string? error)
    {
        error = null;
        Keys.Clear();

        if (!File.Exists(Path))
            return new JsonObject { ["version"] = 1 };

        try
        {
            var text = File.ReadAllText(Path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "The file is empty.";
                return new JsonObject { ["version"] = 1 };
            }

            var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            if (node is not JsonObject obj)
            {
                error = "The file does not contain a JSON object.";
                return new JsonObject { ["version"] = 1 };
            }

            Keys.AddRange(obj.Select(kv => kv.Key));
            return obj;
        }
        catch (Exception ex)
        {
            error = "Could not read settings.json: " + ex.Message;
            return new JsonObject { ["version"] = 1 };
        }
    }

    /// <summary>
    /// Sets (or removes, when <paramref name="port"/> is null) the local proxy port
    /// and writes the file back atomically, mirroring the app's own write pattern.
    /// </summary>
    public void SavePort(JsonObject document, string keyName, int? port, out string? error)
    {
        error = null;

        try
        {
            if (port is null)
            {
                document.Remove(keyName);
            }
            else
            {
                if (port < 1 || port > 65535)
                {
                    error = "The port must be between 1 and 65535.";
                    return;
                }
                document[keyName] = port.Value;
            }

            var dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var json = document.ToJsonString(WriteOptions) + Environment.NewLine;
            var temp = Path + ".tmp";

            File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            if (File.Exists(Path))
                File.Replace(temp, Path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(temp, Path);
        }
        catch (Exception ex)
        {
            error = "Could not write settings.json: " + ex.Message;
        }
    }

    /// <summary>Reads a numeric port out of the document, if the key holds one.</summary>
    public static int? ReadPort(JsonObject document, string keyName)
    {
        if (!document.TryGetPropertyValue(keyName, out var node) || node is null) return null;
        try
        {
            if (node is JsonValue v)
            {
                if (v.TryGetValue<int>(out var i)) return i;
                if (v.TryGetValue<long>(out var l) && l is >= 1 and <= 65535) return (int)l;
                if (v.TryGetValue<double>(out var d) && d is >= 1 and <= 65535) return (int)d;
                if (v.TryGetValue<string>(out var s) &&
                    int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p)) return p;
            }
        }
        catch (Exception)
        {
            // Fall through: an unreadable value is simply "not set".
        }
        return null;
    }
}
