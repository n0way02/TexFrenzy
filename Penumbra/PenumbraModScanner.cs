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

public sealed record FaceRaceOption(string Label, string RaceCode, int FaceBaseOffset, int MaxFaces);

/// <summary>
/// Scans installed Penumbra mod folders and standalone .pmp archives to discover
/// body/face/scale/tattoo textures along with their exact FFXIV game paths.
/// </summary>
public static class PenumbraModScanner
{
    private static readonly string[] TexExtensions = [".tex", ".dds", ".png", ".tga"];

    // Official Dawntrail 7.0+ Face & Makeup race/clan codes (chara/human/cXXXX/obj/face/fYYYY/texture/cXXXXfYYYY_fac_base.tex)
    public static readonly FaceRaceOption[] FaceRaceOptions =
    [
        new("Hyur Midlander (Female)",   "c0201", 0,   5),
        new("Hyur Midlander (Male)",     "c0101", 0,   7),
        new("Hyur Highlander (Female)",  "c0401", 0,   4),
        new("Hyur Highlander (Male)",    "c0301", 0,   4),
        new("Elezen (Female)",           "c0601", 0,   4),
        new("Elezen (Male)",             "c0501", 0,   4),
        new("Miqo'te Seeker (Female)",   "c0801", 0,   4),
        new("Miqo'te Keeper (Female)",   "c0801", 100, 4),
        new("Miqo'te Seeker (Male)",     "c0701", 0,   4),
        new("Miqo'te Keeper (Male)",     "c0701", 100, 4),
        new("Roegadyn (Female)",         "c1001", 0,   4),
        new("Roegadyn (Male)",           "c0901", 0,   4),
        new("Lalafell (Female)",         "c1201", 0,   4),
        new("Lalafell (Male)",           "c1101", 0,   4),
        new("Au Ra Raen (Female)",       "c1401", 0,   4),
        new("Au Ra Xaela (Female)",      "c1401", 100, 4),
        new("Au Ra Raen (Male)",         "c1301", 0,   4),
        new("Au Ra Xaela (Male)",        "c1301", 100, 4),
        new("Hrothgar Helions (Female)", "c1601", 0,   4),
        new("Hrothgar Lost (Female)",    "c1601", 100, 4),
        new("Hrothgar Helions (Male)",   "c1501", 0,   4),
        new("Hrothgar Lost (Male)",      "c1501", 100, 4),
        new("Viera Rava (Female)",       "c1801", 0,   4),
        new("Viera Veena (Female)",      "c1801", 100, 4),
        new("Viera Rava (Male)",         "c1701", 0,   4),
        new("Viera Veena (Male)",        "c1701", 100, 4),
    ];

    public static VanillaSkinPreset BuildFacePreset(string label, string raceCode, int faceId)
    {
        var fCode = $"f{faceId:D4}";
        var prefix = $"chara/human/{raceCode}/obj/face/{fCode}/texture/{raceCode}{fCode}_fac";
        return new VanillaSkinPreset(
            $"{label} — Face {faceId % 100} ({raceCode}/{fCode})",
            $"{prefix}_base.tex",
            $"{prefix}_norm.tex",
            $"{prefix}_mask.tex");
    }

    /// <summary>
    /// Detects the currently logged-in player's exact Dawntrail face texture paths
    /// from Customize bytes (Race, Gender, Tribe, Face).
    /// </summary>
    public static VanillaSkinPreset? TryDetectLocalPlayerFace()
    {
        try
        {
            var player = Plugin.ObjectTable.LocalPlayer;
            if (player == null) return null;
            var cust = player.Customize;
            if (cust.Length < 6) return null;

            var race = cust[0];   // 1=Hyur, 2=Elezen, 3=Lala, 4=Miqo, 5=Roe, 6=AuRa, 7=Hroth, 8=Viera
            var gender = cust[1]; // 0=Male, 1=Female
            var tribe = cust[4];  // odd=clan1, even=clan2
            var faceRaw = cust[5];

            var isFemale = gender == 1;
            var isSecondClan = (tribe % 2) == 0;

            string raceCode;
            string raceName;
            int faceOffset = 0;

            switch (race)
            {
                case 1: // Hyur (tribe 1=Midlander, 2=Highlander)
                    if (isSecondClan)
                    {
                        raceCode = isFemale ? "c0401" : "c0301";
                        raceName = isFemale ? "Highlander (F)" : "Highlander (M)";
                    }
                    else
                    {
                        raceCode = isFemale ? "c0201" : "c0101";
                        raceName = isFemale ? "Midlander (F)" : "Midlander (M)";
                    }
                    break;
                case 2: // Elezen
                    raceCode = isFemale ? "c0601" : "c0501";
                    raceName = isFemale ? "Elezen (F)" : "Elezen (M)";
                    break;
                case 3: // Lalafell
                    raceCode = isFemale ? "c1201" : "c1101";
                    raceName = isFemale ? "Lalafell (F)" : "Lalafell (M)";
                    break;
                case 4: // Miqo'te
                    raceCode = isFemale ? "c0801" : "c0701";
                    raceName = isSecondClan
                        ? (isFemale ? "Miqo'te Keeper (F)" : "Miqo'te Keeper (M)")
                        : (isFemale ? "Miqo'te Seeker (F)" : "Miqo'te Seeker (M)");
                    if (isSecondClan) faceOffset = 100;
                    break;
                case 5: // Roegadyn
                    raceCode = isFemale ? "c1001" : "c0901";
                    raceName = isFemale ? "Roegadyn (F)" : "Roegadyn (M)";
                    break;
                case 6: // Au Ra
                    raceCode = isFemale ? "c1401" : "c1301";
                    raceName = isSecondClan
                        ? (isFemale ? "Au Ra Xaela (F)" : "Au Ra Xaela (M)")
                        : (isFemale ? "Au Ra Raen (F)" : "Au Ra Raen (M)");
                    if (isSecondClan) faceOffset = 100;
                    break;
                case 7: // Hrothgar
                    raceCode = isFemale ? "c1601" : "c1501";
                    raceName = isSecondClan
                        ? (isFemale ? "Hrothgar Lost (F)" : "Hrothgar Lost (M)")
                        : (isFemale ? "Hrothgar Helions (F)" : "Hrothgar Helions (M)");
                    if (isSecondClan) faceOffset = 100;
                    break;
                case 8: // Viera
                    raceCode = isFemale ? "c1801" : "c1701";
                    raceName = isSecondClan
                        ? (isFemale ? "Viera Veena (F)" : "Viera Veena (M)")
                        : (isFemale ? "Viera Rava (F)" : "Viera Rava (M)");
                    if (isSecondClan) faceOffset = 100;
                    break;
                default:
                    return null;
            }

            // FFXIV face byte is 1-based (1..4, or 101..104 for second clan on some setups)
            var faceNum = faceRaw > 100 ? (faceRaw % 100) : Math.Max(1, (int)faceRaw);
            var faceId = faceOffset + faceNum;
            return BuildFacePreset(raceName, raceCode, faceId);
        }
        catch
        {
            return null;
        }
    }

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
