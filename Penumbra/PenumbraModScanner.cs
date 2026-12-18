using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using TexFrenzy.Engine;

namespace TexFrenzy.Penumbra;

public sealed class ModTextureEntry
{
    public string ModName { get; init; } = string.Empty;
    public string ModFolder { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string DiskPath { get; init; } = string.Empty;
    public string PmpEntryName { get; init; } = string.Empty;
    public string GamePath { get; init; } = string.Empty;
    public TextureChannel SuggestedChannel { get; init; } = TextureChannel.Diffuse;
    public bool IsPmp => !string.IsNullOrEmpty(PmpEntryName);
}

public sealed record VanillaSkinPreset(string Label, string DiffusePath, string NormalPath, string MultiPath);

/// <summary>
/// Scans installed Penumbra mod folders and standalone .pmp archives to discover
/// body/face/scale/tattoo textures along with their exact FFXIV game paths.
/// </summary>
public static class PenumbraModScanner
{
    private static readonly string[] TexExtensions = [".tex", ".dds", ".png", ".tga"];

    // Official Reni's Guide (renipaths.carrd.co) Dawntrail 7.0+ paths for Bibo+, Gen3, TBSE & Vanilla
    public static readonly VanillaSkinPreset[] VanillaPresets =
    [
        // ── BIBO+ (Female) ──
        new("Bibo+ — Midlander / Miqo'te / Elezen / Roe (Female)",
            "chara/bibo_mid_base.tex",
            "chara/bibo_mid_norm.tex",
            "chara/bibo_mid_mask.tex"),
        new("Bibo+ — Highlander (Female)",
            "chara/bibo_high_base.tex",
            "chara/bibo_high_norm.tex",
            "chara/bibo_high_mask.tex"),
        new("Bibo+ — Au Ra Raen (Female)",
            "chara/bibo_raen_base.tex",
            "chara/bibo_raen_norm.tex",
            "chara/bibo_raen_mask.tex"),
        new("Bibo+ — Au Ra Xaela (Female)",
            "chara/bibo_xaela_base.tex",
            "chara/bibo_xaela_norm.tex",
            "chara/bibo_xaela_mask.tex"),
        new("Bibo+ — Viera (Female)",
            "chara/bibo_viera_base.tex",
            "chara/bibo_viera_norm.tex",
            "chara/bibo_viera_mask.tex"),
        new("Bibo+ — Hrothgar (Female)",
            "chara/bibo_hroth_base.tex",
            "chara/bibo_hroth_norm.tex",
            "chara/bibo_hroth_mask_v01.tex"),

        // ── GEN3 / TITAN FIRM (Female) ──
        new("Gen3 — Midlander / Miqo'te / Elezen / Roe (Female)",
            "chara/human/c0201/obj/body/b0001/texture/tfgen3midf_base.tex",
            "chara/human/c0201/obj/body/b0001/texture/tfgen3midf_norm.tex",
            "chara/human/c0201/obj/body/b0001/texture/tfgen3midf_mask.tex"),
        new("Gen3 — Highlander (Female)",
            "chara/human/c0401/obj/body/b0001/texture/tfgen3highf_base.tex",
            "chara/human/c0401/obj/body/b0001/texture/tfgen3highf_norm.tex",
            "chara/human/c0401/obj/body/b0001/texture/tfgen3highf_mask.tex"),
        new("Gen3 — Au Ra Raen (Female)",
            "chara/human/c1401/obj/body/b0001/texture/tfgen3raenf_base.tex",
            "chara/human/c1401/obj/body/b0001/texture/tfgen3raenf_norm.tex",
            "chara/human/c1401/obj/body/b0001/texture/tfgen3raenf_mask.tex"),
        new("Gen3 — Au Ra Xaela (Female)",
            "chara/human/c1401/obj/body/b0101/texture/tfgen3xaelaf_base.tex",
            "chara/human/c1401/obj/body/b0101/texture/tfgen3xaelaf_norm.tex",
            "chara/human/c1401/obj/body/b0101/texture/tfgen3xaelaf_mask.tex"),
        new("Gen3 — Viera (Female)",
            "chara/human/c1801/obj/body/b0001/texture/tfgen3vieraf_base.tex",
            "chara/human/c1801/obj/body/b0001/texture/tfgen3vieraf_norm.tex",
            "chara/human/c1801/obj/body/b0001/texture/tfgen3vieraf_mask.tex"),

        // ── TBSE (Male) ──
        new("TBSE — Midlander / Miqo'te / Elezen (Male)",
            "chara/human/c0101/obj/body/b0001/texture/c0101b0001_b_d.tex",
            "chara/human/c0101/obj/body/b0001/texture/c0101b0001_b_n.tex",
            "chara/human/c0101/obj/body/b0001/texture/c0101b0001_b_s.tex"),
        new("TBSE — Highlander (Male)",
            "chara/human/c0301/obj/body/b0001/texture/c0301b0001_b_d.tex",
            "chara/human/c0301/obj/body/b0001/texture/c0301b0001_b_n.tex",
            "chara/human/c0301/obj/body/b0001/texture/c0301b0001_b_s.tex"),
        new("TBSE — Roegadyn (Male)",
            "chara/human/c0901/obj/body/b0001/texture/c0901b0001_b_d.tex",
            "chara/human/c0901/obj/body/b0001/texture/c0901b0001_b_n.tex",
            "chara/human/c0901/obj/body/b0001/texture/c0901b0001_b_s.tex"),
        new("TBSE — Au Ra Raen (Male)",
            "chara/human/c1301/obj/body/b0001/texture/c1301b0001_b_d.tex",
            "chara/human/c1301/obj/body/b0001/texture/c1301b0001_b_n.tex",
            "chara/human/c1301/obj/body/b0001/texture/c1301b0001_b_s.tex"),
        new("TBSE — Au Ra Xaela (Male)",
            "chara/human/c1301/obj/body/b0101/texture/c1301b0101_b_d.tex",
            "chara/human/c1301/obj/body/b0001/texture/c1301b0001_b_n.tex",
            "chara/human/c1301/obj/body/b0001/texture/c1301b0001_b_s.tex"),
        new("TBSE — Viera (Male)",
            "chara/human/c1701/obj/body/b0001/texture/c1701b0001_b_d.tex",
            "chara/human/c1701/obj/body/b0001/texture/c1701b0001_b_n.tex",
            "chara/human/c1701/obj/body/b0001/texture/c1701b0001_b_s.tex"),

        // ── VANILLA (FFXIV Base Game) ──
        new("Vanilla — Midlander / Miqo'te / Elezen (Female)",
            "chara/human/c0201/obj/body/b0001/texture/c0201b0001_base.tex",
            "chara/human/c0201/obj/body/b0001/texture/c0201b0001_norm.tex",
            "chara/human/c0201/obj/body/b0001/texture/c0201b0001_mask.tex"),
        new("Vanilla — Midlander / Miqo'te / Elezen (Male)",
            "chara/human/c0101/obj/body/b0001/texture/c0101b0001_base.tex",
            "chara/human/c0101/obj/body/b0001/texture/c0101b0001_norm.tex",
            "chara/human/c0101/obj/body/b0001/texture/c0101b0001_mask.tex"),
        new("Vanilla — Au Ra Raen (Female)",
            "chara/human/c1401/obj/body/b0001/texture/c1401b0001_base.tex",
            "chara/human/c1401/obj/body/b0001/texture/c1401b0001_norm.tex",
            "chara/human/c1401/obj/body/b0001/texture/c1401b0001_mask.tex"),
        new("Vanilla — Au Ra Xaela (Female)",
            "chara/human/c1401/obj/body/b0101/texture/c1401b0101_base.tex",
            "chara/human/c1401/obj/body/b0101/texture/c1401b0101_norm.tex",
            "chara/human/c1401/obj/body/b0101/texture/c1401b0101_mask.tex"),
        new("Vanilla — Viera (Female)",
            "chara/human/c1801/obj/body/b0001/texture/c1801b0001_base.tex",
            "chara/human/c1801/obj/body/b0001/texture/c1801b0001_norm.tex",
            "chara/human/c1801/obj/body/b0001/texture/c1801b0001_mask.tex")
    ];

    public static List<ModTextureEntry> ScanPenumbraModFolder(string modRootDir, string modFolder, string modDisplayName)
    {
        var list = new List<ModTextureEntry>();
        var fullModDir = Path.Combine(modRootDir, modFolder);
        if (!Directory.Exists(fullModDir)) return list;

        // Parse default_mod.json + group_*.json to map relative file -> FFXIV gamePath
        var relToGamePath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var jsonFile in Directory.GetFiles(fullModDir, "*.json", SearchOption.TopDirectoryOnly))
            {
                var fname = Path.GetFileName(jsonFile);
                if (fname.Equals("meta.json", StringComparison.OrdinalIgnoreCase)) continue;
                ParsePenumbraJsonMappings(File.ReadAllText(jsonFile), relToGamePath);
            }
        }
        catch { /* ignore malformed json */ }

        try
        {
            foreach (var file in Directory.EnumerateFiles(fullModDir, "*.*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (!TexExtensions.Contains(ext)) continue;

                var rel = Path.GetRelativePath(fullModDir, file).Replace('\\', '/');
                relToGamePath.TryGetValue(rel, out var gamePath);
                if (string.IsNullOrEmpty(gamePath))
                    relToGamePath.TryGetValue(rel.Replace('/', '\\'), out gamePath);

                list.Add(new ModTextureEntry
                {
                    ModName = modDisplayName,
                    ModFolder = modFolder,
                    DisplayName = rel,
                    DiskPath = file,
                    GamePath = gamePath ?? string.Empty,
                    SuggestedChannel = GuessChannel(gamePath ?? rel)
                });
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, $"Error scanning Penumbra mod '{modFolder}'");
        }

        return list;
    }

    public static List<ModTextureEntry> ScanPmpArchive(string pmpPath)
    {
        var list = new List<ModTextureEntry>();
        if (!File.Exists(pmpPath)) return list;

        var modName = Path.GetFileNameWithoutExtension(pmpPath);
        var relToGamePath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        using var zip = ZipFile.OpenRead(pmpPath);
        foreach (var entry in zip.Entries)
        {
            if (!entry.FullName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            if (entry.FullName.Equals("meta.json", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                using var sr = new StreamReader(entry.Open());
                ParsePenumbraJsonMappings(sr.ReadToEnd(), relToGamePath);
            }
            catch { }
        }

        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            var ext = Path.GetExtension(entry.Name).ToLowerInvariant();
            if (!TexExtensions.Contains(ext)) continue;

            var rel = entry.FullName.Replace('\\', '/');
            relToGamePath.TryGetValue(rel, out var gamePath);

            list.Add(new ModTextureEntry
            {
                ModName = modName,
                ModFolder = pmpPath,
                DisplayName = rel,
                DiskPath = pmpPath,
                PmpEntryName = entry.FullName,
                GamePath = gamePath ?? string.Empty,
                SuggestedChannel = GuessChannel(gamePath ?? rel)
            });
        }

        return list;
    }

    public static TextureChannel GuessChannel(string path)
    {
        var lower = path.ToLowerInvariant();
        if (lower.Contains("_norm") || lower.Contains("_n.") || lower.Contains("normal"))
            return TextureChannel.Normal;
        if (lower.Contains("_mask") || lower.Contains("_multi") || lower.Contains("_m.") || lower.Contains("_s."))
            return TextureChannel.Multi;
        return TextureChannel.Diffuse;
    }

    private static void ParsePenumbraJsonMappings(string json, Dictionary<string, string> relToGamePath)
    {
        using var doc = JsonDocument.Parse(json);
        ExtractFilesObject(doc.RootElement, relToGamePath);
    }

    private static void ExtractFilesObject(JsonElement elem, Dictionary<string, string> map)
    {
        if (elem.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in elem.EnumerateObject())
            {
                if (prop.Name.Equals("Files", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Object)
                {
                    foreach (var kv in prop.Value.EnumerateObject())
                    {
                        var gamePath = kv.Name;
                        var relFile = kv.Value.GetString()?.Replace('\\', '/');
                        if (!string.IsNullOrWhiteSpace(relFile) && !map.ContainsKey(relFile))
                            map[relFile] = gamePath;
                    }
                }
                else
                {
                    ExtractFilesObject(prop.Value, map);
                }
            }
        }
        else if (elem.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in elem.EnumerateArray())
                ExtractFilesObject(item, map);
        }
    }
}
