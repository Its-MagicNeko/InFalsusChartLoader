using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Tracks the game's currently selected song and difficulty.</summary>
    internal static unsafe class Selection
    {
        private static int SongInfoCharts => Offsets.Song.Charts;

        private static IntPtr _payloadBuf;
        private static IntPtr _songSelectClass;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte> _getSavedDiffFn;
        private static IntPtr _getSavedDiffInfo;

        private static int _applied = -1;
#if DEBUG
        private static ushort _appliedSong;
        internal static int AppliedSong => _appliedSong;
        internal static int AppliedDifficulty => _applied;
#endif

        /// <summary>Reads the selected song record and difficulty index (0..3) from the static play payload.</summary>
        internal static bool TryRead(out IntPtr songInfo, out int difficulty)
        {
            songInfo = IntPtr.Zero;
            difficulty = -1;

            if (!Offsets.Ready) return false;

            IntPtr payload = ReadPayload();
            if (payload == IntPtr.Zero) return false;

            int index = IndexOf(Memory.U8(payload + GameSchema.PayloadDiffOffset));
            if (index < 0) return false;

            IntPtr song = payload + GameSchema.PayloadSongInfoOffset;
            if (!Memory.LooksLikeObject(Memory.Ptr(song + SongInfoCharts))) return false;

            songInfo = song;
            difficulty = index;
            return true;
        }

        /// <summary>Reads the selected song record from the static play payload without checking difficulty.</summary>
        internal static bool TryReadSong(out IntPtr songInfo)
        {
            songInfo = IntPtr.Zero;
            if (!Offsets.Ready) return false;

            IntPtr payload = ReadPayload();
            if (payload == IntPtr.Zero) return false;

            IntPtr song = payload + GameSchema.PayloadSongInfoOffset;
            if (Memory.U16(song + Offsets.Song.Id) == 0) return false;
            if (!Memory.LooksLikeObject(Memory.Ptr(song + SongInfoCharts))) return false;

            songInfo = song;
            return true;
        }

        internal static bool Applying(IntPtr scene, ushort songId, byte difficultyFlag)
        {
            if (IndexOf(difficultyFlag) < 0) return false;

            bool changed = ApplyingDifficulty(difficultyFlag);
#if DEBUG
            _appliedSong = songId;
#endif
            if (Memory.LooksLikeObject(scene)) Hooks.SongSelect = scene;
            return changed;
        }

        internal static bool ApplyingDifficulty(byte difficultyFlag)
        {
            int index = IndexOf(difficultyFlag);
            if (index < 0) return false;

            bool changed = index != _applied;
            _applied = index;
            return changed;
        }

        private static ushort Shadow(ushort songId) => (ushort)(songId ^ GameSchema.InvalidSongId);

        internal static bool ShadowUnlessSongChanged(IntPtr scene, ushort songId, bool difficultyChanged) =>
            difficultyChanged && ForcePictureReload(scene, songId);

        internal static bool ForcePictureReload(IntPtr scene, ushort songId)
        {
            GameSchema.EnsureInitialized();
            int field = GameSchema.SongSelectSongIdOffset;
            if (!Memory.LooksLikeObject(scene) || field < 0) return false;
            if (Memory.U16(scene + field) != songId) return false;

            Memory.WriteU16(scene + field, Shadow(songId));
            return true;
        }

        internal static void Unshadow(IntPtr scene, ushort songId)
        {
            int field = GameSchema.SongSelectSongIdOffset;
            if (!Memory.LooksLikeObject(scene) || field < 0) return;
            if (Memory.U16(scene + field) != Shadow(songId)) return;

            Memory.WriteU16(scene + field, songId);
        }

        /// <summary>Current selected difficulty index (0..3), or -1.</summary>
        internal static int Difficulty()
        {
            if (_applied >= 0) return _applied;

            int saved = FromSave();
            if (saved >= 0) return saved;

            if (TryRead(out _, out int difficulty)) return difficulty;

            return FromScene();
        }

        /// <summary>Live save manager singleton, or zero.</summary>
        internal static IntPtr Save()
        {
            GameSchema.EnsureInitialized();
            IntPtr save = RuntimeOffsets.ReadStaticPtr(GameSchema.SaveInstanceField);
            return Memory.LooksLikeObject(save) ? save : IntPtr.Zero;
        }

        /// <summary>Releases unmanaged payload scratch buffer on mod shutdown.</summary>
        internal static void Shutdown()
        {
            if (_payloadBuf != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_payloadBuf);
                _payloadBuf = IntPtr.Zero;
            }
        }

        private static int FromSave()
        {
            IntPtr save = Save();
            if (save == IntPtr.Zero) return -1;

            if (_getSavedDiffFn == null)
            {
                _getSavedDiffInfo = GameSchema.SaveGetSelectedDifficulty;
                IntPtr code = GameSchema.CodeOf(_getSavedDiffInfo);
                if (code == IntPtr.Zero) return -1;
                _getSavedDiffFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)code;
            }

            return IndexOf(_getSavedDiffFn(save, _getSavedDiffInfo));
        }

        private static int FromScene()
        {
            IntPtr scene = Hooks.SongSelect;
            if (!Memory.LooksLikeObject(scene)) return -1;

            if (_songSelectClass == IntPtr.Zero)
                _songSelectClass = FieldResolver.ClassPointer("SongSelectScene");
            if (_songSelectClass == IntPtr.Zero || Memory.Ptr(scene) != _songSelectClass) return -1;

            int diffField = GameSchema.SongSelectDiffOffset;
            return diffField >= 0 ? IndexOf(Memory.U8(scene + diffField)) : -1;
        }

        private static IntPtr ReadPayload()
        {
            GameSchema.EnsureInitialized();
            if (GameSchema.SongSelectPayloadField == IntPtr.Zero ||
                GameSchema.PayloadSongInfoOffset < 0 ||
                GameSchema.PayloadDiffOffset < 0)
                return IntPtr.Zero;

            if (_payloadBuf == IntPtr.Zero)
            {
                int size = RuntimeOffsets.ValueSize(GameSchema.PayloadClass);
                if (size <= 0) return IntPtr.Zero;
                _payloadBuf = Marshal.AllocHGlobal(size);
            }

            RuntimeOffsets.ReadStaticBytes(GameSchema.SongSelectPayloadField, (void*)_payloadBuf);
            return _payloadBuf;
        }

        private static int IndexOf(byte flag) => SongCatalog.DifficultyIndexOf(flag);
    }
}
