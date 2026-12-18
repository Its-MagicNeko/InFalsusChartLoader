using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Stores custom song results and positions in IFCL.sav using the game's active save schema.</summary>
    internal static unsafe class CustomResults
    {
        private const string FileName = "IFCL.sav";
        private const string TempFileName = "IFCL_temp.sav";
        private const string ShortName = "IFCL";
        private const string ShortTempName = "IFCL_temp";

        private static int _fieldGameResults = Offsets.Unresolved;

        internal static IntPtr Table;
        internal static IntPtr Container;
        [ThreadStatic]
        internal static bool Writing;
        [ThreadStatic]
        internal static bool Reading;
        internal static string FilePath;

#if DEBUG
        internal static long Reads, Served, Updates, Merged, Saves;
        internal static long Late;
        internal static long EncounterWrites, EncounterDropped;
#endif

        private static bool _writeFailed;
        private static IntPtr _containerHandle;
        private static IntPtr _objectHandle;
        private static IntPtr _tableHandle;

        internal static bool Ready => Table != IntPtr.Zero;

        internal static bool IsOurs(IntPtr songInfo) =>
            songInfo != IntPtr.Zero && Offsets.Ready && SongCatalog.ById.ContainsKey(Memory.U16(songInfo + Offsets.Song.Id));

        internal static void Prepare()
        {
            if (Ready) return;
            try
            {
                GameSchema.EnsureInitialized();
                IntPtr save = Selection.Save();
                if (save == IntPtr.Zero || GameSchema.SaveContainerOffset < 0 ||
                    GameSchema.SaveContainerBytesOffset < 0 ||
                    GameSchema.SaveContainerLenOffset < 0 || GameSchema.SaveDataClass == IntPtr.Zero ||
                    GameSchema.GameResultsClass == IntPtr.Zero)
                {
                    PrepareFailed("save schema unavailable");
                    return;
                }

                IntPtr official = Memory.Ptr(save + GameSchema.SaveContainerOffset);
                if (!Memory.LooksLikeObject(official))
                {
                    Diagnostics.Error("the game's save could not be reached; the custom songs' scores will not be read or saved");
                    return;
                }

                _fieldGameResults = FieldResolver.FieldOn(GameSchema.SaveDataClass, "GameResults");
                if (_fieldGameResults < 0) { PrepareFailed("no GameResults field"); return; }

                IntPtr klass = IL2CPP.il2cpp_object_get_class(official);
                string officialPath = FindFullPath(klass, official);
                string folder = officialPath == null ? null : Path.GetDirectoryName(officialPath);
                if (string.IsNullOrEmpty(folder))
                {
                    Diagnostics.Error("the save folder could not be read; the custom songs' scores will not be read or saved");
                    return;
                }

                string path = Path.Combine(folder, FileName);
                string tempPath = Path.Combine(folder, TempFileName);

                bool positions = Positions.Create() && Hooks.InstallSaveFollow();
                if (!positions)
                    Diagnostics.Error("the song select positions could not be prepared; the custom packs and songs will not be remembered");

                bool exists = File.Exists(path);
                byte[] known = null;
                bool upgraded = false;
                IntPtr obj = exists ? Load(path, out known, out upgraded) : IntPtr.Zero;
                if (exists && obj == IntPtr.Zero)
                {
                    Diagnostics.Error("the custom results file exists but could not be read, so it was left alone; " +
                                      "the custom songs' scores will not be read or saved");
                    return;
                }

                if (obj == IntPtr.Zero)
                {
                    obj = CreateDefault();
                    if (obj == IntPtr.Zero) { PrepareFailed("no save object"); return; }
                }

                IntPtr table = Memory.Ptr(obj + _fieldGameResults);
                if (!Memory.LooksLikeObject(table))
                {
                    table = NewResults();
                    if (table == IntPtr.Zero) { PrepareFailed("no table"); return; }
                    Memory.WritePtr(obj + _fieldGameResults, table);
                }

                IntPtr container = NewContainer(klass, obj, path, tempPath, upgraded ? null : known);
                if (container == IntPtr.Zero) { PrepareFailed("no container"); return; }

                Root(ref _containerHandle, container);
                Root(ref _objectHandle, obj);
                Root(ref _tableHandle, table);

                string failed = SelfCheck(table);
                if (failed != null) { PrepareFailed(failed); return; }

                Container = container;
                Table = table;
                FilePath = path;
                Positions.Ready = positions;

                Diagnostics.Load("custom results: " + (exists ? "opened " : "prepared ") + path);

                ResultKeys.Migrate(table);
                if (upgraded || ResultKeys.Refiled > 0)
                {
                    if (ResultKeys.Refiled > 0)
                        Diagnostics.Load($"custom results: {ResultKeys.Refiled} record(s) filed under this build's song ids");
                    Save();
                }
            }
            catch (Exception e)
            {
                PrepareFailed(Diagnostics.Describe(e));
            }
        }

        internal static void MigrateAndSave()
        {
            if (Table == IntPtr.Zero) return;
            long before = ResultKeys.Refiled;
            ResultKeys.Migrate(Table);
            if (ResultKeys.Refiled > before) Save();
        }

        private static void PrepareFailed(string why) =>
            Diagnostics.Error("the custom results could not be prepared; the custom songs' scores " +
                              "will not be read or saved: " + why);

        private static void Root(ref IntPtr handle, IntPtr obj)
        {
            if (handle == IntPtr.Zero && obj != IntPtr.Zero)
                handle = IL2CPP.il2cpp_gchandle_new(obj, false);
        }

        private static string SelfCheck(IntPtr table)
        {
            IntPtr method = MethodOn(GameSchema.GameResultsClass, "TryGetResult", 3);
            if (method == IntPtr.Zero) return "no self-test (the record reader could not be found)";

            try
            {
                byte* song = stackalloc byte[Offsets.Song.Size];
                for (int i = 0; i < Offsets.Song.Size; i++) song[i] = 0;
                *(IntPtr*)(song + Offsets.Song.BaseName) = Str("IFCL self test");

                byte difficulty = (byte)FieldResolver.EnumValue("ChartDifficultyFlag", "Minimal");
                int record = RuntimeOffsets.ValueSize(GameSchema.GameResultValueClass);
                if (record <= 0) return "no self-test (the result record's size could not be read)";

                byte* result = stackalloc byte[record];
                IntPtr* args = stackalloc IntPtr[3];
                args[0] = (IntPtr)song;
                args[1] = (IntPtr)(&difficulty);
                args[2] = (IntPtr)result;

                IntPtr raised = IntPtr.Zero;
                IL2CPP.il2cpp_runtime_invoke(method, table, (void**)args, ref raised);
                return raised != IntPtr.Zero ? "the table failed its self-test: " + Raised.Text(raised) : null;
            }
            catch (Exception e)
            {
                return "the self-test could not be run: " + Diagnostics.Describe(e);
            }
        }

        internal static void Save()
        {
            if (Container == IntPtr.Zero) return;

            try
            {
                IntPtr saveMethod = GameSchema.SaveContainerSave;
                if (saveMethod == IntPtr.Zero)
                {
                    SaveFailed("the save method is not on the container in this build");
                    return;
                }

                long before = Stamp(FilePath);
                IntPtr raised = IntPtr.Zero;
                Writing = true;
                try
                {
                    IL2CPP.il2cpp_runtime_invoke(saveMethod, Container, null, ref raised);
                }
                finally
                {
                    Writing = false;
                }

                if (raised == IntPtr.Zero)
                {
#if DEBUG
                    Saves++;
#endif
                    return;
                }

                if (Stamp(FilePath) != before)
                {
#if DEBUG
                    Saves++;
                    Late++;
#endif
                    return;
                }

                SaveFailed(Raised.Text(raised));
            }
            catch (Exception e)
            {
                SaveFailed(Diagnostics.Describe(e));
            }
        }

        private static long Stamp(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.LastWriteTimeUtc.Ticks ^ file.Length;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        private static void SaveFailed(string why)
        {
            if (_writeFailed) return;
            _writeFailed = true;
            Diagnostics.Error("the custom results file could not be written; this session's custom " +
                              "scores are not saved: " + why);
        }

        private static IntPtr Load(string path, out byte[] raw, out bool upgraded)
        {
            raw = null;
            upgraded = false;

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception e)
            {
                Diagnostics.Warn($"reading {FileName} failed: {Diagnostics.Describe(e)}");
                return IntPtr.Zero;
            }

            if (bytes.Length == 0)
            {
                Diagnostics.Warn($"{FileName} is empty");
                return IntPtr.Zero;
            }

            raw = bytes;
            IntPtr* args = stackalloc IntPtr[1];
            var chain = GameSchema.SaveMigrationChain;
            for (int i = 0; i < chain.Length; i++)
            {
                IntPtr obj = Deserialize(bytes, chain[i].SaveClass);
                if (obj == IntPtr.Zero) continue;
                if (i == 0) return obj;

                for (int k = i - 1; k >= 0; k--)
                {
                    if (chain[k].MigrateFrom == IntPtr.Zero) return IntPtr.Zero;
                    args[0] = obj;
                    IntPtr raised = IntPtr.Zero;
                    obj = IL2CPP.il2cpp_runtime_invoke(chain[k].MigrateFrom, IntPtr.Zero, (void**)args, ref raised);
                    if (raised != IntPtr.Zero || obj == IntPtr.Zero) return IntPtr.Zero;
                }

                upgraded = true;
                Diagnostics.Load($"custom results: upgraded {FileName} to current save schema");
                return obj;
            }

            return IntPtr.Zero;
        }

        private static string FindFullPath(IntPtr klass, IntPtr container)
        {
            IntPtr stringClass = InteropTypeIndex.ResolveOptional("System.String");
            if (stringClass == IntPtr.Zero) return null;

            IntPtr iter = IntPtr.Zero;
            IntPtr field;
            while ((field = IL2CPP.il2cpp_class_get_fields(klass, ref iter)) != IntPtr.Zero)
            {
                if ((IL2CPP.il2cpp_field_get_flags(field) & (int)FieldAttributes.Static) != 0) continue;
                IntPtr ft = IL2CPP.il2cpp_field_get_type(field);
                if (ft == IntPtr.Zero || IL2CPP.il2cpp_class_from_type(ft) != stringClass) continue;

                int offset = (int)IL2CPP.il2cpp_field_get_offset(field);
                string value = Memory.Text(Memory.Ptr(container + offset), 512);
                if (!string.IsNullOrEmpty(value) && Path.IsPathRooted(value)) return value;
            }

            return null;
        }

        private static IntPtr Deserialize(byte[] bytes, IntPtr saveClass)
        {
            if (saveClass == IntPtr.Zero) return IntPtr.Zero;
            IL2CPP.il2cpp_runtime_class_init(saveClass);

            IntPtr serializer = InteropTypeIndex.ResolveOptional("MemoryPack.MemoryPackSerializer");
            if (serializer == IntPtr.Zero) return IntPtr.Zero;

            IntPtr definition = MethodOn(serializer, "Deserialize", 3, genericOnly: true);
            if (definition == IntPtr.Zero) return IntPtr.Zero;

            IntPtr method = MethodResolver.InflatedMethod(serializer, definition, "MemoryPackSerializer.Deserialize", saveClass);
            if (method == IntPtr.Zero) return IntPtr.Zero;

            if (!RuntimeOffsets.TrySpanLayout(GameSchema.ReadOnlySpanByteClass,
                    out int spanSize, out int ptrOffset, out int lenOffset))
                return IntPtr.Zero;

            IntPtr value = IntPtr.Zero;
            fixed (byte* data = bytes)
            {
                byte* span = stackalloc byte[spanSize];
                *(IntPtr*)(span + ptrOffset) = (IntPtr)data;
                *(int*)(span + lenOffset) = bytes.Length;

                IntPtr* args = stackalloc IntPtr[3];
                args[0] = (IntPtr)span;
                args[1] = (IntPtr)(&value);
                args[2] = RuntimeOffsets.ReadStaticPtr(GameSchema.SaveSerializerOptionsField);

                IntPtr raised = IntPtr.Zero;
                Reading = true;
                try
                {
                    IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, (void**)args, ref raised);
                }
                finally
                {
                    Reading = false;
                }
                if (raised != IntPtr.Zero) return IntPtr.Zero;
            }

            return value;
        }

        private static IntPtr CreateDefault()
        {
            IntPtr method = MethodOn(GameSchema.SaveDataClass, "CreateDefault", 0);
            if (method == IntPtr.Zero) return IntPtr.Zero;

            IntPtr raised = IntPtr.Zero;
            IntPtr obj = IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, null, ref raised);
            return raised == IntPtr.Zero ? obj : IntPtr.Zero;
        }

        private static IntPtr NewResults()
        {
            IntPtr method = MethodOn(GameSchema.GameResultsClass, "Create", 0);
            if (method == IntPtr.Zero) return IntPtr.Zero;

            IntPtr raised = IntPtr.Zero;
            IntPtr table = IL2CPP.il2cpp_runtime_invoke(method, IntPtr.Zero, null, ref raised);
            return raised == IntPtr.Zero ? table : IntPtr.Zero;
        }

        private static IntPtr NewContainer(IntPtr klass, IntPtr saveObject, string path, string tempPath, byte[] known)
        {
            IntPtr ctor = GameSchema.SaveContainerCtor;
            if (ctor == IntPtr.Zero) return IntPtr.Zero;

            IntPtr instance = IL2CPP.il2cpp_object_new(klass);
            if (instance == IntPtr.Zero) return IntPtr.Zero;

            IntPtr* args = stackalloc IntPtr[7];
            args[0] = saveObject;
            args[1] = Str(ShortName);
            args[2] = Str(ShortTempName);
            args[3] = Str(path);
            args[4] = Str(tempPath);
            args[5] = IntPtr.Zero;
            args[6] = IntPtr.Zero;

            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(ctor, instance, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                Diagnostics.Warn($"building the save container raised: {Raised.Text(raised)}");
                return IntPtr.Zero;
            }

            SeedWrittenCache(instance, known);
            return instance;
        }

        private static void SeedWrittenCache(IntPtr container, byte[] known)
        {
            if (container == IntPtr.Zero) return;

            try
            {
                int length = known == null ? 0 : known.Length;
                IntPtr byteClass = InteropTypeIndex.ResolveOptional("System.Byte");
                IntPtr bytes = byteClass == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_array_new(byteClass, (ulong)length);
                if (bytes == IntPtr.Zero) return;

                if (length > 0) Marshal.Copy(known, 0, bytes + RuntimeOffsets.ArrayDataOffset, length);
                Memory.WritePtr(container + GameSchema.SaveContainerBytesOffset, bytes);
                Memory.WriteI32(container + GameSchema.SaveContainerLenOffset, length);
            }
            catch (Exception e)
            {
                Diagnostics.Warn("the container's write cache could not be seeded: " + Diagnostics.Describe(e));
            }
        }

        internal static IntPtr MethodOn(IntPtr klass, string name, int parameters, bool genericOnly = false)
        {
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            if (!genericOnly) return MethodResolver.MethodOn(klass, name, parameters);

            IntPtr iter = IntPtr.Zero;
            IntPtr method;
            while ((method = IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
            {
                if (IL2CPP.il2cpp_method_get_name_(method) != name) continue;
                if ((int)IL2CPP.il2cpp_method_get_param_count(method) != parameters) continue;
                if (!IL2CPP.il2cpp_method_is_generic(method)) continue;
                return method;
            }
            return IntPtr.Zero;
        }

        private static IntPtr Str(string text) => IL2CPP.ManagedStringToIl2Cpp(text);
    }
}
