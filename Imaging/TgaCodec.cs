using System;
using System.IO;

namespace TexFrenzy.Imaging;

/// <summary>
/// Pure C# TGA decoder (24-bit and 32-bit, uncompressed & RLE).
/// </summary>
public static class TgaCodec
{
    public static RgbaImage Decode(byte[] data)
    {
        if (data.Length < 18)
            throw new InvalidDataException("Invalid TGA file.");

        var idLen = data[0];
        var imageType = data[2];
        var width = data[12] | (data[13] << 8);
        var height = data[14] | (data[15] << 8);
        var bpp = data[16];
        var descriptor = data[17];
        var topOrigin = (descriptor & 0x20) != 0;

        if (width <= 0 || height <= 0 || (bpp != 24 && bpp != 32))
            throw new NotSupportedException($"Unsupported TGA format (type={imageType}, bpp={bpp}).");

        var bytesPerPx = bpp / 8;
        var pos = 18 + idLen;
        var totalPx = width * height;
        var rgba = new byte[totalPx * 4];

        void WritePx(int pxIdx, byte b, byte g, byte r, byte a)
        {
            var x = pxIdx % width;
            var y = pxIdx / width;
            var dstY = topOrigin ? y : (height - 1 - y);
            var di = (dstY * width + x) * 4;
            rgba[di] = r;
            rgba[di + 1] = g;
            rgba[di + 2] = b;
            rgba[di + 3] = a;
        }

        if (imageType == 2) // Uncompressed True-Color
        {
            for (var i = 0; i < totalPx && pos + bytesPerPx <= data.Length; i++)
            {
                var b = data[pos++];
                var g = data[pos++];
                var r = data[pos++];
                var a = bytesPerPx == 4 ? data[pos++] : (byte)255;
                WritePx(i, b, g, r, a);
            }
        }
        else if (imageType == 10) // RLE True-Color
        {
            var i = 0;
            while (i < totalPx && pos < data.Length)
            {
                var hdr = data[pos++];
                var count = (hdr & 0x7F) + 1;
                if ((hdr & 0x80) != 0)
                {
                    var b = data[pos++];
                    var g = data[pos++];
                    var r = data[pos++];
                    var a = bytesPerPx == 4 ? data[pos++] : (byte)255;
                    for (var k = 0; k < count && i < totalPx; k++, i++)
                        WritePx(i, b, g, r, a);
                }
                else
                {
                    for (var k = 0; k < count && i < totalPx && pos + bytesPerPx <= data.Length; k++, i++)
                    {
                        var b = data[pos++];
                        var g = data[pos++];
                        var r = data[pos++];
                        var a = bytesPerPx == 4 ? data[pos++] : (byte)255;
                        WritePx(i, b, g, r, a);
                    }
                }
            }
        }
        else
        {
            throw new NotSupportedException($"Unsupported TGA image type: {imageType}.");
        }

        return new RgbaImage(width, height, rgba);
    }
}
