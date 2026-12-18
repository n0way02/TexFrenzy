using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Lumina.Data;
using Lumina.Data.Files;

namespace TexFrenzy.Imaging;

/// <summary>
/// FFXIV native .tex decoder (via Lumina TexFile — supports BC1/BC3/BC5/BC7/B8G8R8A8)
/// and pure C# native .tex encoder (B8G8R8A8 with full mipmap chain for 100% lossless Penumbra/FFXIV compatibility).
/// </summary>
public static class TexCodec
{
    public static RgbaImage Decode(byte[] data)
    {
        if (data.Length < 80)
            throw new InvalidDataException("Invalid FFXIV .tex file (too short).");

        var tex = new TexFile();
        var reader = new LuminaBinaryReader(data);
        // Use Lumina's public LoadFile via FileResource base or direct reflection-free Stream load
        // Actually Lumina FileResource.Reader is protected; easiest & cleanest is DataManager or TexFile.LoadFile:
        var texType = typeof(TexFile);
        var readerProp = texType.GetProperty("Reader", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        readerProp?.SetValue(tex, reader);
        tex.LoadFile();

        var w = tex.Header.Width;
        var h = tex.Header.Height;
        if (w <= 0 || h <= 0)
            throw new InvalidDataException("Decoded .tex has invalid dimensions.");

        var bgra = tex.ImageData;
        return RgbaImage.FromBgraBytes(w, h, bgra);
    }

    public static RgbaImage DecodeFromLumina(TexFile tex)
    {
        return RgbaImage.FromBgraBytes(tex.Header.Width, tex.Header.Height, tex.ImageData);
    }

    /// <summary>
    /// Writes a compact, 100% FFXIV-native BC3 (DXT5) .tex file with mipmaps down to 4x4 (~5.5 MB for 2048x2048).
    /// Prevents FFXIV synchronous loader FailedSubResource errors on large uncompressed textures!
    /// </summary>
    public static byte[] EncodeBc3(RgbaImage img)
    {
        // Build mipmap chain down to 4x4 (standard for BC3/DXT5 block compression in FFXIV)
        var mips = new List<RgbaImage> { img };
        var cur = img;
        while (mips.Count < 13 && cur.Width >= 8 && cur.Height >= 8)
        {
            cur = cur.HalfDownscale();
            mips.Add(cur);
        }

        const int headerSize = 80;
        var mipBytes = new List<byte[]>(mips.Count);
        var mipOffsets = new uint[13];
        var offset = (uint)headerSize;

        for (var i = 0; i < mips.Count; i++)
        {
            var bc3 = CompressImageBc3(mips[i]);
            mipBytes.Add(bc3);
            mipOffsets[i] = offset;
            offset += (uint)bc3.Length;
        }

        var result = new byte[offset];
        var span = result.AsSpan();

        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(0, 4), (uint)TexFile.Attribute.TextureType2D);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(4, 4), (uint)TexFile.TextureFormat.BC3);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(8, 2), (ushort)img.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(10, 2), (ushort)img.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(12, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(14, 2), (ushort)mips.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(16, 4), 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(20, 4), mips.Count > 1 ? 1u : 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(24, 4), mips.Count > 2 ? 2u : 0u);
        for (var i = 0; i < 13; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(28 + i * 4, 4), mipOffsets[i]);

        for (var i = 0; i < mipBytes.Count; i++)
            Buffer.BlockCopy(mipBytes[i], 0, result, (int)mipOffsets[i], mipBytes[i].Length);

        return result;
    }

    private static byte[] CompressImageBc3(RgbaImage img)
    {
        var w = img.Width;
        var h = img.Height;
        var bxCount = Math.Max(1, (w + 3) / 4);
        var byCount = Math.Max(1, (h + 3) / 4);
        var dst = new byte[bxCount * byCount * 16];
        var src = img.Pixels;

        System.Threading.Tasks.Parallel.For(0, byCount, by =>
        {
            Span<byte> block = stackalloc byte[64];
            for (var bx = 0; bx < bxCount; bx++)
            {
                // Extract 4x4 RGBA block (clamp at edges)
                for (var py = 0; py < 4; py++)
                {
                    var y = Math.Min(by * 4 + py, h - 1);
                    for (var px = 0; px < 4; px++)
                    {
                        var x = Math.Min(bx * 4 + px, w - 1);
                        var si = (y * w + x) * 4;
                        var bi = (py * 4 + px) * 4;
                        block[bi]     = src[si];
                        block[bi + 1] = src[si + 1];
                        block[bi + 2] = src[si + 2];
                        block[bi + 3] = src[si + 3];
                    }
                }

                var outOff = (by * bxCount + bx) * 16;
                CompressBc3Block(block, dst.AsSpan(outOff, 16));
            }
        });

        return dst;
    }

    private static void CompressBc3Block(ReadOnlySpan<byte> rgba, Span<byte> outBlock)
    {
        // ── 1. Alpha block (8 bytes, BC4) ──
        byte minA = 255, maxA = 0;
        for (var i = 3; i < 64; i += 4)
        {
            var a = rgba[i];
            if (a < minA) minA = a;
            if (a > maxA) maxA = a;
        }
        outBlock[0] = maxA;
        outBlock[1] = minA;

        ulong aBits = 0;
        if (maxA > minA)
        {
            var range = maxA - minA;
            for (var p = 0; p < 16; p++)
            {
                var a = rgba[p * 4 + 3];
                // Map linearly to 0..7 where 0=maxA, 1=minA, 2..7=interpolated
                var q = (int)((maxA - a) * 7f / range + 0.5f);
                q = Math.Clamp(q, 0, 7);
                ulong idx = q switch
                {
                    0 => 0UL,
                    7 => 1UL,
                    _ => (ulong)(q + 1)
                };
                aBits |= idx << (p * 3);
            }
        }
        for (var k = 0; k < 6; k++)
            outBlock[2 + k] = (byte)((aBits >> (k * 8)) & 0xFF);

        // ── 2. Color block (8 bytes, BC1 4-color mode) ──
        byte minR = 255, minG = 255, minB = 255;
        byte maxR = 0, maxG = 0, maxB = 0;
        for (var i = 0; i < 64; i += 4)
        {
            var r = rgba[i]; var g = rgba[i + 1]; var b = rgba[i + 2];
            if (r < minR) minR = r; if (r > maxR) maxR = r;
            if (g < minG) minG = g; if (g > maxG) maxG = g;
            if (b < minB) minB = b; if (b > maxB) maxB = b;
        }

        // Inset bounding box slightly by 1/16 to reduce quantization error
        var insetR = (maxR - minR) >> 4;
        var insetG = (maxG - minG) >> 4;
        var insetB = (maxB - minB) >> 4;
        minR = (byte)Math.Min(255, minR + insetR);
        minG = (byte)Math.Min(255, minG + insetG);
        minB = (byte)Math.Min(255, minB + insetB);
        maxR = (byte)Math.Max(0, maxR - insetR);
        maxG = (byte)Math.Max(0, maxG - insetG);
        maxB = (byte)Math.Max(0, maxB - insetB);

        var c0 = PackRgb565(maxR, maxG, maxB);
        var c1 = PackRgb565(minR, minG, minB);
        if (c0 < c1) (c0, c1) = (c1, c0);
        if (c0 == c1)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(outBlock.Slice(8, 2), c0);
            BinaryPrimitives.WriteUInt16LittleEndian(outBlock.Slice(10, 2), c1);
            BinaryPrimitives.WriteUInt32LittleEndian(outBlock.Slice(12, 4), 0u);
            return;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(outBlock.Slice(8, 2), c0);
        BinaryPrimitives.WriteUInt16LittleEndian(outBlock.Slice(10, 2), c1);

        Span<int> pr = stackalloc int[4];
        Span<int> pg = stackalloc int[4];
        Span<int> pb = stackalloc int[4];
        UnpackRgb565(c0, out pr[0], out pg[0], out pb[0]);
        UnpackRgb565(c1, out pr[1], out pg[1], out pb[1]);
        pr[2] = (2 * pr[0] + pr[1]) / 3; pg[2] = (2 * pg[0] + pg[1]) / 3; pb[2] = (2 * pb[0] + pb[1]) / 3;
        pr[3] = (pr[0] + 2 * pr[1]) / 3; pg[3] = (pg[0] + 2 * pg[1]) / 3; pb[3] = (pb[0] + 2 * pb[1]) / 3;

        uint cBits = 0;
        for (var p = 0; p < 16; p++)
        {
            int r = rgba[p * 4], g = rgba[p * 4 + 1], b = rgba[p * 4 + 2];
            int bestIdx = 0, bestErr = int.MaxValue;
            for (var k = 0; k < 4; k++)
            {
                int dr = r - pr[k], dg = g - pg[k], db = b - pb[k];
                int err = dr * dr + dg * dg + db * db;
                if (err < bestErr) { bestErr = err; bestIdx = k; }
            }
            cBits |= (uint)bestIdx << (p * 2);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(outBlock.Slice(12, 4), cBits);
    }

    private static ushort PackRgb565(byte r, byte g, byte b) =>
        (ushort)(((r >> 3) << 11) | ((g >> 2) << 5) | (b >> 3));

    private static void UnpackRgb565(ushort v, out int r, out int g, out int b)
    {
        r = (((v >> 11) & 31) * 527 + 23) >> 6;
        g = (((v >> 5) & 63) * 259 + 33) >> 6;
        b = ((v & 31) * 527 + 23) >> 6;
    }

    /// <summary>
    /// Writes a valid FFXIV .tex file (Attribute=TextureType2D, Format=B8G8R8A8, full mipmap chain).
    /// Compatible with FFXIV 7.x Dawntrail & Penumbra.
    /// </summary>
    public static byte[] EncodeB8G8R8A8(RgbaImage img)
    {
        // Build mipmap chain (up to 13 levels as supported by FFXIV .tex header)
        var mips = new List<RgbaImage> { img };
        var cur = img;
        while (mips.Count < 13 && (cur.Width > 1 || cur.Height > 1))
        {
            cur = cur.HalfDownscale();
            mips.Add(cur);
        }

        const int headerSize = 80;
        var mipBytes = new List<byte[]>(mips.Count);
        var mipOffsets = new uint[13];
        var offset = (uint)headerSize;

        for (var i = 0; i < mips.Count; i++)
        {
            var bgra = mips[i].ToBgraBytes();
            mipBytes.Add(bgra);
            mipOffsets[i] = offset;
            offset += (uint)bgra.Length;
        }

        var result = new byte[offset];
        var span = result.AsSpan();

        // FFXIV TexHeader (80 bytes) using exact Lumina TexFile enums:
        // 0x00: Attribute (uint) = TexFile.Attribute.TextureType2D (0x00800000)
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(0, 4), (uint)TexFile.Attribute.TextureType2D);
        // 0x04: Format (uint) = TexFile.TextureFormat.B8G8R8A8 (0x1450)
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(4, 4), (uint)TexFile.TextureFormat.B8G8R8A8);
        // 0x08: Width (ushort)
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(8, 2), (ushort)img.Width);
        // 0x0A: Height (ushort)
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(10, 2), (ushort)img.Height);
        // 0x0C: Depth (ushort) = 1
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(12, 2), 1);
        // 0x0E: MipLevelsCount (ushort)
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(14, 2), (ushort)mips.Count);
        // 0x10..0x1B: LodOffsets[3] (uint[3]) = 0, 1, 2
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(16, 4), 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(20, 4), mips.Count > 1 ? 1u : 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(24, 4), mips.Count > 2 ? 2u : 0u);
        // 0x1C..0x4F: OffsetToSurface[13] (uint[13])
        for (var i = 0; i < 13; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(28 + i * 4, 4), mipOffsets[i]);

        // Write mip payloads
        for (var i = 0; i < mipBytes.Count; i++)
            Buffer.BlockCopy(mipBytes[i], 0, result, (int)mipOffsets[i], mipBytes[i].Length);

        return result;
    }
}
