using System;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Decodes charts with the game's own decoder.</summary>
    internal static unsafe class ChartCodec
    {
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr> _decode;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> _empty;
        private static int _noteSize;
        private static int _spanSize;
        private static int _spanPtrOffset;
        private static int _spanLenOffset;

        private const int MaxChartMs = 3_600_000;

        internal static int TupleSize => RuntimeOffsets.ValueSize(GameSchema.ChartTupleClass);

        internal static bool Resolve()
        {
            GameSchema.EnsureInitialized();

            IntPtr decode = GameSchema.CodeOf(GameSchema.ChartDecodeMethod);
            IntPtr empty = GameSchema.CodeOf(GameSchema.ChartEmptyMethod);
            if (decode == IntPtr.Zero || empty == IntPtr.Zero) return false;

            if (!RuntimeOffsets.TrySpanLayout(GameSchema.ReadOnlySpanByteClass,
                    out _spanSize, out _spanPtrOffset, out _spanLenOffset))
                return false;

            _noteSize = RuntimeOffsets.ValueSize(GameSchema.ChartNoteClass);
            Offsets.Note.Side = GameSchema.NoteSideOffset;
            Offsets.Note.Type = GameSchema.NoteTypeOffset;
            Offsets.Note.StartMs = GameSchema.NoteStartMsOffset;
            Offsets.Note.EndMs = GameSchema.NoteEndMsOffset;

            if (_noteSize <= 0 || GameSchema.ChartTupleNotesOffset < 0 ||
                GameSchema.ChartNoteSides.Count == 0 || GameSchema.ChartNoteTypes.Count == 0 ||
                Offsets.Note.Side < 0 || Offsets.Note.Type < 0 ||
                Offsets.Note.StartMs < 0 || Offsets.Note.EndMs < 0)
            {
                Diagnostics.Error("the chart decoder layout could not be read in this build");
                return false;
            }

            _decode = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr>)decode;
            _empty = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)empty;
            return true;
        }

        internal static bool Empty(IntPtr tuple)
        {
            if (_empty == null)
            {
                Diagnostics.Error("the game's empty-chart constructor is not in this build; a chart " +
                                  "that fails to decode cannot be served");
                return false;
            }

            _empty(tuple, IntPtr.Zero);
            return true;
        }

        internal static byte[] PrepareIcp1(byte[] bytes, string seed)
        {
#if IF_SPC_API
            if (!StartsWithIcp1(bytes))
            {
                if_spc_api.Conversion conversion = if_spc_api.Converter.Convert(bytes, seed);
                if (conversion.Ok) return conversion.Output;
            }
#endif
            return bytes;
        }

        internal static bool TryDecode(byte[] bytes, string seed, IntPtr tuple, out string reason)
        {
            reason = null;

            if (_decode == null)
            {
#if DEBUG
                reason = "the chart decoder could not be reached";
#endif
                return false;
            }

            bytes = PrepareIcp1(bytes, seed);

            IntPtr name = IL2CPP.ManagedStringToIl2Cpp(seed);
            if (name == IntPtr.Zero)
            {
#if DEBUG
                reason = $"the name '{seed}' could not be passed to the decoder";
#endif
                return false;
            }

            byte* span = stackalloc byte[_spanSize];
            fixed (byte* data = bytes)
            {
                *(IntPtr*)(span + _spanPtrOffset) = (IntPtr)data;
                *(int*)(span + _spanLenOffset) = bytes.Length;
                _decode(tuple, (IntPtr)span, name, IntPtr.Zero);
            }

            return Inspect(tuple, seed, out reason);
        }

        private static bool Inspect(IntPtr tuple, string seed, out string reason)
        {
            reason = null;

            IntPtr notes = Memory.Ptr(tuple + GameSchema.ChartTupleNotesOffset);
            if (!Memory.TryList(notes, out IntPtr items, out int count))
            {
#if DEBUG
                reason = "the decoder returned no note list";
#endif
                return false;
            }
            if (count == 0)
            {
#if DEBUG
                reason = "the decoder found no notes (bad container, or encoded under another name)";
#endif
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                IntPtr note = items + i * _noteSize;

                int side = Memory.I32(note + Offsets.Note.Side);
                uint type = Memory.U32(note + Offsets.Note.Type);
                int start = Memory.I32(note + Offsets.Note.StartMs);
                int end = Memory.I32(note + Offsets.Note.EndMs);

                if (!GameSchema.ChartNoteSides.Contains(side))
                {
#if DEBUG
                    reason = $"note {i} is on plane {side} under the name '{seed}'; " +
                             "the file is probably not encoded under that name";
                    Dump(items, count);
#endif
                    return false;
                }
                if (!GameSchema.ChartNoteTypes.Contains(type))
                {
#if DEBUG
                    reason = $"note {i} has type {type} under the name '{seed}'; " +
                             "the file is probably not encoded under that name";
                    Dump(items, count);
#endif
                    return false;
                }
                if (start < 0 || end < start || end > MaxChartMs)
                {
#if DEBUG
                    reason = $"note {i} runs {start}..{end}ms under the name '{seed}'; " +
                             "the file is probably not encoded under that name";
                    Dump(items, count);
#endif
                    return false;
                }
            }

            Diagnostics.Info($"decoded '{seed}': {count} notes, {_noteSize}-byte records");
            return true;
        }

#if DEBUG
        private static void Dump(IntPtr items, int count)
        {
            int show = count < 4 ? count : 4;
            for (int i = 0; i < show; i++)
            {
                IntPtr note = items + i * _noteSize;

                var text = new System.Text.StringBuilder(_noteSize * 2);
                for (int b = 0; b < _noteSize; b++)
                    text.Append(Memory.U8(note + b).ToString("X2"));

                Diagnostics.Info($"  note[{i}] {text}");
            }
        }
#endif

#if IF_SPC_API
        private static bool StartsWithIcp1(byte[] bytes) =>
            bytes != null && bytes.Length >= 4 &&
            bytes[0] == (byte)'I' && bytes[1] == (byte)'C' &&
            bytes[2] == (byte)'P' && bytes[3] == (byte)'1';
#endif
    }
}
