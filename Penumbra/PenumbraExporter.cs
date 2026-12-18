using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using TexFrenzy.Engine;
using TexFrenzy.Imaging;

namespace TexFrenzy.Penumbra;

/// <summary>
/// Exports merged textures directly into a live Penumbra mod (with 1-click Reload + Redraw)
/// or as standalone .pmp / .tex / .dds / .png files.
/// </summary>
public static class PenumbraExporter
{
    public static (bool Ok, string Message) ApplyLiveToPenumbra(ProjectManager project, PenumbraBridge penumbra)
    {
        var modRoot = penumbra.GetModDirectory();
        if (string.IsNullOrWhiteSpace(modRoot) || !Directory.Exists(modRoot))
            return (false, L.T("Penumbra mod directory not found. Is Penumbra installed?", "Pasta de mods do Penumbra não encontrada. O Penumbra está instalado?"));

        var filesMap = CollectCompiledChannels(project, out var compiledTexFiles, out var err);
        if (filesMap.Count == 0)
            return (false, err);

        var modName = string.IsNullOrWhiteSpace(Plugin.Config.OutputModName) ? "TexFrenzy Output" : Plugin.Config.OutputModName.Trim();
        var safeFolder = SanitizeFolderName(modName);
        var modDir = Path.Combine(modRoot, safeFolder);
        var texDir = Path.Combine(modDir, "textures");
        Directory.CreateDirectory(texDir);

        // Write meta.json
        var metaJson = JsonSerializer.Serialize(new
        {
            FileVersion = 3,
            Name = modName,
            Author = "TexFrenzy",
            Description = "Live merged character textures created in-game with TexFrenzy.",
            Version = "1.0.0",
            Website = "https://github.com/n0way02/TexFrenzy",
            ModTags = new[] { "TexFrenzy", "Texture", "Body", "Tattoo" }
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(modDir, "meta.json"), metaJson, Encoding.UTF8);

        // Write compiled .tex files
        foreach (var (relPath, texBytes) in compiledTexFiles)
        {
            var dest = Path.Combine(modDir, relPath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, texBytes);
        }

        // Write default_mod.json
        var defaultModJson = JsonSerializer.Serialize(new
        {
            Name = "",
            Description = "",
            Files = filesMap,
            FileSwaps = new Dictionary<string, string>(),
            Manipulations = Array.Empty<object>()
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(modDir, "default_mod.json"), defaultModJson, Encoding.UTF8);

        // Notify Penumbra on the Dalamud main framework thread (required for thread-safe IPC & Redraw!)
        Plugin.Framework.RunOnTick(() =>
        {
            penumbra.AddOrReloadMod(safeFolder, modName);
            penumbra.EnableModForLocalPlayer(safeFolder, modName, Plugin.Config.OutputModPriority);
            if (Plugin.Config.AutoRedrawOnApply)
                penumbra.RedrawLocalPlayer();
        });

        return (true, L.T(
            $"Applied {filesMap.Count} texture(s) to Penumbra mod '{modName}'!",
            $"Aplicadas {filesMap.Count} textura(s) no mod '{modName}' do Penumbra!"));
    }

    public static (bool Ok, string Message) RevertFromPenumbra(PenumbraBridge penumbra)
    {
        var modName = string.IsNullOrWhiteSpace(Plugin.Config.OutputModName) ? "TexFrenzy Output" : Plugin.Config.OutputModName.Trim();
        var safeFolder = SanitizeFolderName(modName);

        Plugin.Framework.RunOnTick(() =>
        {
            penumbra.DisableModForLocalPlayer(safeFolder, modName);
            penumbra.RedrawLocalPlayer();
        });

        return (true, L.T(
            $"Disabled '{modName}' in Penumbra and redrew your character!",
            $"Desativado '{modName}' no Penumbra e personagem atualizado!"));
    }

    public static (bool Ok, string Message) ExportPmp(ProjectManager project, string pmpFilePath, string modName)
    {
        var filesMap = CollectCompiledChannels(project, out var compiledTexFiles, out var err);
        if (filesMap.Count == 0)
            return (false, err);

        if (File.Exists(pmpFilePath))
            File.Delete(pmpFilePath);

        using var zip = ZipFile.Open(pmpFilePath, ZipArchiveMode.Create);

        var metaJson = JsonSerializer.Serialize(new
        {
            FileVersion = 3,
            Name = modName,
            Author = "TexFrenzy",
            Description = "Merged character textures created with TexFrenzy.",
            Version = "1.0.0",
            Website = "https://github.com/n0way02/TexFrenzy",
            ModTags = new[] { "TexFrenzy", "Texture", "Tattoo" }
        }, new JsonSerializerOptions { WriteIndented = true });
        WriteZipText(zip, "meta.json", metaJson);

        var defaultModJson = JsonSerializer.Serialize(new
        {
            Name = "",
            Description = "",
            Files = filesMap,
            FileSwaps = new Dictionary<string, string>(),
            Manipulations = Array.Empty<object>()
        }, new JsonSerializerOptions { WriteIndented = true });
        WriteZipText(zip, "default_mod.json", defaultModJson);

        foreach (var (relPath, texBytes) in compiledTexFiles)
        {
            var entry = zip.CreateEntry(relPath.Replace('\\', '/'), CompressionLevel.Optimal);
            using var s = entry.Open();
            s.Write(texBytes, 0, texBytes.Length);
        }

        return (true, L.T($"Exported .pmp with {filesMap.Count} texture(s)!", $"Exportado .pmp com {filesMap.Count} textura(s)!"));
    }

    private static Dictionary<string, string> CollectCompiledChannels(
        ProjectManager project,
        out List<(string RelPath, byte[] Bytes)> compiledFiles,
        out string error)
    {
        var filesMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        compiledFiles = [];
        error = string.Empty;

        var channels = new[]
        {
            (Doc: project.Diffuse, FileName: "textures/diffuse.tex", FallbackPath: PenumbraModScanner.VanillaPresets[0].DiffusePath),
            (Doc: project.Normal,  FileName: "textures/normal.tex",  FallbackPath: PenumbraModScanner.VanillaPresets[0].NormalPath),
            (Doc: project.Multi,   FileName: "textures/multi.tex",   FallbackPath: PenumbraModScanner.VanillaPresets[0].MultiPath)
        };

        foreach (var (doc, relFile, fallbackPath) in channels)
        {
            if (doc.Layers.Count == 0) continue;

            // If user imported loose PNG/DDS images without picking a Target Game Path,
            // default cleanly to Bibo+ Female body path so Export .PMP & Apply Live ALWAYS work!
            var gamePath = string.IsNullOrWhiteSpace(doc.TargetGamePath)
                ? fallbackPath
                : doc.TargetGamePath.Trim();

            if (string.IsNullOrWhiteSpace(doc.TargetGamePath))
                doc.TargetGamePath = gamePath;

            var rendered = project.RenderFullResolution(doc);
            // Use BC3 (DXT5) for compact ~5.5MB 2K .tex files that always load cleanly in FFXIV's synchronous resource loader!
            var texBytes = TexCodec.EncodeBc3(rendered);
            compiledFiles.Add((relFile, texBytes));
            filesMap[gamePath] = relFile;
        }

        if (filesMap.Count == 0)
        {
            error = L.T(
                "Add at least one layer before exporting or applying!",
                "Adicione pelo menos uma camada antes de exportar ou aplicar!");
        }

        return filesMap;
    }

    private static void WriteZipText(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
        sw.Write(content);
    }

    private static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
            sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        return sb.ToString();
    }
}
