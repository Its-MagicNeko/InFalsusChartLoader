using System;
using System.IO;
using System.IO.Compression;

namespace InFalsusChartLoader
{
    /// <summary>Decodes a PNG into bottom-up RGBA32 pixels ready for Unity Texture2D upload.</summary>
    internal static unsafe class Png
    {
        private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        /// <summary>Decoded pixels: tightly packed RGBA32, row-major from the bottom.</summary>
        internal sealed class Image
        {
            internal int Width;
            internal int Height;
            internal byte[] Rgba;
        }

        internal static Image Decode(byte[] bytes, out string reason)
        {
            reason = null;

            if (bytes == null || bytes.Length < 8)
            {
#if DEBUG
                reason = "the file is too short to be a PNG";
#endif
                return null;
            }

            for (int i = 0; i < Signature.Length; i++)
                if (bytes[i] != Signature[i])
                {
#if DEBUG
                    reason = "the file is not a PNG";
#endif
                    return null;
                }

            int width = 0, height = 0, bitDepth = 0, colourType = 0, interlace = 0;
            bool haveHeader = false;
            byte[] palette = null;

            using var compressed = new MemoryStream();
            int at = 8;

            while (at + 8 <= bytes.Length)
            {
                int length = ReadInt32(bytes, at);
                if (length < 0 || at + 12 + (long)length > bytes.Length)
                {
#if DEBUG
                    reason = "a PNG chunk runs past the end of the file";
#endif
                    return null;
                }

                int body = at + 8;

                if (IsChunk(bytes, at + 4, "IHDR"))
                {
                    width = ReadInt32(bytes, body);
                    height = ReadInt32(bytes, body + 4);
                    bitDepth = bytes[body + 8];
                    colourType = bytes[body + 9];
                    interlace = bytes[body + 12];
                    haveHeader = true;

                    if (width <= 0 || height <= 0)
                    {
#if DEBUG
                        reason = "the PNG has no pixels";
#endif
                        return null;
                    }
                    if (interlace != 0)
                    {
#if DEBUG
                        reason = "interlaced PNGs are not supported";
#endif
                        return null;
                    }
                    if (bitDepth != 8)
                    {
#if DEBUG
                        reason = $"only 8-bit PNGs are supported, this one is {bitDepth}-bit";
#endif
                        return null;
                    }
                    if (colourType != 0 && colourType != 2 && colourType != 3 && colourType != 4 && colourType != 6)
                    {
#if DEBUG
                        reason = $"PNG colour type {colourType} is not supported";
#endif
                        return null;
                    }
                }
                else if (IsChunk(bytes, at + 4, "PLTE"))
                {
                    palette = new byte[length];
                    Buffer.BlockCopy(bytes, body, palette, 0, length);
                }
                else if (IsChunk(bytes, at + 4, "IDAT"))
                {
                    compressed.Write(bytes, body, length);
                }
                else if (IsChunk(bytes, at + 4, "IEND"))
                {
                    break;
                }

                at = body + length + 4;
            }

            if (!haveHeader)
            {
#if DEBUG
                reason = "the PNG has no header chunk";
#endif
                return null;
            }
            if (colourType == 3 && palette == null)
            {
#if DEBUG
                reason = "the PNG is paletted but has no palette";
#endif
                return null;
            }

            int channels = Channels(colourType);
            int stride = width * channels;
            int expected = (stride + 1) * height;

            byte[] raw;
            try
            {
                raw = Inflate(compressed.GetBuffer(), (int)compressed.Length, expected, out int inflated);
                if (inflated < expected)
                {
#if DEBUG
                    reason = "the PNG data is shorter than its header says";
#endif
                    return null;
                }
            }
            catch (Exception e)
            {
#if DEBUG
                reason = $"the PNG data could not be decompressed: {Diagnostics.Describe(e)}";
#else
                _ = e;
#endif
                return null;
            }

            byte[] pixels;
            try
            {
                pixels = Unfilter(raw, height, channels, stride);
            }
            catch (Exception e)
            {
#if DEBUG
                reason = $"the PNG rows could not be reconstructed: {Diagnostics.Describe(e)}";
#else
                _ = e;
#endif
                return null;
            }

            byte[] rgba;
            if (colourType == 6)
            {
                FlipRowsInPlace(pixels, width * 4, height);
                rgba = pixels;
            }
            else
            {
                rgba = ToRgbaBottomUp(pixels, width, height, colourType, palette, out reason);
                if (rgba == null) return null;
            }

            return new Image { Width = width, Height = height, Rgba = rgba };
        }

        private static bool IsChunk(byte[] bytes, int at, string name) =>
            bytes[at] == name[0] && bytes[at + 1] == name[1] &&
            bytes[at + 2] == name[2] && bytes[at + 3] == name[3];

        private static int Channels(int colourType) =>
            colourType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, _ => 4 };

        private static byte[] Inflate(byte[] zlib, int length, int expected, out int read)
        {
            if (length < 2) throw new InvalidDataException("no zlib data");

            var output = new byte[expected];
            using var input = new MemoryStream(zlib, 2, length - 2, writable: false);
            using var inflate = new DeflateStream(input, CompressionMode.Decompress);

            read = 0;
            while (read < expected)
            {
                int n = inflate.Read(output, read, expected - read);
                if (n <= 0) break;
                read += n;
            }

            return output;
        }

        private static byte[] Unfilter(byte[] raw, int height, int channels, int stride)
        {
            var pixels = new byte[stride * height];
            int rowStride = stride + 1;

            fixed (byte* srcBase = raw)
            fixed (byte* dstBase = pixels)
            {
                for (int y = 0; y < height; y++)
                {
                    byte* src = srcBase + (long)y * rowStride;
                    int filter = *src++;
                    byte* dst = dstBase + (long)y * stride;
                    byte* up = dst - stride;

                    switch (filter)
                    {
                        case 0:
                            Buffer.MemoryCopy(src, dst, stride, stride);
                            break;
                        case 1:
                            for (int x = 0; x < stride; x++)
                                dst[x] = (byte)(src[x] + (x >= channels ? dst[x - channels] : 0));
                            break;
                        case 2:
                            if (y == 0) Buffer.MemoryCopy(src, dst, stride, stride);
                            else
                                for (int x = 0; x < stride; x++)
                                    dst[x] = (byte)(src[x] + up[x]);
                            break;
                        case 3:
                            for (int x = 0; x < stride; x++)
                            {
                                int left = x >= channels ? dst[x - channels] : 0;
                                int above = y > 0 ? up[x] : 0;
                                dst[x] = (byte)(src[x] + ((left + above) >> 1));
                            }
                            break;
                        case 4:
                            for (int x = 0; x < stride; x++)
                            {
                                int left = x >= channels ? dst[x - channels] : 0;
                                int above = y > 0 ? up[x] : 0;
                                int aboveLeft = y > 0 && x >= channels ? up[x - channels] : 0;
                                dst[x] = (byte)(src[x] + Paeth(left, above, aboveLeft));
                            }
                            break;
                        default:
                            throw new InvalidDataException($"row {y} has filter {filter}");
                    }
                }
            }

            return pixels;
        }

        private static void FlipRowsInPlace(byte[] buffer, int rowBytes, int height)
        {
            int half = height >> 1;
            int qwords = rowBytes >> 3;
            int tail = rowBytes & 7;

            fixed (byte* p = buffer)
            {
                for (int y = 0; y < half; y++)
                {
                    byte* top = p + (long)y * rowBytes;
                    byte* bot = p + (long)(height - 1 - y) * rowBytes;
                    ulong* t64 = (ulong*)top;
                    ulong* b64 = (ulong*)bot;
                    for (int i = 0; i < qwords; i++)
                    {
                        ulong tmp = t64[i];
                        t64[i] = b64[i];
                        b64[i] = tmp;
                    }
                    int off = qwords << 3;
                    for (int i = 0; i < tail; i++)
                    {
                        byte tmp = top[off + i];
                        top[off + i] = bot[off + i];
                        bot[off + i] = tmp;
                    }
                }
            }
        }

        private static int Paeth(int left, int above, int aboveLeft)
        {
            int estimate = left + above - aboveLeft;
            int dl = Math.Abs(estimate - left);
            int da = Math.Abs(estimate - above);
            int dal = Math.Abs(estimate - aboveLeft);

            if (dl <= da && dl <= dal) return left;
            return da <= dal ? above : aboveLeft;
        }

        private static byte[] ToRgbaBottomUp(byte[] pixels, int width, int height, int colourType,
                                             byte[] palette, out string reason)
        {
            reason = null;
            int dstRowBytes = width * 4;
            int srcChannels = Channels(colourType);
            int srcRowBytes = width * srcChannels;
            var rgba = new byte[dstRowBytes * height];

            fixed (byte* srcBase = pixels)
            fixed (byte* dstBase = rgba)
            {
                for (int y = 0; y < height; y++)
                {
                    byte* src = srcBase + (long)y * srcRowBytes;
                    byte* dst = dstBase + (long)(height - 1 - y) * dstRowBytes;

                    switch (colourType)
                    {
                        case 2:
                            for (int x = 0; x < width; x++, src += 3, dst += 4)
                            {
                                dst[0] = src[0];
                                dst[1] = src[1];
                                dst[2] = src[2];
                                dst[3] = 255;
                            }
                            break;
                        case 0:
                            for (int x = 0; x < width; x++, src++, dst += 4)
                            {
                                dst[0] = dst[1] = dst[2] = *src;
                                dst[3] = 255;
                            }
                            break;
                        case 4:
                            for (int x = 0; x < width; x++, src += 2, dst += 4)
                            {
                                dst[0] = dst[1] = dst[2] = src[0];
                                dst[3] = src[1];
                            }
                            break;
                        case 3:
                            int paletteLen = palette.Length;
                            for (int x = 0; x < width; x++, src++, dst += 4)
                            {
                                int entry = *src * 3;
                                if (entry + 2 >= paletteLen)
                                {
#if DEBUG
                                    reason = "the PNG uses a palette entry that is not in its palette";
#endif
                                    return null;
                                }
                                dst[0] = palette[entry];
                                dst[1] = palette[entry + 1];
                                dst[2] = palette[entry + 2];
                                dst[3] = 255;
                            }
                            break;
                    }
                }
            }

            return rgba;
        }

        private static int ReadInt32(byte[] bytes, int at) =>
            (bytes[at] << 24) | (bytes[at + 1] << 16) | (bytes[at + 2] << 8) | bytes[at + 3];
    }
}
