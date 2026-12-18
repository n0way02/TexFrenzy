using System;
using System.IO;
using System.IO.Compression;
using Lumina.Data.Files;

namespace TexFrenzy.Imaging;

/// <summary>
/// Unified texture loader supporting .png, .dds, .tex, .tga, FFXIV vanilla game paths, and entries inside .pmp archives.
/// </summary>
public static class TextureLoader
{
    public static RgbaImage LoadFromBytes(byte[] data, string hintFileName = "")
    {
        if (PngCodec.IsPng(data))
            return PngCodec.Decode(data);

        if (DdsCodec.IsDds(data))
            return DdsCodec.Decode(data);

        var ext = Path.GetExtension(hintFileName).ToLowerInvariant();
        if (ext == ".tga")
            return TgaCodec.Decode(data);

        if (ext == ".tex")
            return TexCodec.Decode(data);

        // Fallback: try .tex then .tga
        try { return TexCodec.Decode(data); }
        catch { return TgaCodec.Decode(data); }
    }

    public static RgbaImage LoadFromFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Texture file not found.", path);
        var bytes = File.ReadAllBytes(path);
        return LoadFromBytes(bytes, path);
    }

    public static RgbaImage LoadFromPmpEntry(string pmpPath, string entryFullName)
    {
        using var zip = ZipFile.OpenRead(pmpPath);
        var entry = zip.GetEntry(entryFullName)
            ?? throw new FileNotFoundException($"Entry '{entryFullName}' not found in '{pmpPath}'.");
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return LoadFromBytes(ms.ToArray(), entryFullName);
    }

    public static RgbaImage? LoadFromGamePath(string gamePath)
    {
        try
        {
            var tex = Plugin.DataManager.GetFile<TexFile>(gamePath);
            if (tex == null) return null;
            return TexCodec.DecodeFromLumina(tex);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, $"Failed to load game texture '{gamePath}'");
            return null;
        }
    }
}
