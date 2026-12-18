using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using TexFrenzy.Imaging;

namespace TexFrenzy.Engine;

/// <summary>
/// Automatic background removal / tattoo extraction algorithms:
/// 1) BaseSkinDiff: compares pixel against base skin layer (most accurate for baked Bibo+/TBSE/Vanilla tattoo mods!)
/// 2) ChromaKey: perceptual distance from picked background color
/// 3) DarkInkLuma: extracts dark tattoos/linework from light/skin backgrounds
/// 4) LightGlowLuma: extracts glowing/light markings from dark backgrounds
/// </summary>
public static class BackgroundRemover
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAlphaMultiplier(
        BgRemovalMode mode,
        float r, float g, float b,
        float baseR, float baseG, float baseB, bool hasBase,
        float keyR, float keyG, float keyB,
        float tolerance, float feather,
        bool invert, bool preserveDarkInk)
    {
        if (mode == BgRemovalMode.None)
            return 1f;

        float metric;
        var tol = Math.Clamp(tolerance, 0.005f, 0.95f);
        var fth = Math.Max(0.002f, feather);

        switch (mode)
        {
            case BgRemovalMode.BaseSkinDiff:
            {
                // Compare against base skin pixel if available; otherwise fallback to keyColor
                var rr = hasBase ? baseR : keyR;
                var rg = hasBase ? baseG : keyG;
                var rb = hasBase ? baseB : keyB;
                var dr = r - rr;
                var dg = g - rg;
                var db = b - rb;
                // Perceptually weighted RGB distance (human eye is most sensitive to G, then R, then B)
                metric = MathF.Sqrt(dr * dr * 0.30f + dg * dg * 0.59f + db * db * 0.11f) * 1.45f;
                break;
            }
            case BgRemovalMode.ChromaKey:
            {
                var dr = r - keyR;
                var dg = g - keyG;
                var db = b - keyB;
                metric = MathF.Sqrt(dr * dr * 0.30f + dg * dg * 0.59f + db * db * 0.11f) * 1.45f;
                break;
            }
            case BgRemovalMode.DarkInkLuma:
            {
                // Darker pixels have higher ink density (1 - luma)
                var luma = r * 0.299f + g * 0.587f + b * 0.114f;
                metric = 1f - luma;
                break;
            }
            case BgRemovalMode.LightGlowLuma:
            {
                var luma = r * 0.299f + g * 0.587f + b * 0.114f;
                metric = luma;
                break;
            }
            default:
                return 1f;
        }

        // Smoothstep between tol and tol + fth
        var t = Math.Clamp((metric - tol) / fth, 0f, 1f);
        var alpha = t * t * (3f - 2f * t);

        if (preserveDarkInk && (mode == BgRemovalMode.BaseSkinDiff || mode == BgRemovalMode.ChromaKey))
        {
            var luma = r * 0.299f + g * 0.587f + b * 0.114f;
            if (luma < 0.22f)
                alpha = MathF.Max(alpha, 1f - luma / 0.22f);
        }

        return invert ? (1f - alpha) : alpha;
    }

    /// <summary>
    /// Estimates the dominant background skin color of a baked body/tattoo texture
    /// using a fast quantized histogram of opaque mid-to-bright pixels.
    /// </summary>
    public static Vector3 EstimateDominantSkinColor(RgbaImage img)
    {
        var px = img.Pixels;
        var step = Math.Max(4, (px.Length / 4 / 8000) * 4);
        var buckets = new Dictionary<int, (int Count, long SumR, long SumG, long SumB)>();

        for (var i = 0; i + 3 < px.Length; i += step)
        {
            if (px[i + 3] < 220) continue;
            var r = px[i];
            var g = px[i + 1];
            var b = px[i + 2];
            // Ignore very dark pixels (black tattoos / Xaela scales / UV black border)
            if (r + g + b < 180) continue;

            var key = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4);
            if (buckets.TryGetValue(key, out var cur))
                buckets[key] = (cur.Count + 1, cur.SumR + r, cur.SumG + g, cur.SumB + b);
            else
                buckets[key] = (1, r, g, b);
        }

        int bestCount = 0;
        Vector3 best = new(0.84f, 0.72f, 0.65f);
        foreach (var kv in buckets.Values)
        {
            if (kv.Count > bestCount)
            {
                bestCount = kv.Count;
                best = new Vector3(
                    kv.SumR / (float)kv.Count / 255f,
                    kv.SumG / (float)kv.Count / 255f,
                    kv.SumB / (float)kv.Count / 255f);
            }
        }
        return best;
    }
}
