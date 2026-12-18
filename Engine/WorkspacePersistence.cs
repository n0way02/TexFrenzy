using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using TexFrenzy.Engine;
using TexFrenzy.Imaging;

namespace TexFrenzy.Engine;

/// <summary>
/// Persists and restores the full TexFrenzy editing session (all 3 channels, layers,
/// source images, masks, transforms, color adjustments, background removal settings, and target paths)
/// inside the plugin config directory so crashes, reloads, or updates never lose work.
/// </summary>
public static class WorkspacePersistence
{
    private static readonly object SaveLock = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private static string GetAutosaveDir() =>
        Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "autosave");

    public static void SaveSession(ProjectManager project)
    {
        lock (SaveLock)
        {
            try
            {
                var dir = GetAutosaveDir();
                var layersDir = Path.Combine(dir, "layers");
                Directory.CreateDirectory(layersDir);

                var activeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var dto = new SessionDto
                {
                    ActiveChannel = (int)project.ActiveChannel,
                    Diffuse = SerializeChannel(project.Diffuse, layersDir, activeIds),
                    Normal  = SerializeChannel(project.Normal, layersDir, activeIds),
                    Multi   = SerializeChannel(project.Multi, layersDir, activeIds)
                };

                var tmpPath = Path.Combine(dir, "project.json.tmp");
                var finalPath = Path.Combine(dir, "project.json");
                File.WriteAllText(tmpPath, JsonSerializer.Serialize(dto, JsonOpts));
                File.Move(tmpPath, finalPath, overwrite: true);

                // Clean up orphaned layer files no longer in the project
                foreach (var f in Directory.GetFiles(layersDir))
                {
                    var name = Path.GetFileName(f);
                    if (!activeIds.Contains(name))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.Warning(ex, "TexFrenzy autosave failed.");
            }
        }
    }

    public static bool LoadSession(ProjectManager project)
    {
        try
        {
            var dir = GetAutosaveDir();
            var projectPath = Path.Combine(dir, "project.json");
            var layersDir = Path.Combine(dir, "layers");
            if (!File.Exists(projectPath)) return false;

            var dto = JsonSerializer.Deserialize<SessionDto>(File.ReadAllText(projectPath));
            if (dto == null) return false;

            var restored = 0;
            restored += RestoreChannel(dto.Diffuse, project.Diffuse, layersDir);
            restored += RestoreChannel(dto.Normal, project.Normal, layersDir);
            restored += RestoreChannel(dto.Multi, project.Multi, layersDir);
            project.ActiveChannel = (TextureChannel)Math.Clamp(dto.ActiveChannel, 0, 2);

            if (restored > 0)
            {
                project.StatusMessage = L.T(
                    $"Restored {restored} layer(s) from autosave.",
                    $"Restauradas {restored} camada(s) do salvamento automático.");
                return true;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to restore TexFrenzy autosave.");
        }
        return false;
    }

    public static void ClearAutosave()
    {
        lock (SaveLock)
        {
            try
            {
                var dir = GetAutosaveDir();
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch (Exception ex)
            {
                Plugin.Log.Warning(ex, "Failed to clear TexFrenzy autosave.");
            }
        }
    }

    private static ChannelDto SerializeChannel(ChannelDocument doc, string layersDir, HashSet<string> activeFiles)
    {
        var dto = new ChannelDto
        {
            TargetGamePath = doc.TargetGamePath,
            SelectedLayerId = doc.SelectedLayerId?.ToString() ?? string.Empty
        };

        foreach (var l in doc.Layers)
        {
            var imgFile = $"{l.Id:N}.png";
            activeFiles.Add(imgFile);
            var imgPath = Path.Combine(layersDir, imgFile);
            if (!File.Exists(imgPath))
                File.WriteAllBytes(imgPath, PngCodec.Encode(l.SourceImage));

            string? maskFile = null;
            if (l.Mask != null && l.MaskSize > 0)
            {
                maskFile = $"{l.Id:N}_mask.bin";
                activeFiles.Add(maskFile);
                File.WriteAllBytes(Path.Combine(layersDir, maskFile), l.Mask);
            }

            dto.Layers.Add(new LayerDto
            {
                Id = l.Id.ToString("N"),
                Name = l.Name,
                SourceDescription = l.SourceDescription,
                DetectedGamePath = l.DetectedGamePath,
                Visible = l.Visible,
                Locked = l.Locked,
                Opacity = l.Opacity,
                BlendMode = (int)l.BlendMode,
                OffsetX = l.OffsetX,
                OffsetY = l.OffsetY,
                Scale = l.Scale,
                RotationDeg = l.RotationDeg,
                FlipH = l.FlipH,
                FlipV = l.FlipV,
                BgRemoval = (int)l.BgRemoval,
                KeyR = l.KeyColor.X,
                KeyG = l.KeyColor.Y,
                KeyB = l.KeyColor.Z,
                Tolerance = l.Tolerance,
                Feather = l.Feather,
                InvertRemoval = l.InvertRemoval,
                PreserveDarkInk = l.PreserveDarkInk,
                ProtectUnderlyingScales = l.ProtectUnderlyingScales,
                ScaleProtectMode = (int)l.ScaleProtectMode,
                ScaleProtectThreshold = l.ScaleProtectThreshold,
                ScaleColR = l.ScaleProtectColor.X,
                ScaleColG = l.ScaleProtectColor.Y,
                ScaleColB = l.ScaleProtectColor.Z,
                HueShift = l.HueShift,
                Saturation = l.Saturation,
                Brightness = l.Brightness,
                Contrast = l.Contrast,
                TintR = l.TintColor.X,
                TintG = l.TintColor.Y,
                TintB = l.TintColor.Z,
                TintStrength = l.TintStrength,
                ImageFile = imgFile,
                MaskFile = maskFile,
                MaskSize = l.MaskSize
            });
        }

        return dto;
    }

    private static int RestoreChannel(ChannelDto? dto, ChannelDocument doc, string layersDir)
    {
        if (dto == null) return 0;
        doc.TargetGamePath = dto.TargetGamePath ?? string.Empty;
        doc.Layers.Clear();

        var count = 0;
        foreach (var l in dto.Layers)
        {
            var imgPath = Path.Combine(layersDir, l.ImageFile);
            if (!File.Exists(imgPath)) continue;

            var img = PngCodec.Decode(File.ReadAllBytes(imgPath));
            var layer = new TextureLayer(l.Name, img)
            {
                SourceDescription = l.SourceDescription ?? string.Empty,
                DetectedGamePath = l.DetectedGamePath ?? string.Empty,
                Visible = l.Visible,
                Locked = l.Locked,
                Opacity = l.Opacity,
                BlendMode = (BlendMode)l.BlendMode,
                OffsetX = l.OffsetX,
                OffsetY = l.OffsetY,
                Scale = l.Scale <= 0.01f ? 1f : l.Scale,
                RotationDeg = l.RotationDeg,
                FlipH = l.FlipH,
                FlipV = l.FlipV,
                BgRemoval = (BgRemovalMode)l.BgRemoval,
                KeyColor = new Vector3(l.KeyR, l.KeyG, l.KeyB),
                Tolerance = l.Tolerance,
                Feather = l.Feather,
                InvertRemoval = l.InvertRemoval,
                PreserveDarkInk = l.PreserveDarkInk,
                ProtectUnderlyingScales = l.ProtectUnderlyingScales,
                ScaleProtectMode = (ScaleProtectMode)Math.Clamp(l.ScaleProtectMode, 0, 3),
                ScaleProtectThreshold = l.ScaleProtectThreshold <= 0.01f ? 0.18f : l.ScaleProtectThreshold,
                ScaleProtectColor = new Vector3(l.ScaleColR, l.ScaleColG, l.ScaleColB),
                HueShift = l.HueShift,
                Saturation = l.Saturation,
                Brightness = l.Brightness,
                Contrast = l.Contrast,
                TintColor = new Vector3(l.TintR, l.TintG, l.TintB),
                TintStrength = l.TintStrength
            };

            if (!string.IsNullOrEmpty(l.MaskFile) && l.MaskSize > 0)
            {
                var maskPath = Path.Combine(layersDir, l.MaskFile);
                if (File.Exists(maskPath))
                {
                    var maskBytes = File.ReadAllBytes(maskPath);
                    if (maskBytes.Length == l.MaskSize * l.MaskSize)
                    {
                        layer.EnsureMask(l.MaskSize);
                        Buffer.BlockCopy(maskBytes, 0, layer.Mask!, 0, maskBytes.Length);
                    }
                }
            }

            doc.Layers.Add(layer);
            count++;
        }

        doc.SelectedLayerId = doc.Layers.Count > 0 ? doc.Layers[^1].Id : null;
        doc.Dirty = true;
        return count;
    }

    private sealed class SessionDto
    {
        public int ActiveChannel { get; set; }
        public ChannelDto? Diffuse { get; set; }
        public ChannelDto? Normal { get; set; }
        public ChannelDto? Multi { get; set; }
    }

    private sealed class ChannelDto
    {
        public string TargetGamePath { get; set; } = string.Empty;
        public string SelectedLayerId { get; set; } = string.Empty;
        public List<LayerDto> Layers { get; set; } = [];
    }

    private sealed class LayerDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string SourceDescription { get; set; } = string.Empty;
        public string DetectedGamePath { get; set; } = string.Empty;
        public bool Visible { get; set; } = true;
        public bool Locked { get; set; }
        public float Opacity { get; set; } = 1f;
        public int BlendMode { get; set; }
        public float OffsetX { get; set; }
        public float OffsetY { get; set; }
        public float Scale { get; set; } = 1f;
        public float RotationDeg { get; set; }
        public bool FlipH { get; set; }
        public bool FlipV { get; set; }
        public int BgRemoval { get; set; }
        public float KeyR { get; set; }
        public float KeyG { get; set; }
        public float KeyB { get; set; }
        public float Tolerance { get; set; }
        public float Feather { get; set; }
        public bool InvertRemoval { get; set; }
        public bool PreserveDarkInk { get; set; }
        public bool ProtectUnderlyingScales { get; set; }
        public int ScaleProtectMode { get; set; }
        public float ScaleProtectThreshold { get; set; } = 0.18f;
        public float ScaleColR { get; set; } = 0.88f;
        public float ScaleColG { get; set; } = 0.86f;
        public float ScaleColB { get; set; } = 0.82f;
        public float HueShift { get; set; }
        public float Saturation { get; set; }
        public float Brightness { get; set; }
        public float Contrast { get; set; }
        public float TintR { get; set; } = 1f;
        public float TintG { get; set; } = 1f;
        public float TintB { get; set; } = 1f;
        public float TintStrength { get; set; }
        public string ImageFile { get; set; } = string.Empty;
        public string? MaskFile { get; set; }
        public int MaskSize { get; set; }
    }
}
