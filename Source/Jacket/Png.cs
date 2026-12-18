using System;
using System.IO;
using System.IO.Compression;

namespace InFalsusChartLoader
{
    /// <summary>Decodes a PNG into RGBA pixels.</summary>
    internal static unsafe class Png
    {
        /// <summary>The eight bytes every PNG starts with.</summary>
        private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        /// <summary>Decoded pixels: tightly packed RGBA, four bytes each, row-major from the top.</summary>
        internal sealed class Image
        {
            internal int Width;
            internal int Height;
            internal byte[] Rgba;

            /// <summary>The pixels in a `Color32[]` layout.</summary>
            internal byte[] AsColor32 => Rgba;
        }

        /// <summary>Decodes a PNG, or returns null with a reason.</summary>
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

            byte[] rgba = colourType == 6
                ? pixels
                : ToRgba(pixels, width, height, colourType, palette, out reason);
            if (rgba == null) return null;

            return new Image { Width = width, Height = height, Rgba = rgba };
        }

        private static bool IsChunk(byte[] bytes, int at, string name) =>
            bytes[at] == name[0] && bytes[at + 1] == name[1] &&
            bytes[at + 2] == name[2] && bytes[at + 3] == name[3];

        private static int Channels(int colourType) =>
            colourType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, _ => 4 };

        /// <summary>The deflate body of the zlib stream.</summary>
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

        /// <summary>Undoes the per-row filter.</summary>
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

        /// <summary>The PNG predictor.</summary>
        private static int Paeth(int left, int above, int aboveLeft)
        {
            int estimate = left + above - aboveLeft;
            int dl = Math.Abs(estimate - left);
            int da = Math.Abs(estimate - above);
            int dal = Math.Abs(estimate - aboveLeft);

            if (dl <= da && dl <= dal) return left;
            return da <= dal ? above : aboveLeft;
        }

        /// <summary>Converts non-RGBA pixels to RGBA.</summary>
        private static byte[] ToRgba(byte[] pixels, int width, int height, int colourType,
                                     byte[] palette, out string reason)
        {
            reason = null;
            int count = width * height;
            var rgba = new byte[count * 4];

            fixed (byte* srcBase = pixels)
            fixed (byte* dstBase = rgba)
            {
                byte* src = srcBase;
                byte* dst = dstBase;

                switch (colourType)
                {
                    case 2:
                        for (int i = 0; i < count; i++, src += 3, dst += 4)
                        {
                            dst[0] = src[0];
                            dst[1] = src[1];
                            dst[2] = src[2];
                            dst[3] = 255;
                        }
                        break;

                    case 0:
                        for (int i = 0; i < count; i++, src++, dst += 4)
                        {
                            dst[0] = dst[1] = dst[2] = *src;
                            dst[3] = 255;
                        }
                        break;

                    case 4:
                        for (int i = 0; i < count; i++, src += 2, dst += 4)
                        {
                            dst[0] = dst[1] = dst[2] = src[0];
                            dst[3] = src[1];
                        }
                        break;

                    case 3:
                        int paletteLen = palette.Length;
                        for (int i = 0; i < count; i++, src++, dst += 4)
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

            return rgba;
        }

        /// <summary>A PNG length, which is four bytes big-endian.</summary>
        private static int ReadInt32(byte[] bytes, int at) =>
            (bytes[at] << 24) | (bytes[at + 1] << 16) | (bytes[at + 2] << 8) | bytes[at + 3];
    }
}
