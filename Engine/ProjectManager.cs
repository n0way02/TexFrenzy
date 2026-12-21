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
    public string CurrentProjectName { get; set; } = string.Empty;

    private sealed class HistoryState
    {
        public TextureChannel Channel { get; init; }
        public Guid? SelectedLayerId { get; init; }
        public List<LayerSnapshot> Layers { get; init; } = [];
    }

    private sealed class LayerSnapshot
    {
        public TextureLayer LayerRef { get; init; } = null!;
        public bool Visible { get; init; }
        public bool Locked { get; init; }
        public float Opacity { get; init; }
        public BlendMode BlendMode { get; init; }
        public float OffsetX { get; init; }
        public float OffsetY { get; init; }
        public float Scale { get; init; }
        public float RotationDeg { get; init; }
        public bool FlipH { get; init; }
        public bool FlipV { get; init; }
        public BgRemovalMode BgRemoval { get; init; }
        public Vector3 KeyColor { get; init; }
        public float Tolerance { get; init; }
        public float Feather { get; init; }
        public bool InvertRemoval { get; init; }
        public bool PreserveDarkInk { get; init; }
        public bool ProtectUnderlyingScales { get; init; }
        public ScaleProtectMode ScaleProtectMode { get; init; }
        public float ScaleProtectThreshold { get; init; }
        public Vector3 ScaleProtectColor { get; init; }
        public float HueShift { get; init; }
        public float Saturation { get; init; }
        public float Brightness { get; init; }
        public float Contrast { get; init; }
        public Vector3 TintColor { get; init; }
        public float TintStrength { get; init; }
        public int MaskSize { get; init; }
        public byte[]? MaskCopy { get; init; }
    }

    private readonly List<HistoryState> _undoStack = [];
    private readonly List<HistoryState> _redoStack = [];
    private RgbaImage? _pendingGpuUpload;
    private readonly object _sync = new();
    private bool _autosavePending;
    private DateTime _lastEditUtc = DateTime.MinValue;
    private bool _isSaving;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public int UndoCount => _undoStack.Count;
    public int RedoCount => _redoStack.Count;

    private HistoryState CaptureState(ChannelDocument doc)
    {
        var st = new HistoryState
        {
            Channel = doc.Channel,
            SelectedLayerId = doc.SelectedLayerId
        };
        foreach (var l in doc.Layers)
        {
            st.Layers.Add(new LayerSnapshot
            {
                LayerRef = l,
                Visible = l.Visible,
                Locked = l.Locked,
                Opacity = l.Opacity,
                BlendMode = l.BlendMode,
                OffsetX = l.OffsetX,
                OffsetY = l.OffsetY,
                Scale = l.Scale,
                RotationDeg = l.RotationDeg,
                FlipH = l.FlipH,
                FlipV = l.FlipV,
                BgRemoval = l.BgRemoval,
                KeyColor = l.KeyColor,
                Tolerance = l.Tolerance,
                Feather = l.Feather,
                InvertRemoval = l.InvertRemoval,
                PreserveDarkInk = l.PreserveDarkInk,
                ProtectUnderlyingScales = l.ProtectUnderlyingScales,
                ScaleProtectMode = l.ScaleProtectMode,
                ScaleProtectThreshold = l.ScaleProtectThreshold,
                ScaleProtectColor = l.ScaleProtectColor,
                HueShift = l.HueShift,
                Saturation = l.Saturation,
                Brightness = l.Brightness,
                Contrast = l.Contrast,
                TintColor = l.TintColor,
                TintStrength = l.TintStrength,
                MaskSize = l.MaskSize,
                MaskCopy = l.Mask != null ? (byte[])l.Mask.Clone() : null
            });
        }
        return st;
    }

    private void ApplyState(HistoryState st)
    {
        ActiveChannel = st.Channel;
        var doc = ActiveDoc;
        doc.Layers.Clear();
        foreach (var s in st.Layers)
        {
            var l = s.LayerRef;
            l.Visible = s.Visible;
            l.Locked = s.Locked;
            l.Opacity = s.Opacity;
            l.BlendMode = s.BlendMode;
            l.OffsetX = s.OffsetX;
            l.OffsetY = s.OffsetY;
            l.Scale = s.Scale;
            l.RotationDeg = s.RotationDeg;
            l.FlipH = s.FlipH;
            l.FlipV = s.FlipV;
            l.BgRemoval = s.BgRemoval;
            l.KeyColor = s.KeyColor;
            l.Tolerance = s.Tolerance;
            l.Feather = s.Feather;
            l.InvertRemoval = s.InvertRemoval;
            l.PreserveDarkInk = s.PreserveDarkInk;
            l.ProtectUnderlyingScales = s.ProtectUnderlyingScales;
            l.ScaleProtectMode = s.ScaleProtectMode;
            l.ScaleProtectThreshold = s.ScaleProtectThreshold;
            l.ScaleProtectColor = s.ScaleProtectColor;
            l.HueShift = s.HueShift;
            l.Saturation = s.Saturation;
            l.Brightness = s.Brightness;
            l.Contrast = s.Contrast;
            l.TintColor = s.TintColor;
            l.TintStrength = s.TintStrength;
            if (s.MaskCopy != null && s.MaskSize > 0)
            {
                l.EnsureMask(s.MaskSize);
                Buffer.BlockCopy(s.MaskCopy, 0, l.Mask!, 0, s.MaskCopy.Length);
            }
            else if (l.Mask != null)
            {
                l.ResetMask();
            }
            doc.Layers.Add(l);
        }
        doc.SelectedLayerId = st.SelectedLayerId;
        MarkDirty(doc);
    }

    public void PushUndo(ChannelDocument? doc = null)
    {
        var target = doc ?? ActiveDoc;
        _undoStack.Add(CaptureState(target));
        if (_undoStack.Count > 35)
            _undoStack.RemoveAt(0);
        _redoStack.Clear();
    }

    public bool Undo()
    {
        if (_undoStack.Count == 0) return false;
        var prev = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        var curDoc = prev.Channel switch
        {
            TextureChannel.Normal => Normal,
            TextureChannel.Multi  => Multi,
            _                     => Diffuse
        };
        _redoStack.Add(CaptureState(curDoc));
        ApplyState(prev);
        StatusMessage = L.T("Undid last action.", "Última alteração desfeita.");
        return true;
    }

    public bool Redo()
    {
        if (_redoStack.Count == 0) return false;
        var next = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        var curDoc = next.Channel switch
        {
            TextureChannel.Normal => Normal,
            TextureChannel.Multi  => Multi,
            _                     => Diffuse
        };
        _undoStack.Add(CaptureState(curDoc));
        ApplyState(next);
        StatusMessage = L.T("Redid action.", "Alteração refeita.");
        return true;
    }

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
        _redoStack.Clear();
        PreviewWrap?.Dispose();
        PreviewWrap = null;
        LastPreviewImage = null;
        CurrentProjectName = string.Empty;
        _autosavePending = false;
        WorkspacePersistence.ClearAutosave();
        StatusMessage = L.T("Cleared workspace.", "Projeto limpo.");
    }

    public void ResetHistory()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }

    public void SaveNowSync()
    {
        _autosavePending = false;
        WorkspacePersistence.SaveSession(this);
    }

    public void AddLayer(TextureLayer layer, ChannelDocument? doc = null)
    {
        var target = doc ?? ActiveDoc;
        PushUndo(target);
        if (target.Channel == TextureChannel.Normal && target.Layers.Count > 0)
            layer.BlendMode = BlendMode.NormalMapRnm;

        if (string.IsNullOrWhiteSpace(target.TargetGamePath) && !string.IsNullOrWhiteSpace(layer.DetectedGamePath))
            target.TargetGamePath = layer.DetectedGamePath;

        target.Layers.Add(layer);
        target.SelectedLayerId = layer.Id;
        MarkDirty(target);
    }

    public void PushMaskUndo(TextureLayer layer) => PushUndo(ActiveDoc);

    public bool UndoMask() => Undo();

    /// <summary>Paints a soft circular brush dab on the selected layer's alpha mask (with optional Horizontal Symmetry).</summary>
    public void PaintMaskAt(TextureLayer layer, float u, float v, float radiusNorm, float hardness, bool erase, bool mirrorX = false)
    {
        layer.EnsureMask();
        PaintMaskDab(layer.Mask!, layer.MaskSize, u, v, radiusNorm, hardness, erase);
        if (mirrorX)
            PaintMaskDab(layer.Mask!, layer.MaskSize, 1f - u, v, radiusNorm, hardness, erase);

        ActiveDoc.Dirty = true;
        _autosavePending = true;
        _lastEditUtc = DateTime.UtcNow;
    }

    private static void PaintMaskDab(byte[] mask, int size, float u, float v, float radiusNorm, float hardness, bool erase)
    {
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
