using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using TexFrenzy.Imaging;

namespace TexFrenzy.Engine;

/// <summary>
/// Manages the 3 texture channels (Diffuse, Normal, Multi), GPU preview texture upload,
/// brush mask painting with Undo stack, and background compositing.
/// </summary>
public sealed class ProjectManager : IDisposable
{
    public ChannelDocument Diffuse { get; } = new(TextureChannel.Diffuse);
    public ChannelDocument Normal { get; } = new(TextureChannel.Normal);
    public ChannelDocument Multi { get; } = new(TextureChannel.Multi);

    public TextureChannel ActiveChannel { get; set; } = TextureChannel.Diffuse;
    public ChannelDocument ActiveDoc => ActiveChannel switch
    {
        TextureChannel.Normal => Normal,
        TextureChannel.Multi => Multi,
        _ => Diffuse
    };

    public RgbaImage? LastPreviewImage { get; private set; }
    public IDalamudTextureWrap? PreviewWrap { get; private set; }
    public bool IsCompositing { get; private set; }
    public string StatusMessage { get; set; } = string.Empty;

    private readonly Stack<(Guid LayerId, byte[] MaskSnapshot)> _undoStack = new();
    private RgbaImage? _pendingGpuUpload;
    private readonly object _sync = new();
    private bool _autosavePending;
    private DateTime _lastEditUtc = DateTime.MinValue;
    private bool _isSaving;

    public void MarkDirty(ChannelDocument? doc = null)
    {
        (doc ?? ActiveDoc).Dirty = true;
        _autosavePending = true;
        _lastEditUtc = DateTime.UtcNow;
    }

    public void ClearAll()
    {
        Diffuse.Layers.Clear(); Diffuse.TargetGamePath = string.Empty; Diffuse.SelectedLayerId = null; Diffuse.Dirty = true;
        Normal.Layers.Clear();  Normal.TargetGamePath = string.Empty;  Normal.SelectedLayerId = null;  Normal.Dirty = true;
        Multi.Layers.Clear();   Multi.TargetGamePath = string.Empty;   Multi.SelectedLayerId = null;   Multi.Dirty = true;
        _undoStack.Clear();
        PreviewWrap?.Dispose();
        PreviewWrap = null;
        LastPreviewImage = null;
        _autosavePending = false;
        WorkspacePersistence.ClearAutosave();
        StatusMessage = L.T("Cleared workspace.", "Projeto limpo.");
    }

    public void SaveNowSync()
    {
        _autosavePending = false;
        WorkspacePersistence.SaveSession(this);
    }

    public void AddLayer(TextureLayer layer, ChannelDocument? doc = null)
    {
        var target = doc ?? ActiveDoc;
        if (target.Channel == TextureChannel.Normal && target.Layers.Count > 0)
            layer.BlendMode = BlendMode.NormalMapRnm;

        if (string.IsNullOrWhiteSpace(target.TargetGamePath) && !string.IsNullOrWhiteSpace(layer.DetectedGamePath))
            target.TargetGamePath = layer.DetectedGamePath;

        target.Layers.Add(layer);
        target.SelectedLayerId = layer.Id;
        MarkDirty(target);
    }

    public void PushMaskUndo(TextureLayer layer)
    {
        layer.EnsureMask();
        if (_undoStack.Count >= 20)
        {
            // Keep memory bounded
            var keep = new List<(Guid, byte[])>(_undoStack);
            keep.RemoveAt(keep.Count - 1);
            _undoStack.Clear();
            for (var i = keep.Count - 1; i >= 0; i--)
                _undoStack.Push(keep[i]);
        }
        _undoStack.Push((layer.Id, (byte[])layer.Mask!.Clone()));
    }

    public bool UndoMask()
    {
        if (_undoStack.Count == 0) return false;
        var (layerId, snapshot) = _undoStack.Pop();
        var layer = ActiveDoc.Layers.Find(l => l.Id == layerId);
        if (layer?.Mask == null || layer.Mask.Length != snapshot.Length) return false;
        Buffer.BlockCopy(snapshot, 0, layer.Mask, 0, snapshot.Length);
        ActiveDoc.Dirty = true;
        return true;
    }

    public bool CanUndo => _undoStack.Count > 0;

    /// <summary>Paints a soft circular brush dab on the selected layer's alpha mask.</summary>
    public void PaintMaskAt(TextureLayer layer, float u, float v, float radiusNorm, float hardness, bool erase)
    {
        layer.EnsureMask();
        var mask = layer.Mask!;
        var size = layer.MaskSize;
        var cx = u * size;
        var cy = v * size;
        var rPx = MathF.Max(1f, radiusNorm * size);
        var rSq = rPx * rPx;

        var minX = Math.Clamp((int)MathF.Floor(cx - rPx), 0, size - 1);
        var maxX = Math.Clamp((int)MathF.Ceiling(cx + rPx), 0, size - 1);
        var minY = Math.Clamp((int)MathF.Floor(cy - rPx), 0, size - 1);
        var maxY = Math.Clamp((int)MathF.Ceiling(cy + rPx), 0, size - 1);

        var targetVal = erase ? 0f : 255f;
        var hard = Math.Clamp(hardness, 0.05f, 0.99f);

        for (var y = minY; y <= maxY; y++)
        {
            var dy = y - cy;
            var row = y * size;
            for (var x = minX; x <= maxX; x++)
            {
                var dx = x - cx;
                var dSq = dx * dx + dy * dy;
                if (dSq > rSq) continue;

                var dist = MathF.Sqrt(dSq) / rPx;
                var falloff = dist <= hard ? 1f : 1f - (dist - hard) / (1f - hard);
                falloff = falloff * falloff * (3f - 2f * falloff);

                var idx = row + x;
                var cur = (float)mask[idx];
                var next = cur + (targetVal - cur) * falloff;
                mask[idx] = (byte)Math.Clamp((int)(next + 0.5f), 0, 255);
            }
        }

        ActiveDoc.Dirty = true;
    }

    /// <summary>Samples RGB color at normalized canvas UV from the selected layer's source image.</summary>
    public Vector3? SampleColorAt(TextureLayer layer, float u, float v)
    {
        var img = layer.SourceImage;
        var x = Math.Clamp((int)(u * img.Width), 0, img.Width - 1);
        var y = Math.Clamp((int)(v * img.Height), 0, img.Height - 1);
        var i = (y * img.Width + x) * 4;
        return new Vector3(img.Pixels[i] / 255f, img.Pixels[i + 1] / 255f, img.Pixels[i + 2] / 255f);
    }

    /// <summary>Called once per frame on the UI thread to upload ready previews and dispatch async composites.</summary>
    public void Update()
    {
        // Upload completed composite to GPU on UI thread
        RgbaImage? toUpload = null;
        lock (_sync)
        {
            if (_pendingGpuUpload != null)
            {
                toUpload = _pendingGpuUpload;
                _pendingGpuUpload = null;
            }
        }

        if (toUpload != null)
        {
            try
            {
                var old = PreviewWrap;
                var spec = RawImageSpecification.Rgba32(toUpload.Width, toUpload.Height);
                PreviewWrap = Plugin.TextureProvider.CreateFromRaw(spec, toUpload.Pixels, "TexFrenzy.Preview");
                LastPreviewImage = toUpload;
                old?.Dispose();
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Failed to upload preview texture to GPU.");
            }
        }

        // Background debounced autosave (1.5s after last edit so crashes/reloads never lose work!)
        if (_autosavePending && !_isSaving && (DateTime.UtcNow - _lastEditUtc).TotalSeconds >= 1.5)
        {
            _autosavePending = false;
            _isSaving = true;
            Task.Run(() =>
            {
                try { WorkspacePersistence.SaveSession(this); }
                finally { _isSaving = false; }
            });
        }

        var doc = ActiveDoc;
        if (doc.Dirty && !IsCompositing)
        {
            doc.Dirty = false;
            IsCompositing = true;
            var res = Math.Clamp(Plugin.Config.PreviewResolution, 256, 2048);

            Task.Run(() =>
            {
                try
                {
                    var img = LayerCompositor.Composite(doc, res, res);
                    lock (_sync)
                    {
                        _pendingGpuUpload = img;
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.Error(ex, "Preview composite failed.");
                }
                finally
                {
                    IsCompositing = false;
                }
            });
        }
    }

    public RgbaImage RenderFullResolution(ChannelDocument doc)
    {
        var res = Plugin.Config.ExportResolution;
        if (res <= 0)
        {
            res = 1024;
            foreach (var l in doc.Layers)
                if (l.Visible) res = Math.Max(res, Math.Max(l.SourceImage.Width, l.SourceImage.Height));
        }
        res = Math.Clamp(res, 512, 4096);
        return LayerCompositor.Composite(doc, res, res);
    }

    public void Dispose()
    {
        SaveNowSync();
        PreviewWrap?.Dispose();
        PreviewWrap = null;
    }
}
