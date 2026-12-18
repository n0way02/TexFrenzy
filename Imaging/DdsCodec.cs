using System;
using System.Buffers.Binary;
using System.IO;

namespace TexFrenzy.Imaging;

/// <summary>
/// Pure C# DDS decoder (uncompressed BGRA/RGBA, DXT1/BC1, DXT3/BC2, DXT5/BC3, ATI2/BC5) and BGRA encoder.
/// </summary>
public static class DdsCodec
{
    private const uint MagicDds = 0x20534444; // "DDS "
    private const uint FourCcDxt1 = 0x31545844;
    private const uint FourCcDxt3 = 0x33545844;
    private const uint FourCcDxt5 = 0x35545844;
    private const uint FourCcAti2 = 0x32495441;
    private const uint FourCcBc5u = 0x55354342;
    private const uint FourCcDx10 = 0x30315844;

    public static bool IsDds(ReadOnlySpan<byte> data) =>
        data.Length >= 128 && BinaryPrimitives.ReadUInt32LittleEndian(data[..4]) == MagicDds;

    public static RgbaImage Decode(byte[] data)
    {
        if (!IsDds(data))
            throw new InvalidDataException("Not a valid DDS file.");

        var height = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12, 4));
        var width = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16, 4));
        var pfFlags = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(80, 4));
        var fourCc = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(84, 4));
        var rgbBitCount = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(88, 4));
        var rMask = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(92, 4));

        var dataOffset = 128;
        uint dxgiFormat = 0;

        if ((pfFlags & 0x4) != 0 && fourCc == FourCcDx10)
        {
            dxgiFormat = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(128, 4));
            dataOffset = 148;
        }

        if ((pfFlags & 0x4) != 0)
        {
            if (fourCc == FourCcDxt1 || dxgiFormat is 70 or 71 or 72)
                return DecodeBc1(data, dataOffset, width, height);
            if (fourCc == FourCcDxt3 || dxgiFormat is 73 or 74 or 75)
                return DecodeBc2(data, dataOffset, width, height);
            if (fourCc == FourCcDxt5 || dxgiFormat is 76 or 77 or 78)
                return DecodeBc3(data, dataOffset, width, height);
            if (fourCc == FourCcAti2 || fourCc == FourCcBc5u || dxgiFormat is 82 or 83 or 84)
                return DecodeBc5(data, dataOffset, width, height);
            if (dxgiFormat is 87 or 91) // B8G8R8A8
                return DecodeUncompressed(data, dataOffset, width, height, isBgra: true, bpp: 4);
            if (dxgiFormat is 28 or 29) // R8G8B8A8
                return DecodeUncompressed(data, dataOffset, width, height, isBgra: false, bpp: 4);

            throw new NotSupportedException($"Unsupported DDS FourCC=0x{fourCc:X8} DXGI={dxgiFormat}. Tip: load the .tex directly or export as PNG/DXT5/BGRA DDS.");
        }

        if (rgbBitCount == 32)
            return DecodeUncompressed(data, dataOffset, width, height, isBgra: rMask == 0x00FF0000, bpp: 4);
        if (rgbBitCount == 24)
            return DecodeUncompressed(data, dataOffset, width, height, isBgra: rMask == 0x00FF0000, bpp: 3);

        throw new NotSupportedException($"Unsupported uncompressed DDS bit depth: {rgbBitCount}.");
    }

    public static byte[] EncodeBgra(RgbaImage img)
    {
        var bgra = img.ToBgraBytes();
        var header = new byte[128];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0, 4), MagicDds);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4, 4), 124); // header size
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8, 4), 0x1 | 0x2 | 0x4 | 0x1000 | 0x8); // CAPS|HEIGHT|WIDTH|PIXELFORMAT|PITCH
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12, 4), (uint)img.Height);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16, 4), (uint)img.Width);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20, 4), (uint)(img.Width * 4));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28, 4), 1); // mipmap count
        // PixelFormat
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(76, 4), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(80, 4), 0x41); // RGB + ALPHAPIXELS
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(88, 4), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(92, 4), 0x00FF0000); // R
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(96, 4), 0x0000FF00); // G
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(100, 4), 0x000000FF); // B
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(104, 4), 0xFF000000); // A
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(108, 4), 0x1000); // TEXTURE

        var result = new byte[128 + bgra.Length];
        Buffer.BlockCopy(header, 0, result, 0, 128);
        Buffer.BlockCopy(bgra, 0, result, 128, bgra.Length);
        return result;
    }

    private static RgbaImage DecodeUncompressed(byte[] data, int offset, int w, int h, bool isBgra, int bpp)
    {
        var rgba = new byte[w * h * 4];
        var src = offset;
        for (var i = 0; i < rgba.Length && src + bpp <= data.Length; i += 4, src += bpp)
        {
            if (isBgra)
            {
                rgba[i]     = data[src + 2];
                rgba[i + 1] = data[src + 1];
                rgba[i + 2] = data[src];
                rgba[i + 3] = bpp == 4 ? data[src + 3] : (byte)255;
            }
            else
            {
                rgba[i]     = data[src];
                rgba[i + 1] = data[src + 1];
                rgba[i + 2] = data[src + 2];
                rgba[i + 3] = bpp == 4 ? data[src + 3] : (byte)255;
            }
        }
        return new RgbaImage(w, h, rgba);
    }

    private static RgbaImage DecodeBc1(byte[] data, int offset, int w, int h)
    {
        var rgba = new byte[w * h * 4];
        var bxCount = Math.Max(1, (w + 3) / 4);
        var byCount = Math.Max(1, (h + 3) / 4);
        var pos = offset;
        Span<byte> c = stackalloc byte[16];

        for (var by = 0; by < byCount; by++)
        for (var bx = 0; bx < bxCount; bx++)
        {
            if (pos + 8 > data.Length) break;
            var c0 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos, 2));
            var c1 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 2, 2));
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos + 4, 4));
            pos += 8;

            UnpackRgb565(c0, out c[0], out c[1], out c[2]); c[3] = 255;
            UnpackRgb565(c1, out c[4], out c[5], out c[6]); c[7] = 255;

            if (c0 > c1)
            {
                c[8]  = (byte)((2 * c[0] + c[4]) / 3); c[9]  = (byte)((2 * c[1] + c[5]) / 3); c[10] = (byte)((2 * c[2] + c[6]) / 3); c[11] = 255;
                c[12] = (byte)((c[0] + 2 * c[4]) / 3); c[13] = (byte)((c[1] + 2 * c[5]) / 3); c[14] = (byte)((c[2] + 2 * c[6]) / 3); c[15] = 255;
            }
            else
            {
                c[8]  = (byte)((c[0] + c[4]) >> 1); c[9]  = (byte)((c[1] + c[5]) >> 1); c[10] = (byte)((c[2] + c[6]) >> 1); c[11] = 255;
                c[12] = 0; c[13] = 0; c[14] = 0; c[15] = 0;
            }

            for (var py = 0; py < 4; py++)
            for (var px = 0; px < 4; px++)
            {
                var x = bx * 4 + px;
                var y = by * 4 + py;
                var idx = (int)((bits >> ((py * 4 + px) * 2)) & 3) * 4;
                if (x < w && y < h)
                {
                    var di = (y * w + x) * 4;
                    rgba[di] = c[idx]; rgba[di + 1] = c[idx + 1]; rgba[di + 2] = c[idx + 2]; rgba[di + 3] = c[idx + 3];
                }
            }
        }
        return new RgbaImage(w, h, rgba);
    }

    private static RgbaImage DecodeBc2(byte[] data, int offset, int w, int h)
    {
        var rgba = new byte[w * h * 4];
        var bxCount = Math.Max(1, (w + 3) / 4);
        var byCount = Math.Max(1, (h + 3) / 4);
        var pos = offset;
        Span<byte> c = stackalloc byte[12];

        for (var by = 0; by < byCount; by++)
        for (var bx = 0; bx < bxCount; bx++)
        {
            if (pos + 16 > data.Length) break;
            var alphaBits = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(pos, 8));
            var c0 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 8, 2));
            var c1 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 10, 2));
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos + 12, 4));
            pos += 16;

            UnpackRgb565(c0, out c[0], out c[1], out c[2]);
            UnpackRgb565(c1, out c[3], out c[4], out c[5]);
            c[6] = (byte)((2 * c[0] + c[3]) / 3); c[7]  = (byte)((2 * c[1] + c[4]) / 3); c[8]  = (byte)((2 * c[2] + c[5]) / 3);
            c[9] = (byte)((c[0] + 2 * c[3]) / 3); c[10] = (byte)((c[1] + 2 * c[4]) / 3); c[11] = (byte)((c[2] + 2 * c[5]) / 3);

            for (var py = 0; py < 4; py++)
            for (var px = 0; px < 4; px++)
            {
                var x = bx * 4 + px;
                var y = by * 4 + py;
                var pIdx = py * 4 + px;
                var idx = (int)((bits >> (pIdx * 2)) & 3) * 3;
                var a4 = (int)((alphaBits >> (pIdx * 4)) & 0xF);
                if (x < w && y < h)
                {
                    var di = (y * w + x) * 4;
                    rgba[di] = c[idx]; rgba[di + 1] = c[idx + 1]; rgba[di + 2] = c[idx + 2]; rgba[di + 3] = (byte)(a4 * 17);
                }
            }
        }
        return new RgbaImage(w, h, rgba);
    }

    private static RgbaImage DecodeBc3(byte[] data, int offset, int w, int h)
    {
        var rgba = new byte[w * h * 4];
        var bxCount = Math.Max(1, (w + 3) / 4);
        var byCount = Math.Max(1, (h + 3) / 4);
        var pos = offset;
        Span<byte> c = stackalloc byte[12];
        Span<byte> a = stackalloc byte[8];

        for (var by = 0; by < byCount; by++)
        for (var bx = 0; bx < bxCount; bx++)
        {
            if (pos + 16 > data.Length) break;
            DecodeBc4Palette(data[pos], data[pos + 1], a);
            var aBits = Read48BitLE(data, pos + 2);
            var c0 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 8, 2));
            var c1 = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 10, 2));
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos + 12, 4));
            pos += 16;

            UnpackRgb565(c0, out c[0], out c[1], out c[2]);
            UnpackRgb565(c1, out c[3], out c[4], out c[5]);
            c[6] = (byte)((2 * c[0] + c[3]) / 3); c[7]  = (byte)((2 * c[1] + c[4]) / 3); c[8]  = (byte)((2 * c[2] + c[5]) / 3);
            c[9] = (byte)((c[0] + 2 * c[3]) / 3); c[10] = (byte)((c[1] + 2 * c[4]) / 3); c[11] = (byte)((c[2] + 2 * c[5]) / 3);

            for (var py = 0; py < 4; py++)
            for (var px = 0; px < 4; px++)
            {
                var x = bx * 4 + px;
                var y = by * 4 + py;
                var pIdx = py * 4 + px;
                var idx = (int)((bits >> (pIdx * 2)) & 3) * 3;
                var aIdx = (int)((aBits >> (pIdx * 3)) & 7);
                if (x < w && y < h)
                {
                    var di = (y * w + x) * 4;
                    rgba[di] = c[idx]; rgba[di + 1] = c[idx + 1]; rgba[di + 2] = c[idx + 2]; rgba[di + 3] = a[aIdx];
                }
            }
        }
        return new RgbaImage(w, h, rgba);
    }

    private static RgbaImage DecodeBc5(byte[] data, int offset, int w, int h)
    {
        var rgba = new byte[w * h * 4];
        var bxCount = Math.Max(1, (w + 3) / 4);
        var byCount = Math.Max(1, (h + 3) / 4);
        var pos = offset;
        Span<byte> rPal = stackalloc byte[8];
        Span<byte> gPal = stackalloc byte[8];

        for (var by = 0; by < byCount; by++)
        for (var bx = 0; bx < bxCount; bx++)
        {
            if (pos + 16 > data.Length) break;
            DecodeBc4Palette(data[pos], data[pos + 1], rPal);
            var rBits = Read48BitLE(data, pos + 2);
            DecodeBc4Palette(data[pos + 8], data[pos + 9], gPal);
            var gBits = Read48BitLE(data, pos + 10);
            pos += 16;

            for (var py = 0; py < 4; py++)
            for (var px = 0; px < 4; px++)
            {
                var x = bx * 4 + px;
                var y = by * 4 + py;
                var pIdx = py * 4 + px;
                var rv = rPal[(int)((rBits >> (pIdx * 3)) & 7)];
                var gv = gPal[(int)((gBits >> (pIdx * 3)) & 7)];
                var nx = rv / 127.5f - 1f;
                var ny = gv / 127.5f - 1f;
                var nz = MathF.Sqrt(MathF.Max(0f, 1f - nx * nx - ny * ny));
                var bv = (byte)Math.Clamp((int)((nz * 0.5f + 0.5f) * 255f), 0, 255);
                if (x < w && y < h)
                {
                    var di = (y * w + x) * 4;
                    rgba[di] = rv; rgba[di + 1] = gv; rgba[di + 2] = bv; rgba[di + 3] = 255;
                }
            }
        }
        return new RgbaImage(w, h, rgba);
    }

    private static void DecodeBc4Palette(byte a0, byte a1, Span<byte> a)
    {
        a[0] = a0;
        a[1] = a1;
        if (a0 > a1)
        {
            a[2] = (byte)((6 * a0 + 1 * a1) / 7);
            a[3] = (byte)((5 * a0 + 2 * a1) / 7);
            a[4] = (byte)((4 * a0 + 3 * a1) / 7);
            a[5] = (byte)((3 * a0 + 4 * a1) / 7);
            a[6] = (byte)((2 * a0 + 5 * a1) / 7);
            a[7] = (byte)((1 * a0 + 6 * a1) / 7);
        }
        else
        {
            a[2] = (byte)((4 * a0 + 1 * a1) / 5);
            a[3] = (byte)((3 * a0 + 2 * a1) / 5);
            a[4] = (byte)((2 * a0 + 3 * a1) / 5);
            a[5] = (byte)((1 * a0 + 4 * a1) / 5);
            a[6] = 0;
            a[7] = 255;
        }
    }

    private static ulong Read48BitLE(byte[] data, int off) =>
        (ulong)data[off]
        | ((ulong)data[off + 1] << 8)
        | ((ulong)data[off + 2] << 16)
        | ((ulong)data[off + 3] << 24)
        | ((ulong)data[off + 4] << 32)
        | ((ulong)data[off + 5] << 40);

    private static void UnpackRgb565(ushort v, out byte r, out byte g, out byte b)
    {
        r = (byte)((((v >> 11) & 31) * 527 + 23) >> 6);
        g = (byte)((((v >> 5) & 63) * 259 + 33) >> 6);
        b = (byte)(((v & 31) * 527 + 23) >> 6);
    }
}
