using System;
using System.Collections.Generic;
using System.Numerics;
using TexFrenzy.Imaging;

namespace TexFrenzy.Engine;

public enum TextureChannel
{
    Diffuse = 0,
    Normal = 1,
    Multi = 2
}

public enum BlendMode
{
    Normal = 0,
    Multiply = 1,
    Darken = 2,
    Overlay = 3,
    Screen = 4,
    SoftLight = 5,
    Add = 6,
    NormalMapRnm = 7
}

public enum BgRemovalMode
{
    None = 0,
    BaseSkinDiff = 1,
    ChromaKey = 2,
    DarkInkLuma = 3,
    LightGlowLuma = 4,
    SkinDivideMultiply = 5
}

public enum ScaleProtectMode
{
    AutoAnyColor = 0,
    DarkScales = 1,
    LightScales = 2,
    CustomColor = 3
}

public enum EditorTool
{
    PanZoom = 0,
    MoveLayer = 1,
    EraseMask = 2,
    RestoreMask = 3,
    Eyedropper = 4
}

public sealed class TextureLayer
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; } = "Layer";
    public string SourceDescription { get; set; } = string.Empty;
    public string DetectedGamePath { get; set; } = string.Empty;

    public bool Visible { get; set; } = true;
    public bool Locked { get; set; }
    public float Opacity { get; set; } = 1.0f;
    public BlendMode BlendMode { get; set; } = BlendMode.Normal;

    // Transform (normalized UV coordinates: OffsetX/Y in -1..1, Scale=1 fills canvas)
    public float OffsetX { get; set; }
    public float OffsetY { get; set; }
    public float Scale { get; set; } = 1.0f;
    public float RotationDeg { get; set; }
    public bool FlipH { get; set; }
    public bool FlipV { get; set; }

    // Background removal / extraction
    public BgRemovalMode BgRemoval { get; set; } = BgRemovalMode.None;
    public Vector3 KeyColor { get; set; } = new(0.86f, 0.72f, 0.64f);
    public float Tolerance { get; set; } = 0.14f;
    public float Feather { get; set; } = 0.08f;
    public bool InvertRemoval { get; set; }
    public bool PreserveDarkInk { get; set; }
    // Blend-If: protect underlying Au Ra scales (supports Auto any color, Dark Xaela, Light Raen, or Custom color!)
    public bool ProtectUnderlyingScales { get; set; }
    public ScaleProtectMode ScaleProtectMode { get; set; } = ScaleProtectMode.AutoAnyColor;
    public float ScaleProtectThreshold { get; set; } = 0.18f;
    public Vector3 ScaleProtectColor { get; set; } = new(0.88f, 0.86f, 0.82f);

    // Color adjustments
    public float HueShift { get; set; }      // -180..180
    public float Saturation { get; set; }    // -1..1
    public float Brightness { get; set; }    // -1..1
    public float Contrast { get; set; }      // -1..1
    public Vector3 TintColor { get; set; } = Vector3.One;
    public float TintStrength { get; set; }  // 0..1

    // Pixel buffers
    public RgbaImage SourceImage { get; set; }
    public RgbaImage? CachedPreview { get; set; }

    // Paintable alpha mask (0 = erased, 255 = fully visible), stored at MaskSize x MaskSize
    public int MaskSize { get; private set; }
    public byte[]? Mask { get; private set; }

    public TextureLayer(string name, RgbaImage sourceImage)
    {
        Name = name;
        SourceImage = sourceImage;
    }

    public void EnsureMask(int size = 512)
    {
        if (Mask != null && MaskSize == size) return;
        MaskSize = size;
        Mask = new byte[size * size];
        Array.Fill(Mask, (byte)255);
    }

    public void ResetMask()
    {
        if (Mask != null)
            Array.Fill(Mask, (byte)255);
    }

    public void InvertMask()
    {
        EnsureMask();
        for (var i = 0; i < Mask!.Length; i++)
            Mask[i] = (byte)(255 - Mask[i]);
    }

    public void ResetTransform()
    {
        OffsetX = 0f;
        OffsetY = 0f;
        Scale = 1f;
        RotationDeg = 0f;
        FlipH = false;
        FlipV = false;
    }

    public void ResetColor()
    {
        HueShift = 0f;
        Saturation = 0f;
        Brightness = 0f;
        Contrast = 0f;
        TintColor = Vector3.One;
        TintStrength = 0f;
    }

    public RgbaImage GetImageForResolution(int res)
    {
        if (res >= SourceImage.Width && res >= SourceImage.Height)
            return SourceImage;
        if (CachedPreview != null && CachedPreview.Width == res && CachedPreview.Height == res)
            return CachedPreview;
        CachedPreview = SourceImage.Resize(res, res);
        return CachedPreview;
    }

    public TextureLayer Duplicate()
    {
        var copy = new TextureLayer(Name + " (Copy)", SourceImage.Clone())
        {
            SourceDescription = SourceDescription,
            DetectedGamePath = DetectedGamePath,
            Visible = Visible,
            Opacity = Opacity,
            BlendMode = BlendMode,
            OffsetX = OffsetX,
            OffsetY = OffsetY,
            Scale = Scale,
            RotationDeg = RotationDeg,
            FlipH = FlipH,
            FlipV = FlipV,
            BgRemoval = BgRemoval,
            KeyColor = KeyColor,
            Tolerance = Tolerance,
            Feather = Feather,
            InvertRemoval = InvertRemoval,
            PreserveDarkInk = PreserveDarkInk,
            ProtectUnderlyingScales = ProtectUnderlyingScales,
            ScaleProtectMode = ScaleProtectMode,
            ScaleProtectThreshold = ScaleProtectThreshold,
            ScaleProtectColor = ScaleProtectColor,
            HueShift = HueShift,
            Saturation = Saturation,
            Brightness = Brightness,
            Contrast = Contrast,
            TintColor = TintColor,
            TintStrength = TintStrength
        };
        if (Mask != null)
        {
            copy.MaskSize = MaskSize;
            copy.Mask = (byte[])Mask.Clone();
        }
        return copy;
    }
}

public sealed class ChannelDocument
{
    public TextureChannel Channel { get; }
    public string TargetGamePath { get; set; } = string.Empty;
    public List<TextureLayer> Layers { get; } = [];
    public Guid? SelectedLayerId { get; set; }
    public bool Dirty { get; set; } = true;

    public ChannelDocument(TextureChannel channel)
    {
        Channel = channel;
    }

    public TextureLayer? SelectedLayer
    {
        get
        {
            if (SelectedLayerId == null) return Layers.Count > 0 ? Layers[^1] : null;
            return Layers.Find(l => l.Id == SelectedLayerId.Value) ?? (Layers.Count > 0 ? Layers[^1] : null);
        }
    }
}
