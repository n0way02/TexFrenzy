using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace TexFrenzy.Imaging;

/// <summary>
/// Pure C# PNG decoder and encoder (zero external dependencies).
/// Supports Grayscale, RGB, Indexed (PLTE+tRNS), Grayscale+Alpha, RGBA, 8-bit & 16-bit, non-interlaced.
/// </summary>
public static class PngCodec
{
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static bool IsPng(ReadOnlySpan<byte> data) =>
        data.Length >= 8 && data[..8].SequenceEqual(PngSignature);

    public static RgbaImage Decode(byte[] data)
    {
        if (!IsPng(data))
            throw new InvalidDataException("Not a valid PNG file.");

        var pos = 8;
        int width = 0, height = 0;
        byte bitDepth = 0, colorType = 0, interlace = 0;
        byte[]? palette = null;
        byte[]? trns = null;
        using var idat = new MemoryStream();

        while (pos + 12 <= data.Length)
        {
            var chunkLen = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos, 4));
            var type = data.AsSpan(pos + 4, 4);
            pos += 8;
            if (pos + chunkLen + 4 > data.Length) break;

            var chunkData = data.AsSpan(pos, chunkLen);
            if (type.SequenceEqual("IHDR"u8))
            {
                width = (int)BinaryPrimitives.ReadUInt32BigEndian(chunkData[..4]);
                height = (int)BinaryPrimitives.ReadUInt32BigEndian(chunkData.Slice(4, 4));
                bitDepth = chunkData[8];
                colorType = chunkData[9];
                interlace = chunkData[12];
            }
            else if (type.SequenceEqual("PLTE"u8))
            {
                palette = chunkData.ToArray();
            }
            else if (type.SequenceEqual("tRNS"u8))
            {
                trns = chunkData.ToArray();
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                idat.Write(chunkData);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                break;
            }

            pos += chunkLen + 4; // skip data + CRC
        }

        if (width <= 0 || height <= 0)
            throw new InvalidDataException("Invalid PNG dimensions.");
        if (interlace != 0)
            throw new NotSupportedException("Adam7 interlaced PNGs are not supported yet; re-save as non-interlaced PNG.");

        var channels = colorType switch
        {
            0 => 1, // Grayscale
            2 => 3, // RGB
            3 => 1, // Indexed
            4 => 2, // Grayscale + Alpha
            6 => 4, // RGBA
            _ => throw new NotSupportedException($"Unsupported PNG color type: {colorType}")
        };

        if (bitDepth != 8 && bitDepth != 16)
            throw new NotSupportedException($"Unsupported PNG bit depth: {bitDepth} (8-bit and 16-bit supported).");

        var bytesPerSample = bitDepth / 8;
        var bpp = channels * bytesPerSample;
        var stride = width * bpp;

        idat.Position = 0;
        byte[] raw;
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        using (var ms = new MemoryStream(height * (stride + 1)))
        {
            zlib.CopyTo(ms);
            raw = ms.ToArray();
        }

        var unfilt = new byte[height * stride];
        var rawPos = 0;
        for (var y = 0; y < height; y++)
        {
            if (rawPos >= raw.Length) break;
            var filter = raw[rawPos++];
            var rowStart = y * stride;
            var prevStart = (y - 1) * stride;

            for (var x = 0; x < stride; x++)
            {
                var f = rawPos < raw.Length ? raw[rawPos++] : (byte)0;
                var a = x >= bpp ? unfilt[rowStart + x - bpp] : 0;
                var b = y > 0 ? unfilt[prevStart + x] : 0;
                var c = (x >= bpp && y > 0) ? unfilt[prevStart + x - bpp] : 0;

                unfilt[rowStart + x] = filter switch
                {
                    0 => f,
                    1 => (byte)(f + a),
                    2 => (byte)(f + b),
                    3 => (byte)(f + ((a + b) >> 1)),
                    4 => (byte)(f + Paeth(a, b, c)),
                    _ => f
                };
            }
        }

        var rgba = new byte[width * height * 4];
        var outPos = 0;
        for (var y = 0; y < height; y++)
        {
            var row = y * stride;
            for (var x = 0; x < width; x++)
            {
                var p = row + x * bpp;
                byte r = 0, g = 0, b = 0, a = 255;

                switch (colorType)
                {
                    case 0: // Grayscale
                        r = g = b = unfilt[p];
                        break;
                    case 2: // RGB
                        r = unfilt[p];
                        g = unfilt[p + bytesPerSample];
                        b = unfilt[p + bytesPerSample * 2];
                        break;
                    case 3: // Indexed
                        var idx = unfilt[p];
                        if (palette != null && idx * 3 + 2 < palette.Length)
                        {
                            r = palette[idx * 3];
                            g = palette[idx * 3 + 1];
                            b = palette[idx * 3 + 2];
                        }
                        if (trns != null && idx < trns.Length)
                            a = trns[idx];
                        break;
                    case 4: // Gray + Alpha
                        r = g = b = unfilt[p];
                        a = unfilt[p + bytesPerSample];
                        break;
                    case 6: // RGBA
                        r = unfilt[p];
                        g = unfilt[p + bytesPerSample];
                        b = unfilt[p + bytesPerSample * 2];
                        a = unfilt[p + bytesPerSample * 3];
                        break;
                }

                rgba[outPos++] = r;
                rgba[outPos++] = g;
                rgba[outPos++] = b;
                rgba[outPos++] = a;
            }
        }

        return new RgbaImage(width, height, rgba);
    }

    public static byte[] Encode(RgbaImage img)
    {
        using var ms = new MemoryStream();
        ms.Write(PngSignature);

        // IHDR
        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(0, 4), (uint)img.Width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4, 4), (uint)img.Height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // RGBA
        ihdr[10] = 0;
        ihdr[11] = 0;
        ihdr[12] = 0;
        WriteChunk(ms, "IHDR"u8, ihdr);

        // Compress scanlines with Sub filter (good ratio + fast)
        var stride = img.Width * 4;
        var filtered = new byte[img.Height * (stride + 1)];
        var dstPos = 0;
        for (var y = 0; y < img.Height; y++)
        {
            var row = y * stride;
            filtered[dstPos++] = 1; // Sub filter
            for (var x = 0; x < stride; x++)
            {
                var cur = img.Pixels[row + x];
                var left = x >= 4 ? img.Pixels[row + x - 4] : (byte)0;
                filtered[dstPos++] = (byte)(cur - left);
            }
        }

        byte[] compressed;
        using (var compMs = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compMs, CompressionLevel.Fastest, leaveOpen: true))
                zlib.Write(filtered, 0, filtered.Length);
            compressed = compMs.ToArray();
        }

        WriteChunk(ms, "IDAT"u8, compressed);
        WriteChunk(ms, "IEND"u8, ReadOnlySpan<byte>.Empty);
        return ms.ToArray();
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static void WriteChunk(Stream s, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> lenBuf = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(lenBuf, (uint)data.Length);
        s.Write(lenBuf);
        s.Write(type);
        if (!data.IsEmpty) s.Write(data);

        var crc = 0xFFFFFFFFu;
        crc = UpdateCrc(crc, type);
        crc = UpdateCrc(crc, data);
        crc ^= 0xFFFFFFFFu;

        Span<byte> crcBuf = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBuf, crc);
        s.Write(crcBuf);
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            table[n] = c;
        }
        return table;
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        for (var i = 0; i < data.Length; i++)
            crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
