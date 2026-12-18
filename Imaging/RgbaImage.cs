using System;

namespace TexFrenzy.Imaging;

/// <summary>
/// Fast, self-contained 32-bit RGBA pixel buffer (4 bytes per pixel: R, G, B, A).
/// </summary>
public sealed class RgbaImage
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public RgbaImage(int width, int height, byte[]? pixels = null)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        Width = width;
        Height = height;
        Pixels = pixels ?? new byte[width * height * 4];
        if (Pixels.Length != width * height * 4)
            throw new ArgumentException($"Expected {width * height * 4} bytes, got {Pixels.Length}.");
    }

    public RgbaImage Clone()
    {
        var copy = new byte[Pixels.Length];
        Buffer.BlockCopy(Pixels, 0, copy, 0, Pixels.Length);
        return new RgbaImage(Width, Height, copy);
    }

    public void Clear(byte r = 0, byte g = 0, byte b = 0, byte a = 0)
    {
        if (r == 0 && g == 0 && b == 0 && a == 0)
        {
            Array.Clear(Pixels, 0, Pixels.Length);
            return;
        }
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            Pixels[i] = r;
            Pixels[i + 1] = g;
            Pixels[i + 2] = b;
            Pixels[i + 3] = a;
        }
    }

    /// <summary>High-quality bilinear resize to target dimensions.</summary>
    public RgbaImage Resize(int targetW, int targetH)
    {
        if (targetW == Width && targetH == Height)
            return Clone();

        var dst = new byte[targetW * targetH * 4];
        var src = Pixels;
        var sw = Width;
        var sh = Height;

        var scaleX = (float)sw / targetW;
        var scaleY = (float)sh / targetH;

        for (var y = 0; y < targetH; y++)
        {
            var sy = (y + 0.5f) * scaleY - 0.5f;
            var y0 = Math.Clamp((int)MathF.Floor(sy), 0, sh - 1);
            var y1 = Math.Clamp(y0 + 1, 0, sh - 1);
            var fy = Math.Clamp(sy - y0, 0f, 1f);
            var iy = 1f - fy;

            var row0 = y0 * sw * 4;
            var row1 = y1 * sw * 4;
            var dstRow = y * targetW * 4;

            for (var x = 0; x < targetW; x++)
            {
                var sx = (x + 0.5f) * scaleX - 0.5f;
                var x0 = Math.Clamp((int)MathF.Floor(sx), 0, sw - 1);
                var x1 = Math.Clamp(x0 + 1, 0, sw - 1);
                var fx = Math.Clamp(sx - x0, 0f, 1f);
                var ix = 1f - fx;

                var i00 = row0 + x0 * 4;
                var i10 = row0 + x1 * 4;
                var i01 = row1 + x0 * 4;
                var i11 = row1 + x1 * 4;

                var w00 = ix * iy;
                var w10 = fx * iy;
                var w01 = ix * fy;
                var w11 = fx * fy;

                var di = dstRow + x * 4;
                dst[di]     = (byte)Math.Clamp((int)(src[i00]     * w00 + src[i10]     * w10 + src[i01]     * w01 + src[i11]     * w11 + 0.5f), 0, 255);
                dst[di + 1] = (byte)Math.Clamp((int)(src[i00 + 1] * w00 + src[i10 + 1] * w10 + src[i01 + 1] * w01 + src[i11 + 1] * w11 + 0.5f), 0, 255);
                dst[di + 2] = (byte)Math.Clamp((int)(src[i00 + 2] * w00 + src[i10 + 2] * w10 + src[i01 + 2] * w01 + src[i11 + 2] * w11 + 0.5f), 0, 255);
                dst[di + 3] = (byte)Math.Clamp((int)(src[i00 + 3] * w00 + src[i10 + 3] * w10 + src[i01 + 3] * w01 + src[i11 + 3] * w11 + 0.5f), 0, 255);
            }
        }

        return new RgbaImage(targetW, targetH, dst);
    }

    /// <summary>Box-filter 2x downscale for clean mipmap chains.</summary>
    public RgbaImage HalfDownscale()
    {
        var nw = Math.Max(1, Width / 2);
        var nh = Math.Max(1, Height / 2);
        var dst = new byte[nw * nh * 4];
        var src = Pixels;
        var sw = Width;
        var sh = Height;

        for (var y = 0; y < nh; y++)
        {
            var sy0 = Math.Min(y * 2, sh - 1);
            var sy1 = Math.Min(sy0 + 1, sh - 1);
            for (var x = 0; x < nw; x++)
            {
                var sx0 = Math.Min(x * 2, sw - 1);
                var sx1 = Math.Min(sx0 + 1, sw - 1);

                var i00 = (sy0 * sw + sx0) * 4;
                var i10 = (sy0 * sw + sx1) * 4;
                var i01 = (sy1 * sw + sx0) * 4;
                var i11 = (sy1 * sw + sx1) * 4;

                var di = (y * nw + x) * 4;
                dst[di]     = (byte)((src[i00]     + src[i10]     + src[i01]     + src[i11]     + 2) >> 2);
                dst[di + 1] = (byte)((src[i00 + 1] + src[i10 + 1] + src[i01 + 1] + src[i11 + 1] + 2) >> 2);
                dst[di + 2] = (byte)((src[i00 + 2] + src[i10 + 2] + src[i01 + 2] + src[i11 + 2] + 2) >> 2);
                dst[di + 3] = (byte)((src[i00 + 3] + src[i10 + 3] + src[i01 + 3] + src[i11 + 3] + 2) >> 2);
            }
        }

        return new RgbaImage(nw, nh, dst);
    }

    /// <summary>Convert RGBA to BGRA byte array (for FFXIV .tex / DDS B8G8R8A8).</summary>
    public byte[] ToBgraBytes()
    {
        var bgra = new byte[Pixels.Length];
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            bgra[i]     = Pixels[i + 2];
            bgra[i + 1] = Pixels[i + 1];
            bgra[i + 2] = Pixels[i];
            bgra[i + 3] = Pixels[i + 3];
        }
        return bgra;
    }

    public static RgbaImage FromBgraBytes(int width, int height, byte[] bgra)
    {
        var rgba = new byte[width * height * 4];
        var len = Math.Min(bgra.Length, rgba.Length);
        for (var i = 0; i < len; i += 4)
        {
            rgba[i]     = bgra[i + 2];
            rgba[i + 1] = bgra[i + 1];
            rgba[i + 2] = bgra[i];
            rgba[i + 3] = bgra[i + 3];
        }
        return new RgbaImage(width, height, rgba);
    }
}
