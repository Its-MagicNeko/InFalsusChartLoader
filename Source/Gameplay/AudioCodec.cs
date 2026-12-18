using System;
using System.IO;

namespace InFalsusChartLoader
{
    /// <summary>Turns a plain audio file into the bytes the game's reader expects.</summary>
    internal static unsafe class AudioCodec
    {
        private const ulong Gold = 0x9E3779B97F4A7C15;
        private const ulong Mul1 = 0xD6E8FEB86659FD93;
        private const ulong Mul2 = 0xA24BAED4963EE407;

        /// <summary>A song's audio with the game's keystream applied.</summary>
        internal sealed class Prepared
        {
            internal byte[] Bytes;

            /// <summary>The length the game must be told the file is, so its read window matches.</summary>
            internal int Length => Bytes.Length;
        }

        /// <summary>Reads <paramref name="path"/> and returns it transformed, or null with a reason.</summary>
        internal static Prepared Load(string path, out string reason)
        {
            reason = null;

            byte[] bytes;
            try
            {
                bytes = ReadWithoutTags(path, out bool emptyFile);
                if (emptyFile)
                {
#if DEBUG
                    reason = $"{Path.GetFileName(path)} is empty";
#endif
                    return null;
                }
            }
            catch (Exception e)
            {
#if DEBUG
                reason = $"{Path.GetFileName(path)} could not be read: {Diagnostics.Describe(e)}";
#else
                _ = e;
#endif
                return null;
            }

            if (bytes.Length == 0)
            {
#if DEBUG
                reason = $"{Path.GetFileName(path)} holds only tag data";
#endif
                return null;
            }

            ulong seed = unchecked(Gold * (uint)bytes.Length);
            int fullWords = bytes.Length >> 3;

            fixed (byte* ptr = bytes)
            {
                ulong* words = (ulong*)ptr;
                for (int w = 0; w < fullWords; w++)
                    words[w] ^= Word(w, seed);

                int tailStart = fullWords << 3;
                if (tailStart < bytes.Length)
                {
                    ulong tail = Word(fullWords, seed);
                    for (int i = tailStart; i < bytes.Length; i++)
                        ptr[i] ^= (byte)(tail >> ((i & 7) << 3));
                }
            }

            return new Prepared { Bytes = bytes };
        }

        /// <summary>Reads the audio payload of a file.</summary>
        private static byte[] ReadWithoutTags(string path, out bool emptyFile)
        {
            emptyFile = false;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long totalLength = stream.Length;
            if (totalLength == 0)
            {
                emptyFile = true;
                return Array.Empty<byte>();
            }

            long start = 0;
            long end = totalLength;

            if (totalLength >= 10)
            {
                Span<byte> header = stackalloc byte[10];
                if (stream.Read(header) == 10 &&
                    header[0] == 'I' && header[1] == 'D' && header[2] == '3')
                {
                    int version = header[3];
                    int size = version == 2
                        ? ((header[6] & 0x7F) << 14) | ((header[7] & 0x7F) << 7) | (header[8] & 0x7F)
                        : ((header[6] & 0x7F) << 21) | ((header[7] & 0x7F) << 14) |
                          ((header[8] & 0x7F) << 7) | (header[9] & 0x7F);

                    long tagEnd = 10L + size + (version >= 4 && (header[5] & 0x10) != 0 ? 10 : 0);
                    if (tagEnd > 0 && tagEnd <= end) start = tagEnd;
                }
            }

            if (end - start >= 128)
            {
                Span<byte> tag = stackalloc byte[3];
                stream.Position = end - 128;
                if (stream.Read(tag) == 3 && tag[0] == 'T' && tag[1] == 'A' && tag[2] == 'G')
                    end -= 128;
            }

            int length = (int)(end - start);
            if (length <= 0) return Array.Empty<byte>();

            var audio = new byte[length];
            stream.Position = start;
            int read = 0;
            while (read < length)
            {
                int n = stream.Read(audio, read, length - read);
                if (n <= 0) break;
                read += n;
            }

            return audio;
        }

        /// <summary>One keystream word.</summary>
        private static ulong Word(long n, ulong seed)
        {
            ulong t = unchecked(Mul1 * (ulong)n + seed);
            ulong u = t ^ Ror(t, 47);
            ulong v = unchecked(Mul2 * u);
            return v ^ Ror(v, 23);
        }

        private static ulong Ror(ulong x, int r) => (x >> r) | (x << (64 - r));
    }
}
