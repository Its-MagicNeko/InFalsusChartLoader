#if DEBUG
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Debug observer for saved selection restoration and registration boundaries.</summary>
    internal static unsafe class SelectionRestoreProbe
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void StartFn(IntPtr self, IntPtr methodInfo);

        private static NativeHook<StartFn> _startHook;
        private static StartFn _start;
        private static long _sequence;
        private static int _starting;

        internal static void Install()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.SongSelectStart);
            if (target == IntPtr.Zero) return;

            _startHook = new NativeHook<StartFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Start,
            };
            _startHook.Attach();
            _start = _startHook.Trampoline;
        }

        internal static void Uninstall() => _startHook?.Detach();

        internal static void Snapshot(string boundary)
        {
            try
            {
                Report($"{boundary} registered={ModCore.Registered} imported={ModCore.HasImported} " +
                       $"offsets={Offsets.Ready} customSongs={SongCatalog.ById.Count} " +
                       $"customPacks={SongCatalog.CustomPackCount}");
                foreach (var pair in SongCatalog.ById)
                    Report($"mapping song={pair.Key} base='{pair.Value.BaseName}' " +
                           $"pack={pair.Value.Pack?.PackId} packIdentity='{pair.Value.Pack?.Id}'");
            }
            catch (Exception e) { Report($"snapshot failed: {Diagnostics.Describe(e)}"); }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void Start(IntPtr self, IntPtr methodInfo)
        {
            _starting++;
            Snapshot("Start before");
            SaveState("Start before");
            _start(self, methodInfo);
            SaveState("Start after");
            try
            {
                int selected = GameSchema.SongSelectSongIdOffset;
                Report($"Start after sceneSong={(selected < 0 ? -1 : Memory.U16(self + selected))}");
                Snapshot("Start after");
            }
            catch (Exception e) { Report($"Start observation failed: {Diagnostics.Describe(e)}"); }
            _starting--;
        }

        internal static void SongRead(ushort pack, ushort song) =>
            Report($"saved song read pack={pack} song={song} starting={_starting} ours={Positions.Ready} {Identity(song)}");

        internal static void SongWritten(ushort pack, ushort song)
        {
            Report($"saved song write pack={pack} song={song} starting={_starting} {Identity(song)}");
            SaveState($"song setter after pack={pack} song={song}");
        }

        internal static void PackSet(ushort pack) =>
            SaveState($"pack setter after requested={pack}");

        internal static void Applied(IntPtr scene, string boundary, ushort song, byte difficulty)
        {
            try
            {
                int selected = GameSchema.SongSelectSongIdOffset;
                Report($"{boundary} requestedSong={song} difficulty={difficulty} " +
                       $"sceneSong={(selected < 0 ? -1 : Memory.U16(scene + selected))} {Identity(song)}");
                SaveState(boundary);
            }
            catch (Exception e) { Report($"apply observation failed: {Diagnostics.Describe(e)}"); }
        }

        private static void SaveState(string boundary)
        {
            try
            {
                IntPtr save = Selection.Save();
                int containerAt = GameSchema.SaveContainerOffset;
                int dataAt = GameSchema.SaveContainerDataOffset;
                int stateAt = FieldResolver.FieldOn(GameSchema.SaveDataClass, "GeneralSaveState");
                int packAt = FieldResolver.FieldOn(GameSchema.GeneralSaveStateClass, "LastSelectedPackId");
                int mapAt = FieldResolver.FieldOn(GameSchema.GeneralSaveStateClass, "PackIdToSelectedSongId");
                if (!Memory.LooksLikeObject(save) || containerAt < 0 || dataAt < 0 || stateAt < 0 || packAt < 0 || mapAt < 0)
                {
                    Report($"{boundary} save selection unavailable");
                    return;
                }

                IntPtr container = Memory.Ptr(save + containerAt);
                if (!Memory.LooksLikeObject(container)) return;
                IntPtr obj = Memory.Ptr(container + dataAt);
                if (!Memory.LooksLikeObject(obj)) return;

                IntPtr state = obj + stateAt;
                ushort selectedPack = Memory.U16(state + packAt);
                IntPtr map = Memory.Ptr(state + mapAt);
                Report($"{boundary} savedPack={selectedPack} map=0x{map.ToInt64():X}");
                if (!Memory.LooksLikeObject(map)) return;

                IntPtr read = MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(map), "TryGetValue", 2);
                if (read == IntPtr.Zero) return;

                var packs = new HashSet<ushort> { selectedPack, GameSchema.InvalidPackId };
                foreach (int id in SongCatalog.LiveCustomPackIds()) packs.Add((ushort)id);
                IntPtr* args = stackalloc IntPtr[2];
                foreach (ushort id in packs)
                {
                    ushort key = id, value = 0;
                    args[0] = (IntPtr)(&key);
                    args[1] = (IntPtr)(&value);
                    IntPtr raised = IntPtr.Zero;
                    IntPtr result = IL2CPP.il2cpp_runtime_invoke(read, map, (void**)args, ref raised);
                    if (raised != IntPtr.Zero) return;
                    bool found = result != IntPtr.Zero && Memory.U8(result + RuntimeOffsets.BoxedData) != 0;
                    Report($"{boundary} stored pack={key} found={found} song={(found ? value : -1)}");
                }
            }
            catch (Exception e) { Report($"{boundary} save observation failed: {Diagnostics.Describe(e)}"); }
        }

        private static string Identity(ushort song) =>
            SongCatalog.ById.TryGetValue(song, out ChartInfo info)
                ? $"custom='{info.BaseName}' pack={info.Pack?.PackId}"
                : $"not in custom map (count={SongCatalog.ById.Count})";

        private static void Report(string text) =>
            Diagnostics.Info($"probe: selection restore #{++_sequence} {text}");
    }
}
#endif
