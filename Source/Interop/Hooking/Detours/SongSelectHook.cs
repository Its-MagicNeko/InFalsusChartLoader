using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
#if DEBUG
        internal static long ApplyCalls, ApplyReloaded;
        internal static long DifficultyAsked, DifficultyOurs;
#endif

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte ApplyFn(IntPtr self, ushort songId, byte difficulty, int transition, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte DifficultyStateFn(IntPtr save, IntPtr access, IntPtr songInfo,
                                                byte difficulty, byte flags, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FillUnlockedFn(IntPtr self, IntPtr target, IntPtr methodInfo);

        private static NativeHook<ApplyFn> _apply;
        private static ApplyFn _applyTramp;
        private static NativeHook<DifficultyStateFn> _state;
        private static DifficultyStateFn _stateTramp;
        private static NativeHook<DifficultyStateFn> _lockReason;
        private static DifficultyStateFn _lockReasonTramp;
        private static NativeHook<FillUnlockedFn> _unlockedIds;
        private static FillUnlockedFn _unlockedIdsTramp;
        private static NativeHook<FillUnlockedFn> _unlockedSongs;
        private static FillUnlockedFn _unlockedSongsTramp;

        [ThreadStatic]
        private static int _unlockedListingDepth;

        private static bool InstallSongSelect()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.SongSelectApplySelection);
            if (target == IntPtr.Zero) return false;

            return Attach(Hook.SongSelectApply, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ushort, byte, int, IntPtr, byte>)&ApplySelectionDetour,
                          out _apply, out _applyTramp);
        }

        private static void DetachSongSelect() => Detach(ref _apply, ref _applyTramp);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte ApplySelectionDetour(IntPtr self, ushort songId, byte difficulty, int transition, IntPtr methodInfo)
        {
#if DEBUG
            ApplyCalls++;
            SelectionRestoreProbe.Applied(self, $"apply before transition={transition}", songId, difficulty);
#endif
            bool shadowed = false;
            if (!Faulted)
            {
                try
                {
                    bool changed = Selection.Applying(self, songId, difficulty);
                    SongCatalog.ShowIllustrator(songId, difficulty);
                    shadowed = Selection.ShadowUnlessSongChanged(self, songId, changed);
#if DEBUG
                    if (shadowed) ApplyReloaded++;
#endif
                }
                catch (Exception e)
                {
                    Fault(Hook.SongSelectApply, e);
                }
            }

            byte applied = _applyTramp(self, songId, difficulty, transition, methodInfo);

            if (shadowed) Selection.Unshadow(self, songId);
#if DEBUG
            SelectionRestoreProbe.Applied(self, $"apply after result={applied}", songId, difficulty);
#endif
            return applied;
        }

        private static bool InstallDifficultyState()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.SaveDifficultyState);
            IntPtr ids = GameSchema.CodeOf(GameSchema.SaveFillUnlockedIds);
            IntPtr songs = GameSchema.CodeOf(GameSchema.SaveFillUnlockedSongs);
            if (target == IntPtr.Zero || ids == IntPtr.Zero || songs == IntPtr.Zero || !GameSchema.DiffStatesResolved)
                return false;

            bool ok = Attach(Hook.DifficultyState, target,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, byte, IntPtr, byte>)&DifficultyDetour,
                             out _state, out _stateTramp)
                    & Attach(Hook.UnlockedIds, ids,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&FillUnlockedIdsDetour,
                             out _unlockedIds, out _unlockedIdsTramp)
                    & Attach(Hook.UnlockedSongs, songs,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&FillUnlockedSongsDetour,
                             out _unlockedSongs, out _unlockedSongsTramp);

            IntPtr lockReason = GameSchema.CodeOf(GameSchema.SaveDifficultyLockReason);
            if (lockReason != IntPtr.Zero)
                ok &= Attach(Hook.DifficultyLockReason, lockReason,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, byte, IntPtr, byte>)&DifficultyLockReasonDetour,
                             out _lockReason, out _lockReasonTramp);

            return ok;
        }

        private static void DetachDifficultyState()
        {
            Detach(ref _lockReason, ref _lockReasonTramp);
            Detach(ref _unlockedSongs, ref _unlockedSongsTramp);
            Detach(ref _unlockedIds, ref _unlockedIdsTramp);
            Detach(ref _state, ref _stateTramp);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void FillUnlockedIdsDetour(IntPtr self, IntPtr target, IntPtr methodInfo)
        {
            _unlockedListingDepth++;
            try { _unlockedIdsTramp(self, target, methodInfo); }
            finally { _unlockedListingDepth--; }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void FillUnlockedSongsDetour(IntPtr self, IntPtr target, IntPtr methodInfo)
        {
            _unlockedListingDepth++;
            try { _unlockedSongsTramp(self, target, methodInfo); }
            finally { _unlockedListingDepth--; }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte DifficultyDetour(IntPtr save, IntPtr access, IntPtr songInfo, byte difficulty,
                                             byte flags, IntPtr methodInfo)
        {
#if DEBUG
            DifficultyAsked++;
#endif
            if (!Faulted)
            {
                try
                {
                    if (Ours(songInfo, difficulty, out ChartInfo info, out int index))
                    {
#if DEBUG
                        DifficultyOurs++;
#endif
                        return _unlockedListingDepth > 0 || !info.NoChart[index]
                            ? GameSchema.DiffStateUnlocked
                            : GameSchema.DiffStateUnavailable;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.DifficultyState, e);
                }
            }

            return _stateTramp(save, access, songInfo, difficulty, flags, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte DifficultyLockReasonDetour(IntPtr save, IntPtr access, IntPtr songInfo, byte difficulty,
                                                       byte flags, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (Ours(songInfo, difficulty, out _, out _))
                        return 0;
                }
                catch (Exception e)
                {
                    Fault(Hook.DifficultyLockReason, e);
                }
            }

            return _lockReasonTramp(save, access, songInfo, difficulty, flags, methodInfo);
        }

        private static bool Ours(IntPtr songInfo, byte difficulty, out ChartInfo info, out int index)
        {
            info = null;
            index = -1;

            if (!Offsets.Ready || !Memory.LooksLikeObject(songInfo)) return false;
            if (!SongCatalog.ById.TryGetValue(Memory.U16(songInfo + Offsets.Song.Id), out info)) return false;

            index = SongCatalog.DifficultyIndexOf(difficulty);
            return index >= 0;
        }
    }
}
