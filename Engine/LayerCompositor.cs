using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using TexFrenzy.Imaging;

namespace TexFrenzy.Engine;

/// <summary>
/// Multi-threaded RGBA layer compositor supporting:
/// - 8 Blend Modes (Normal, Multiply, Darken, Overlay, Screen, SoftLight, Add, Reoriented Normal Mapping)
/// - Per-layer Transform (position, scale, rotation, flip H/V)
/// - Automatic Background Removal (Base Skin Diff, Chroma Key, Dark Ink, Light Glow)
/// - Paintable Alpha Masks (Eraser / Restore brush)
/// - Color Adjustments (Hue, Saturation, Brightness, Contrast, Tint)
/// </summary>
public static class LayerCompositor
{
    public static RgbaImage Composite(ChannelDocument doc, int width, int height)
    {
        var output = new RgbaImage(width, height);
        var dst = output.Pixels;

        // Default background for Normal map is flat tangent-space normal (128, 128, 255, 255)
        if (doc.Channel == TextureChannel.Normal)
            output.Clear(128, 128, 255, 255);

        if (doc.Layers.Count == 0)
            return output;

        // First visible layer acts as the reference base skin for BaseSkinDiff & Auto Scale Protection
        RgbaImage? baseRef = null;
        foreach (var layer in doc.Layers)
        {
            if (layer.Visible)
            {
                baseRef = layer.GetImageForResolution(width);
                break;
            }
        }
        var basePixels = baseRef?.Pixels;
        var baseW = baseRef?.Width ?? 0;
        var baseH = baseRef?.Height ?? 0;
        var baseSkinColor = baseRef != null
            ? BackgroundRemover.EstimateDominantSkinColor(baseRef)
            : new System.Numerics.Vector3(0.80f, 0.68f, 0.60f);
        var baseSkinSat = GetChroma(baseSkinColor.X, baseSkinColor.Y, baseSkinColor.Z);
        var baseSkinLuma = baseSkinColor.X * 0.299f + baseSkinColor.Y * 0.587f + baseSkinColor.Z * 0.114f;

        foreach (var layer in doc.Layers)
        {
            if (!layer.Visible || layer.Opacity <= 0.001f)
                continue;

            var srcImg = layer.GetImageForResolution(width);
            var src = srcImg.Pixels;
            var sw = srcImg.Width;
            var sh = srcImg.Height;

            var isIdentityTransform =
                MathF.Abs(layer.OffsetX) < 0.0001f &&
                MathF.Abs(layer.OffsetY) < 0.0001f &&
                MathF.Abs(layer.Scale - 1f) < 0.0001f &&
                MathF.Abs(layer.RotationDeg) < 0.01f &&
                !layer.FlipH && !layer.FlipV &&
                sw == width && sh == height;

            var hasColorAdj =
                MathF.Abs(layer.HueShift) > 0.5f ||
                MathF.Abs(layer.Saturation) > 0.005f ||
                MathF.Abs(layer.Brightness) > 0.005f ||
                MathF.Abs(layer.Contrast) > 0.005f ||
                layer.TintStrength > 0.005f;

            var rad = -layer.RotationDeg * (MathF.PI / 180f);
            var cosR = MathF.Cos(rad);
            var sinR = MathF.Sin(rad);
            var invScale = 1f / MathF.Max(0.01f, layer.Scale);
            var mask = layer.Mask;
            var maskSize = layer.MaskSize;
            var useBaseDiff = layer.BgRemoval == BgRemovalMode.BaseSkinDiff && baseRef != null && baseRef != srcImg;

            var keyR = layer.KeyColor.X;
            var keyG = layer.KeyColor.Y;
            var keyB = layer.KeyColor.Z;
            var tol = layer.Tolerance;
            var fth = layer.Feather;
            var invRem = layer.InvertRemoval;
            var keepInk = layer.PreserveDarkInk;
            var bgMode = layer.BgRemoval;
            var blendMode = layer.BlendMode;
            var opacity = Math.Clamp(layer.Opacity, 0f, 1f);
            var protectScales = layer.ProtectUnderlyingScales;
            var scaleMode = layer.ScaleProtectMode;
            var scaleThresh = Math.Clamp(layer.ScaleProtectThreshold, 0.02f, 0.85f);
            var scaleColR = layer.ScaleProtectColor.X;
            var scaleColG = layer.ScaleProtectColor.Y;
            var scaleColB = layer.ScaleProtectColor.Z;
            var bsR = baseSkinColor.X;
            var bsG = baseSkinColor.Y;
            var bsB = baseSkinColor.Z;

            var hue = layer.HueShift;
            var sat = layer.Saturation;
            var bri = layer.Brightness;
            var con = layer.Contrast;
            var tintR = layer.TintColor.X;
            var tintG = layer.TintColor.Y;
            var tintB = layer.TintColor.Z;
            var tintStr = layer.TintStrength;

            Parallel.For(0, height, y =>
            {
                var dstRow = y * width * 4;
                var ny = (y + 0.5f) / height;

                for (var x = 0; x < width; x++)
                {
                    float sr, sg, sb, sa;

                    if (isIdentityTransform)
                    {
                        var si = dstRow + x * 4;
                        sr = src[si] * (1f / 255f);
                        sg = src[si + 1] * (1f / 255f);
                        sb = src[si + 2] * (1f / 255f);
                        sa = src[si + 3] * (1f / 255f);
                    }
                    else
                    {
                        var nx = (x + 0.5f) / width;
                        // Transform around canvas center (0.5, 0.5)
                        var dx = nx - 0.5f - layer.OffsetX;
                        var dy = ny - 0.5f - layer.OffsetY;
                        var rx = (dx * cosR - dy * sinR) * invScale;
                        var ry = (dx * sinR + dy * cosR) * invScale;
                        if (layer.FlipH) rx = -rx;
                        if (layer.FlipV) ry = -ry;
                        var u = rx + 0.5f;
                        var v = ry + 0.5f;

                        if (u < 0f || u >= 1f || v < 0f || v >= 1f)
                            continue;

                        SampleBilinear(src, sw, sh, u, v, out sr, out sg, out sb, out sa);
                    }

                    if (sa <= 0.001f)
                        continue;

                    // 1. Background extraction
                    var effectiveBlend = blendMode;
                    if (bgMode == BgRemovalMode.SkinDivideMultiply)
                    {
                        // Pro Photoshop technique: divide pixel by skin background color -> pure skin becomes (1,1,1)
                        // and smooth tattoo shading becomes clean multiply factor with ZERO holes or jagged edges!
                        var srSafe = MathF.Max(0.08f, keyR);
                        var sgSafe = MathF.Max(0.08f, keyG);
                        var sbSafe = MathF.Max(0.08f, keyB);
                        var nr = Math.Clamp(sr / srSafe, 0f, 1f);
                        var ng = Math.Clamp(sg / sgSafe, 0f, 1f);
                        var nb = Math.Clamp(sb / sbSafe, 0f, 1f);

                        // Apply tolerance cutoff so slight skin tone variations become pure 1.0 (completely invisible)
                        var darkness = 1f - MathF.Min(nr, MathF.Min(ng, nb));
                        var cut = Math.Clamp(tol * 0.65f, 0f, 0.5f);
                        var soft = Math.Max(0.02f, fth);
                        var inkMask = Math.Clamp((darkness - cut) / soft, 0f, 1f);
                        inkMask = inkMask * inkMask * (3f - 2f * inkMask);

                        sr = 1f - (1f - nr) * inkMask;
                        sg = 1f - (1f - ng) * inkMask;
                        sb = 1f - (1f - nb) * inkMask;
                        sa *= inkMask;
                        effectiveBlend = BlendMode.Multiply;
                        if (sa <= 0.001f) continue;
                    }
                    else if (bgMode != BgRemovalMode.None)
                    {
                        float br = keyR, bg = keyG, bb = keyB;
                        if (useBaseDiff && basePixels != null)
                        {
                            var bx = Math.Clamp((int)((x + 0.5f) * baseW / width), 0, baseW - 1);
                            var by = Math.Clamp((int)((y + 0.5f) * baseH / height), 0, baseH - 1);
                            var bi = (by * baseW + bx) * 4;
                            br = basePixels[bi] * (1f / 255f);
                            bg = basePixels[bi + 1] * (1f / 255f);
                            bb = basePixels[bi + 2] * (1f / 255f);
                        }
                        var mult = BackgroundRemover.ComputeAlphaMultiplier(
                            bgMode, sr, sg, sb, br, bg, bb, useBaseDiff,
                            keyR, keyG, keyB, tol, fth, invRem, keepInk);
                        sa *= mult;
                        if (sa <= 0.001f) continue;
                    }

                    // 2. Paintable alpha mask
                    if (mask != null && maskSize > 0)
                    {
                        var mx = Math.Clamp(x * maskSize / width, 0, maskSize - 1);
                        var my = Math.Clamp(y * maskSize / height, 0, maskSize - 1);
                        var mv = mask[my * maskSize + mx] * (1f / 255f);
                        sa *= mv;
                        if (sa <= 0.001f) continue;
                    }

                    // 3. Color adjustments
                    if (hasColorAdj)
                        ApplyColorAdjust(ref sr, ref sg, ref sb, hue, sat, bri, con, tintR, tintG, tintB, tintStr);

                    sa *= opacity;

                    // 4. Blend onto destination
                    var di = dstRow + x * 4;
                    var dr = dst[di] * (1f / 255f);
                    var dg = dst[di + 1] * (1f / 255f);
                    var db = dst[di + 2] * (1f / 255f);
                    var da = dst[di + 3] * (1f / 255f);

                    // 4a. Blend-If: Protect underlying Au Ra scales of ANY color (Dark Xaela, White/Beige Raen, Colored mods!)
                    if (protectScales && da > 0.05f)
                    {
                        float keepFactor = 1f;
                        switch (scaleMode)
                        {
                            case ScaleProtectMode.AutoAnyColor:
                            {
                                // Compare underlying base pixel against dominant skin tone,
                                // while excluding warm pink/brown natural skin shading & anatomical details!
                                float ur = dr, ug = dg, ub = db;
                                if (basePixels != null && baseRef != srcImg)
                                {
                                    var bx = Math.Clamp((int)((x + 0.5f) * baseW / width), 0, baseW - 1);
                                    var by = Math.Clamp((int)((y + 0.5f) * baseH / height), 0, baseH - 1);
                                    var bi = (by * baseW + bx) * 4;
                                    ur = basePixels[bi] * (1f / 255f);
                                    ug = basePixels[bi + 1] * (1f / 255f);
                                    ub = basePixels[bi + 2] * (1f / 255f);
                                }

                                var uLuma = ur * 0.299f + ug * 0.587f + ub * 0.114f;
                                var uChroma = GetChroma(ur, ug, ub);
                                var isWarmSkinHue = (ur > ug + 0.015f) && (ur > ub + 0.025f) && (ug >= ub - 0.02f);

                                // Natural skin shadows / blush / anatomical details are warm-hued, mid-luma, and not brighter than base skin
                                if (isWarmSkinHue && uLuma > 0.24f && uLuma < baseSkinLuma + 0.055f && uChroma > 0.045f)
                                {
                                    keepFactor = 1f;
                                    break;
                                }

                                var cdr = ur - bsR;
                                var cdg = ug - bsG;
                                var cdb = ub - bsB;
                                var rgbDist = MathF.Sqrt(cdr * cdr * 0.30f + cdg * cdg * 0.59f + cdb * cdb * 0.11f) * 1.45f;
                                var chromaDiff = MathF.Abs(uChroma - baseSkinSat) * 0.65f;
                                var scaleMetric = rgbDist + chromaDiff;
                                // Higher scaleMetric = more likely a scale -> reduce tattoo/tanline alpha to 0
                                var t = Math.Clamp((scaleMetric - scaleThresh) / 0.09f, 0f, 1f);
                                keepFactor = 1f - t * t * (3f - 2f * t);
                                break;
                            }
                            case ScaleProtectMode.DarkScales:
                            {
                                var dstLuma = dr * 0.299f + dg * 0.587f + db * 0.114f;
                                var t = Math.Clamp((dstLuma - scaleThresh) / 0.10f, 0f, 1f);
                                keepFactor = t * t * (3f - 2f * t);
                                break;
                            }
                            case ScaleProtectMode.LightScales:
                            {
                                var dstLuma = dr * 0.299f + dg * 0.587f + db * 0.114f;
                                var cut = 1f - scaleThresh;
                                var t = Math.Clamp((cut - dstLuma) / 0.10f, 0f, 1f);
                                keepFactor = t * t * (3f - 2f * t);
                                break;
                            }
                            case ScaleProtectMode.CustomColor:
                            {
                                var cdr = dr - scaleColR;
                                var cdg = dg - scaleColG;
                                var cdb = db - scaleColB;
                                var dist = MathF.Sqrt(cdr * cdr * 0.30f + cdg * cdg * 0.59f + cdb * cdb * 0.11f) * 1.45f;
                                var t = Math.Clamp((dist - scaleThresh) / 0.09f, 0f, 1f);
                                keepFactor = t * t * (3f - 2f * t);
                                break;
                            }
                        }

                        sa *= keepFactor;
                        if (sa <= 0.001f) continue;
                    }

                    float outR, outG, outB;
                    if (da <= 0.001f)
                    {
                        outR = sr; outG = sg; outB = sb;
                    }
                    else
                    {
                        BlendRgb(effectiveBlend, dr, dg, db, sr, sg, sb, out outR, out outG, out outB);
                        outR = dr + (outR - dr) * sa;
                        outG = dg + (outG - dg) * sa;
                        outB = db + (outB - db) * sa;
                    }

                    var outA = sa + da * (1f - sa);

                    dst[di]     = (byte)Math.Clamp((int)(outR * 255f + 0.5f), 0, 255);
                    dst[di + 1] = (byte)Math.Clamp((int)(outG * 255f + 0.5f), 0, 255);
                    dst[di + 2] = (byte)Math.Clamp((int)(outB * 255f + 0.5f), 0, 255);
                    dst[di + 3] = (byte)Math.Clamp((int)(outA * 255f + 0.5f), 0, 255);
                }
            });
        }

        return output;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleBilinear(byte[] src, int sw, int sh, float u, float v, out float r, out float g, out float b, out float a)
    {
        var fx = u * sw - 0.5f;
        var fy = v * sh - 0.5f;
        var x0 = Math.Clamp((int)MathF.Floor(fx), 0, sw - 1);
        var y0 = Math.Clamp((int)MathF.Floor(fy), 0, sh - 1);
        var x1 = Math.Clamp(x0 + 1, 0, sw - 1);
        var y1 = Math.Clamp(y0 + 1, 0, sh - 1);
        var tx = Math.Clamp(fx - x0, 0f, 1f);
        var ty = Math.Clamp(fy - y0, 0f, 1f);
        var itx = 1f - tx;
        var ity = 1f - ty;

        var i00 = (y0 * sw + x0) * 4;
        var i10 = (y0 * sw + x1) * 4;
        var i01 = (y1 * sw + x0) * 4;
        var i11 = (y1 * sw + x1) * 4;

        var w00 = itx * ity * (1f / 255f);
        var w10 = tx * ity * (1f / 255f);
        var w01 = itx * ty * (1f / 255f);
        var w11 = tx * ty * (1f / 255f);

        r = src[i00] * w00 + src[i10] * w10 + src[i01] * w01 + src[i11] * w11;
        g = src[i00 + 1] * w00 + src[i10 + 1] * w10 + src[i01 + 1] * w01 + src[i11 + 1] * w11;
        b = src[i00 + 2] * w00 + src[i10 + 2] * w10 + src[i01 + 2] * w01 + src[i11 + 2] * w11;
        a = src[i00 + 3] * w00 + src[i10 + 3] * w10 + src[i01 + 3] * w01 + src[i11 + 3] * w11;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BlendRgb(BlendMode mode, float dr, float dg, float db, float sr, float sg, float sb, out float or, out float og, out float ob)
    {
        switch (mode)
        {
            case BlendMode.Multiply:
                or = dr * sr; og = dg * sg; ob = db * sb;
                break;
            case BlendMode.Darken:
                or = MathF.Min(dr, sr); og = MathF.Min(dg, sg); ob = MathF.Min(db, sb);
                break;
            case BlendMode.Screen:
                or = 1f - (1f - dr) * (1f - sr);
                og = 1f - (1f - dg) * (1f - sg);
                ob = 1f - (1f - db) * (1f - sb);
                break;
            case BlendMode.Overlay:
                or = dr < 0.5f ? 2f * dr * sr : 1f - 2f * (1f - dr) * (1f - sr);
                og = dg < 0.5f ? 2f * dg * sg : 1f - 2f * (1f - dg) * (1f - sg);
                ob = db < 0.5f ? 2f * db * sb : 1f - 2f * (1f - db) * (1f - sb);
                break;
            case BlendMode.SoftLight:
                or = (1f - 2f * sr) * dr * dr + 2f * sr * dr;
                og = (1f - 2f * sg) * dg * dg + 2f * sg * dg;
                ob = (1f - 2f * sb) * db * db + 2f * sb * db;
                break;
            case BlendMode.Add:
                or = MathF.Min(1f, dr + sr);
                og = MathF.Min(1f, dg + sg);
                ob = MathF.Min(1f, db + sb);
                break;
            case BlendMode.NormalMapRnm:
            {
                // Reoriented Normal Mapping (preserves scale/skin bump detail cleanly!)
                var tx = dr * 2f - 1f;
                var ty = dg * 2f - 1f;
                var tz = db * 2f;
                var ux = -(sr * 2f - 1f);
                var uy = -(sg * 2f - 1f);
                var uz = sb * 2f - 1f;
                var dot = tx * ux + ty * uy + tz * uz;
                var rx = tx * dot - ux * tz;
                var ry = ty * dot - uy * tz;
                var rz = tz * dot - uz * tz;
                var len = MathF.Sqrt(rx * rx + ry * ry + rz * rz);
                if (len > 0.0001f) { rx /= len; ry /= len; rz /= len; }
                or = Math.Clamp(rx * 0.5f + 0.5f, 0f, 1f);
                og = Math.Clamp(ry * 0.5f + 0.5f, 0f, 1f);
                ob = Math.Clamp(rz * 0.5f + 0.5f, 0f, 1f);
                break;
            }
            default:
                or = sr; og = sg; ob = sb;
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyColorAdjust(
        ref float r, ref float g, ref float b,
        float hueShiftDeg, float satDelta, float brightDelta, float contrastDelta,
        float tintR, float tintG, float tintB, float tintStrength)
    {
        if (MathF.Abs(hueShiftDeg) > 0.5f || MathF.Abs(satDelta) > 0.005f)
        {
            RgbToHsv(r, g, b, out var h, out var s, out var v);
            h = (h + hueShiftDeg / 360f) % 1f;
            if (h < 0f) h += 1f;
            s = Math.Clamp(s * (1f + satDelta), 0f, 1f);
            HsvToRgb(h, s, v, out r, out g, out b);
        }

        if (MathF.Abs(contrastDelta) > 0.005f)
        {
            var c = 1f + contrastDelta;
            r = (r - 0.5f) * c + 0.5f;
            g = (g - 0.5f) * c + 0.5f;
            b = (b - 0.5f) * c + 0.5f;
        }

        if (MathF.Abs(brightDelta) > 0.005f)
        {
            r += brightDelta;
            g += brightDelta;
            b += brightDelta;
        }

        if (tintStrength > 0.005f)
        {
            var tr = r * tintR;
            var tg = g * tintG;
            var tb = b * tintB;
            r = r + (tr - r) * tintStrength;
            g = g + (tg - g) * tintStrength;
            b = b + (tb - b) * tintStrength;
        }

        r = Math.Clamp(r, 0f, 1f);
        g = Math.Clamp(g, 0f, 1f);
        b = Math.Clamp(b, 0f, 1f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetChroma(float r, float g, float b) =>
        MathF.Max(r, MathF.Max(g, b)) - MathF.Min(r, MathF.Min(g, b));

    private static void RgbToHsv(float r, float g, float b, out float h, out float s, out float v)
    {
        var max = MathF.Max(r, MathF.Max(g, b));
        var min = MathF.Min(r, MathF.Min(g, b));
        var d = max - min;
        v = max;
        s = max > 0.0001f ? d / max : 0f;
        if (d < 0.0001f)
        {
            h = 0f;
            return;
        }
        if (max == r) h = ((g - b) / d + (g < b ? 6f : 0f)) / 6f;
        else if (max == g) h = ((b - r) / d + 2f) / 6f;
        else h = ((r - g) / d + 4f) / 6f;
    }

    private static void HsvToRgb(float h, float s, float v, out float r, out float g, out float b)
    {
        var i = (int)MathF.Floor(h * 6f);
        var f = h * 6f - i;
        var p = v * (1f - s);
        var q = v * (1f - f * s);
        var t = v * (1f - (1f - f) * s);
        switch (i % 6)
        {
            case 0: r = v; g = t; b = p; break;
            case 1: r = q; g = v; b = p; break;
            case 2: r = p; g = v; b = t; break;
            case 3: r = p; g = q; b = v; break;
            case 4: r = t; g = p; b = v; break;
            default: r = v; g = p; b = q; break;
        }
    }
}
