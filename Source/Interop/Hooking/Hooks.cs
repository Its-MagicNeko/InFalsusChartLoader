using System;

namespace InFalsusChartLoader
{
    /// <summary>Installs and tracks native detours and disables mod logic on fault.</summary>
    internal static unsafe partial class Hooks
    {
        private static volatile bool _faulted;
        private static int _faults;

        internal static bool Faulted => _faulted;
        internal static int Faults => _faults;
        internal static bool Playing;
        internal static int Installed { get; private set; }
        internal static int Attempted { get; private set; }

#if DEBUG
        internal static long ChartLoadCalls, ChartLoadServed;
        internal static long AudioNameCalls, AudioNameHits;
        internal static long AudioReadCalls, AudioReadServed;
        internal static long SongJacketCalls, SongJacketMatched, SongJacketAsked;
        internal static long ChartJacketCalls, ChartJacketMatched;
        internal static long ReleaserCalls, ReleaserClaimed;
        internal static long BlockingCalls, BlockingClaimed;
        internal static long BackgroundCalls, BackgroundMatched, BackgroundUnset;
        internal static long ChartStarts;
        internal static long MusicPauses, MusicResumes;
#endif

        internal static void Install()
        {
            int installed = 0;
            int attempted = 0;

            void Count(bool ok) { attempted++; if (ok) installed++; }

            Count(InstallChartLoad());
            Count(InstallChartStart());
            Count(InstallGameEnd());
            Count(InstallPause());
            Count(InstallAudioLoad());
            Count(InstallJacket());
            Count(InstallSongSelect());
            Count(InstallDifficultyState());
            Count(InstallPackVisual());
            Count(InstallPackOwned());
            Count(InstallPackList());
            Count(InstallPositions());
            Count(InstallCustomResults());
            Count(InstallResultsUnlock());
            Count(InstallPlayGate());
            Count(InstallSceneSwitch());
            Count(InstallHub());
            Count(ShaderRuntime.Install());

            Installed = installed;
            Attempted = attempted;

            Diagnostics.Load($"{installed}/{attempted} hooks installed");
            if (installed < attempted)
                Diagnostics.Warn("a hook is missing; whatever it drives will silently do nothing");
        }

        internal static void Uninstall()
        {
            ShaderRuntime.Uninstall();
            DetachHub();
            DetachSceneSwitch();
            DetachPlayGate();
            DetachResultsUnlock();
            DetachCustomResults();
            DetachPositions();
            DetachPackList();
            DetachPackOwned();
            DetachPackVisual();
            DetachDifficultyState();
            DetachSongSelect();
            DetachJacket();
            DetachAudioLoad();
            DetachPause();
            DetachGameEnd();
            DetachChartStart();
            DetachChartLoad();
        }

        internal static bool Attach<T>(Hook hook, IntPtr target, IntPtr detour,
                                       out NativeHook<T> slot, out T trampoline) where T : Delegate
        {
            byte[] prologue = Prologue(target);
            slot = new NativeHook<T> { Target = target, Detour = detour };
            slot.Attach();
            trampoline = slot.Trampoline;
#if DEBUG
            Diagnostics.Info($"{Name(hook)} hooked");
#endif
            return Landed(hook, target, prologue);
        }

        internal static void Detach<T>(ref NativeHook<T> slot, ref T trampoline) where T : Delegate
        {
            slot?.Detach();
            slot = null;
            trampoline = null;
        }

        private static byte[] Prologue(IntPtr target, int count = 8)
        {
            if (target == IntPtr.Zero) return null;
            var bytes = new byte[count];
            for (int i = 0; i < count; i++) bytes[i] = *(byte*)(target + i);
            return bytes;
        }

        private static bool Patched(IntPtr target, byte[] prologue)
        {
            if (target == IntPtr.Zero || prologue == null) return false;
            for (int i = 0; i < prologue.Length; i++)
                if (*(byte*)(target + i) != prologue[i]) return true;
            return false;
        }

        internal enum Hook
        {
            ChartLoader,
            AudioRead,
            AudioName,
            AudioLength,
            AudioFileName,
            AudioLengthFast,
            JacketReference,
            JacketMaterial,
            ChartReference,
            ChartMaterial,
            TexByChart,
            TexBySong,
            AtlasBeginLoad,
            AtlasTryResolve,
            AtlasGetTexture,
            Background,
            ChartStart,
            GameEnd,
            MusicPause,
            MusicResume,
            SongSelectApply,
            DifficultyState,
            DifficultyLockReason,
            UnlockedIds,
            UnlockedSongs,
            PackVisual,
            PackOwned,
            PackList,
            ResultRead,
            ResultReadFull,
            ResultHasAny,
            ResultUpdate,
            EncounterResult,
            ResultsUnlock,
            PlayGate,
            SceneSwitch,
            HubRefresh,
            CurrentPack,
            SelectPack,
            SavedSong,
            SaveSong,
            SlotWrite,
            SlotRead,
            SaveRequest,
            ShaderRenderGraph,
            ShaderDrawProcedural,
            ShaderD3D11Draw,
        }

        private static bool Landed(Hook hook, IntPtr target, byte[] prologue)
        {
            if (Patched(target, prologue)) return true;
#if DEBUG
            Diagnostics.Warn($"{Name(hook)} was attached but its first bytes are unchanged");
#endif
            return false;
        }

#if DEBUG
        private static string Name(Hook hook) => hook.ToString();
#endif

        private static void Fault(Hook hook, Exception e)
        {
            _faulted = true;
            if (System.Threading.Interlocked.Increment(ref _faults) > 1) return;
            Diagnostics.Error($"{Which(hook)}detour faulted, custom charts disabled: {Diagnostics.Describe(e)}");
        }

        private static string Which(Hook hook)
        {
#if DEBUG
            return Name(hook) + " ";
#else
            return "a ";
#endif
        }
    }
}
