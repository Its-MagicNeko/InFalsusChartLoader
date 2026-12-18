using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Rewrites stored custom result keys to the song IDs assigned in this run.</summary>
    internal static unsafe class ResultKeys
    {
        internal static long Refiled;

        internal static void Migrate(IntPtr table)
        {
            if (table == IntPtr.Zero) return;

            try
            {
                GameSchema.EnsureInitialized();
                IntPtr tableClass = GameSchema.GameResultsClass;
                int highscores = FieldResolver.FieldOn(tableClass, "highscores");
                if (tableClass == IntPtr.Zero || highscores < 0) { MigrateFailed("no table"); return; }

                IntPtr scores = Memory.Ptr(table + highscores);
                if (!Memory.LooksLikeObject(scores)) return;

                var slots = new Dictionary<string, ushort>();
                foreach (KeyValuePair<ushort, ChartInfo> song in SongCatalog.ById)
                    slots[song.Value.BaseName] = song.Key;
                if (slots.Count == 0) return;

                IntPtr scoresClass = IL2CPP.il2cpp_object_get_class(scores);
                IntPtr count = MethodResolver.MethodOn(scoresClass, "get_Count", 0);
                IntPtr keys = MethodResolver.MethodOn(scoresClass, "get_Keys", 0);
                IntPtr values = MethodResolver.MethodOn(scoresClass, "get_Values", 0);
                IntPtr take = MethodResolver.MethodOn(scoresClass, "Remove", 2);
                IntPtr write = MethodResolver.MethodOn(scoresClass, "set_Item", 2);
                if (count == IntPtr.Zero || keys == IntPtr.Zero || values == IntPtr.Zero ||
                    take == IntPtr.Zero || write == IntPtr.Zero)
                { MigrateFailed("no method"); return; }

                IntPtr raised = IntPtr.Zero;
                IntPtr boxed = IL2CPP.il2cpp_runtime_invoke(count, scores, null, ref raised);
                if (raised != IntPtr.Zero) { MigrateFailed(Raised.Text(raised)); return; }
                int stored = Memory.LooksLikeObject(boxed) ? Memory.I32(boxed + RuntimeOffsets.BoxedData) : 0;
                if (stored <= 0) return;

                raised = IntPtr.Zero;
                IntPtr collection = IL2CPP.il2cpp_runtime_invoke(keys, scores, null, ref raised);
                if (raised != IntPtr.Zero) { MigrateFailed(Raised.Text(raised)); return; }
                IntPtr copy = Memory.LooksLikeObject(collection)
                    ? MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(collection), "CopyTo", 2)
                    : IntPtr.Zero;
                IntPtr keyElement = ElementClass(copy);
                if (keyElement == IntPtr.Zero) { MigrateFailed("no key type"); return; }

                raised = IntPtr.Zero;
                IntPtr records = IL2CPP.il2cpp_runtime_invoke(values, scores, null, ref raised);
                if (raised != IntPtr.Zero) { MigrateFailed(Raised.Text(raised)); return; }
                IntPtr valueCopy = Memory.LooksLikeObject(records)
                    ? MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(records), "CopyTo", 2)
                    : IntPtr.Zero;
                IntPtr recordElement = ElementClass(valueCopy);
                if (recordElement == IntPtr.Zero) { MigrateFailed("no record"); return; }

                IntPtr array = IL2CPP.il2cpp_array_new(keyElement, (ulong)stored);
                IntPtr record = IL2CPP.il2cpp_array_new(recordElement, 1);
                int stride = FieldResolver.ElementSize(array, "GameResultKey.Size");
                int nameAt = FieldResolver.FieldOn(keyElement, "BaseName");
                int idAt = FieldResolver.FieldOn(keyElement, "SongId");
                int songIdAt = FieldResolver.FieldOn(recordElement, "SongId");
                if (!Memory.LooksLikeObject(array) || !Memory.LooksLikeObject(record) ||
                    stride <= 0 || nameAt < 0 || idAt < 0 || songIdAt < 0)
                { MigrateFailed("no shape"); return; }

                IntPtr* copyArgs = stackalloc IntPtr[2];
                int zero = 0;
                copyArgs[0] = array;
                copyArgs[1] = (IntPtr)(&zero);
                raised = IntPtr.Zero;
                IL2CPP.il2cpp_runtime_invoke(copy, collection, (void**)copyArgs, ref raised);
                if (raised != IntPtr.Zero) { MigrateFailed(Raised.Text(raised)); return; }

                IntPtr arrayHandle = IL2CPP.il2cpp_gchandle_new(array, false);
                IntPtr recordHandle = IL2CPP.il2cpp_gchandle_new(record, false);
                try
                {
                    int dataOffset = RuntimeOffsets.ArrayDataOffset;
                    IntPtr keysAt = array + dataOffset;
                    IntPtr recordAt = record + dataOffset;
                    byte* next = stackalloc byte[stride];
                    IntPtr* takeArgs = stackalloc IntPtr[2];
                    IntPtr* writeArgs = stackalloc IntPtr[2];

                    for (int i = 0; i < stored; i++)
                    {
                        IntPtr key = keysAt + i * stride;
                        IntPtr namePointer = Memory.Ptr(key + nameAt);
                        string name = namePointer == IntPtr.Zero ? null : Memory.Text(namePointer);
                        if (name == null || !slots.TryGetValue(name, out ushort slot)) continue;
                        if (Memory.U16(key + idAt) == slot) continue;

                        takeArgs[0] = key;
                        takeArgs[1] = recordAt;
                        raised = IntPtr.Zero;
                        IntPtr removed = IL2CPP.il2cpp_runtime_invoke(take, scores, (void**)takeArgs, ref raised);
                        if (raised != IntPtr.Zero) { MigrateFailed(Raised.Text(raised)); return; }
                        if (!Memory.LooksLikeObject(removed) || Memory.U8(removed + RuntimeOffsets.BoxedData) == 0)
                            continue;

                        Memory.WriteU16(recordAt + songIdAt, slot);
                        Buffer.MemoryCopy((void*)key, next, stride, stride);
                        Memory.WriteU16((IntPtr)next + idAt, slot);

                        writeArgs[0] = (IntPtr)next;
                        writeArgs[1] = recordAt;
                        raised = IntPtr.Zero;
                        IL2CPP.il2cpp_runtime_invoke(write, scores, (void**)writeArgs, ref raised);
                        if (raised != IntPtr.Zero) { MigrateFailed(Raised.Text(raised)); return; }

                        Refiled++;
                    }
                }
                finally
                {
                    if (arrayHandle != IntPtr.Zero) IL2CPP.il2cpp_gchandle_free(arrayHandle);
                    if (recordHandle != IntPtr.Zero) IL2CPP.il2cpp_gchandle_free(recordHandle);
                }
            }
            catch (Exception e)
            {
                MigrateFailed(Diagnostics.Describe(e));
            }
        }

        private static void MigrateFailed(string why)
        {
            Diagnostics.Warn("the stored song ids could not be re-filed: " + why);
            Diagnostics.Error("the custom results' stored song ids could not be rewritten, so scores " +
                              "recorded under an earlier build's ids will not be found: " + why);
        }

        private static IntPtr ElementClass(IntPtr copy)
        {
            if (copy == IntPtr.Zero) return IntPtr.Zero;
            IntPtr type = IL2CPP.il2cpp_method_get_param(copy, 0);
            IntPtr arrayClass = type == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_class_from_type(type);
            if (arrayClass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr element = IL2CPP.il2cpp_class_get_element_class(arrayClass);
            return element != IntPtr.Zero && IL2CPP.il2cpp_class_is_valuetype(element) ? element : IntPtr.Zero;
        }
    }
}
