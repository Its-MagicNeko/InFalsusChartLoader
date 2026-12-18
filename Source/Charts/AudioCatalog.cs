using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Custom song audio mapped to virtual streaming IDs and served to FMOD async reads.</summary>
    internal static unsafe class AudioCatalog
    {
        private const string Extension = ".wav";
        private const int HandleIdMask = 0x00FFFFFF;

        [DllImport("ifapp_fmod_native", CallingConvention = CallingConvention.Cdecl)]
        private static extern void ifapp_fmod_native_async_complete(
            IntPtr info, IntPtr doneFn, ulong handle, int result, long startTicks);

        private sealed class Entry
        {
            internal int Index;
            internal byte[] Bytes;
            internal IntPtr FileNamePtr;
            internal IntPtr FileNameHandle;
            internal bool Retired;
        }

        private static readonly object Sync = new();
        private static readonly Dictionary<string, Entry> ByBase = new(StringComparer.Ordinal);
        private static readonly Dictionary<int, Entry> ByIndex = new();
        private static readonly List<Entry> Retired = new();
        private static int _nextId = -1;

        private static IntPtr _setRemoveMethod;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte> _setRemoveFn;
        private static IntPtr _dictRemoveMethod;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte> _dictRemoveFn;
        private static int _fmodOk = int.MinValue;
        private static int _fmodCancelled = int.MinValue;

#if DEBUG
        internal static long Served, ServedBytes;

        internal static int IndexOf(string baseName)
        {
            lock (Sync) return ByBase.TryGetValue(baseName, out Entry entry) ? entry.Index : -1;
        }

        internal static int BytesOf(string baseName)
        {
            lock (Sync) return ByBase.TryGetValue(baseName, out Entry entry) && entry.Bytes != null ? entry.Bytes.Length : -1;
        }
#endif

        internal static bool Prepare(string path, out byte[] audio, out string reason)
        {
            audio = null;
            reason = null;

            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    reason = "the audio file does not exist";
                    return false;
                }

                byte[] bytes = ReadWithoutTags(path);
                if (bytes.Length == 0)
                {
                    reason = "the audio file is empty";
                    return false;
                }

                audio = bytes;
                return true;
            }
            catch (Exception e)
            {
                reason = Diagnostics.Describe(e);
                return false;
            }
        }

        private static byte[] ReadWithoutTags(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long totalLength = stream.Length;
            if (totalLength == 0) return Array.Empty<byte>();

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

        internal static bool Adopt(string baseName, byte[] audio, out string reason)
        {
            reason = null;

            lock (Sync)
            {
                if (ByBase.TryGetValue(baseName, out Entry existing))
                {
                    if (existing.Bytes != null && Same(existing.Bytes, audio)) return true;

                    int fresh = AllocateId();
                    if (fresh < 0)
                    {
                        reason = "the game's streaming asset table is not ready";
                        return false;
                    }

                    Retire(existing);
                    Entry entry = MakeEntry(fresh, baseName, audio);
                    ByBase[baseName] = entry;
                    ByIndex[fresh] = entry;
                    return true;
                }

                int index = AllocateId();
                if (index < 0)
                {
                    reason = "the game's streaming asset table is not ready";
                    return false;
                }

                Entry added = MakeEntry(index, baseName, audio);
                ByBase[baseName] = added;
                ByIndex[index] = added;
                return true;
            }
        }

        private static Entry MakeEntry(int index, string baseName, byte[] audio)
        {
            IntPtr namePtr = IL2CPP.ManagedStringToIl2Cpp(baseName + Extension);
            IntPtr handle = namePtr != IntPtr.Zero ? IL2CPP.il2cpp_gchandle_new(namePtr, false) : IntPtr.Zero;
            return new Entry
            {
                Index = index,
                Bytes = audio,
                FileNamePtr = namePtr,
                FileNameHandle = handle,
            };
        }

        internal static void Prune(ICollection<string> keep)
        {
            lock (Sync)
            {
                foreach (string name in new List<string>(ByBase.Keys))
                {
                    if (keep.Contains(name)) continue;

                    Entry entry = ByBase[name];
                    ByBase.Remove(name);
                    Retire(entry);
                }
            }
        }

        internal static void ReleaseRetired()
        {
            lock (Sync)
            {
                if (Retired.Count == 0) return;

                foreach (Entry entry in Retired)
                {
                    ByIndex.Remove(entry.Index);
                    entry.Bytes = null;
                    if (entry.FileNameHandle != IntPtr.Zero)
                    {
                        IL2CPP.il2cpp_gchandle_free(entry.FileNameHandle);
                        entry.FileNameHandle = IntPtr.Zero;
                    }
                    entry.FileNamePtr = IntPtr.Zero;
                }

                Retired.Clear();
            }
        }

        private static int AllocateId()
        {
            if (_nextId < 0)
            {
                int shipped = ShippedAssetCount();
                if (shipped < 0) return -1;
                _nextId = shipped;
            }

            return _nextId++;
        }

        private static int ShippedAssetCount()
        {
            GameSchema.EnsureInitialized();
            if (GameSchema.StreamingInstanceField == IntPtr.Zero || GameSchema.StreamingFilesOffset < 0)
                return -1;

            IntPtr instance = RuntimeOffsets.ReadStaticPtr(GameSchema.StreamingInstanceField);
            if (!Memory.LooksLikeObject(instance)) return -1;

            IntPtr files = Memory.Ptr(instance + GameSchema.StreamingFilesOffset);
            return Memory.LooksLikeObject(files) ? RuntimeOffsets.ArrayLength(files) : -1;
        }

        private static void Retire(Entry entry)
        {
            if (entry.Retired) return;
            entry.Retired = true;
            Retired.Add(entry);
        }

        private static bool Same(byte[] left, byte[] right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null || left.Length != right.Length) return false;
            return left.AsSpan().SequenceEqual(right);
        }

        internal static bool TryResolve(IntPtr namePtr, IntPtr indexPtr)
        {
            if (!CouldBeAudio(namePtr)) return false;

            string name = Memory.Text(namePtr, 128);
            if (name == null || !name.EndsWith(Extension, StringComparison.Ordinal)) return false;

            string baseName = name.Substring(0, name.Length - Extension.Length);
            if (baseName.Length == 0) return false;

            int index;
            lock (Sync)
            {
                if (!ByBase.TryGetValue(baseName, out Entry entry)) return false;
                index = entry.Index;
            }

            Memory.WriteI32(indexPtr, index);
            return true;
        }

        internal static bool TryLength(int index, IntPtr lengthPtr)
        {
            int length;
            lock (Sync)
            {
                if (!ByIndex.TryGetValue(index, out Entry entry) || entry.Bytes == null) return false;
                length = entry.Bytes.Length;
            }

            Memory.WriteI32(lengthPtr, length);
            return true;
        }

        internal static bool TryFileName(int index, out IntPtr fileName)
        {
            lock (Sync)
            {
                if (ByIndex.TryGetValue(index, out Entry entry) && entry.FileNamePtr != IntPtr.Zero)
                {
                    fileName = entry.FileNamePtr;
                    return true;
                }
            }

            fileName = IntPtr.Zero;
            return false;
        }

        internal static bool TryLengthFast(int index, out int length)
        {
            lock (Sync)
            {
                if (ByIndex.TryGetValue(index, out Entry entry) && entry.Bytes != null)
                {
                    length = entry.Bytes.Length;
                    return true;
                }
            }

            length = 0;
            return false;
        }

        internal static bool TryServe(IntPtr record)
        {
            ulong handle = (ulong)Memory.I64(record + GameSchema.AsyncRecHandleOffset);
            int index = (int)(handle & (ulong)HandleIdMask);

            byte[] bytes;
            lock (Sync)
            {
                if (!ByIndex.TryGetValue(index, out Entry entry) || entry.Bytes == null) return false;
                bytes = entry.Bytes;
            }

            if (!EnsureResultCodes()) return false;

            IntPtr info = Memory.Ptr(record + GameSchema.AsyncRecInfoOffset);
            if (info == IntPtr.Zero) return false;

            IntPtr doneFn = Memory.Ptr(record + GameSchema.AsyncRecDoneOffset);
            long startTicks = Memory.I64(record + GameSchema.AsyncRecStartTicksOffset);

            IntPtr set0 = RuntimeOffsets.ReadStaticPtr(GameSchema.AsyncSet0Field);
            IntPtr set1 = RuntimeOffsets.ReadStaticPtr(GameSchema.AsyncSet1Field);
            bool r0 = RemoveFromSet(set0, info);
            bool r1 = RemoveFromSet(set1, info);

            if (r0 && r1)
            {
                RemoveFromDict(RuntimeOffsets.ReadStaticPtr(GameSchema.AsyncRecordsDictField), info);
                ifapp_fmod_native_async_complete(info, doneFn, handle, _fmodCancelled, startTicks);
                return true;
            }

            int offset = Memory.I32(info + GameSchema.AsyncInfoOffsetField);
            int size = Memory.I32(info + GameSchema.AsyncInfoSizeBytesField);
            IntPtr buffer = Memory.Ptr(info + GameSchema.AsyncInfoBufferField);
            if (buffer == IntPtr.Zero || size < 0) return false;

            int available = offset >= 0 && offset < bytes.Length ? bytes.Length - offset : 0;
            int count = Math.Min(size, available);
            if (count > 0) Marshal.Copy(bytes, offset, buffer, count);

#if DEBUG
            Served++;
            ServedBytes += count;
#endif

            Memory.WriteI32(info + GameSchema.AsyncInfoBytesReadField, count);
            ifapp_fmod_native_async_complete(info, doneFn, handle, _fmodOk, startTicks);
            return true;
        }

        private static bool EnsureResultCodes()
        {
            if (_fmodOk == int.MinValue)
            {
                _fmodOk = FieldResolver.EnumValue("FMOD.RESULT", "OK");
                _fmodCancelled = FieldResolver.EnumValue("FMOD.RESULT", "ERR_FILE_DISKEJECTED");
            }
            return _fmodOk >= 0 && _fmodCancelled >= 0;
        }

        private static bool RemoveFromSet(IntPtr set, IntPtr item)
        {
            if (!Memory.LooksLikeObject(set)) return false;

            if (_setRemoveFn == null)
            {
                IntPtr method = MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(set), "Remove", 1);
                IntPtr code = GameSchema.CodeOf(method);
                if (code == IntPtr.Zero) return false;
                _setRemoveMethod = method;
                _setRemoveFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte>)code;
            }

            return _setRemoveFn(set, item, _setRemoveMethod) != 0;
        }

        private static void RemoveFromDict(IntPtr dict, IntPtr key)
        {
            if (!Memory.LooksLikeObject(dict)) return;

            if (_dictRemoveFn == null)
            {
                IntPtr method = MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(dict), "Remove", 1);
                IntPtr code = GameSchema.CodeOf(method);
                if (code == IntPtr.Zero) return;
                _dictRemoveMethod = method;
                _dictRemoveFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte>)code;
            }

            _dictRemoveFn(dict, key, _dictRemoveMethod);
        }

        private static bool CouldBeAudio(IntPtr s)
        {
            if (!Memory.LooksLikeObject(s)) return false;

            try
            {
                int length = IL2CPP.il2cpp_string_length(s);
                if (length < Extension.Length + 1 || length > 128) return false;

                char* chars = IL2CPP.il2cpp_string_chars(s);
                return chars != null && chars[length - 1] == 'v';
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
