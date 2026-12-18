using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate ushort CurrentPackFn(IntPtr self, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SelectPackFn(IntPtr self, ushort pack, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate ushort SavedSongFn(IntPtr self, ushort pack, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SaveSongFn(IntPtr self, ushort pack, ushort song, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SlotFn(IntPtr formatter, IntPtr stream, IntPtr value, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SaveRequestFn(IntPtr self, IntPtr callback, IntPtr methodInfo);

        private static NativeHook<CurrentPackFn> _currentPack;
        private static CurrentPackFn _currentPackTramp;
        private static NativeHook<SelectPackFn> _selectPack;
        private static SelectPackFn _selectPackTramp;
        private static NativeHook<SavedSongFn> _savedSong;
        private static SavedSongFn _savedSongTramp;
        private static NativeHook<SaveSongFn> _saveSong;
        private static SaveSongFn _saveSongTramp;
        private static NativeHook<SlotFn> _slotWrite;
        private static SlotFn _slotWriteTramp;
        private static NativeHook<SlotFn> _slotRead;
        private static SlotFn _slotReadTramp;
        private static NativeHook<SaveRequestFn> _saveRequest;
        private static SaveRequestFn _saveRequestTramp;

        private const string PositionsUnavailable =
            "the song select's position methods are not in this build; the custom packs and songs will not be remembered";

        private static bool InstallPositions()
        {
            GameSchema.EnsureInitialized();

            IntPtr current = GameSchema.CodeOf(GameSchema.SaveReadLastPack);
            IntPtr select = GameSchema.CodeOf(GameSchema.SaveWriteLastPack);
            IntPtr saved = GameSchema.CodeOf(GameSchema.SaveReadPackSong);
            IntPtr save = GameSchema.CodeOf(GameSchema.SaveWritePackSong);
            if (current == IntPtr.Zero || select == IntPtr.Zero || saved == IntPtr.Zero || save == IntPtr.Zero)
            {
                Diagnostics.Error(PositionsUnavailable);
                return false;
            }

            return Attach(Hook.CurrentPack, current,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, ushort>)&CurrentPackDetour,
                          out _currentPack, out _currentPackTramp)
                 & Attach(Hook.SelectPack, select,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ushort, IntPtr, void>)&SelectPackDetour,
                          out _selectPack, out _selectPackTramp)
                 & Attach(Hook.SavedSong, saved,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ushort, IntPtr, ushort>)&SavedSongDetour,
                          out _savedSong, out _savedSongTramp)
                 & Attach(Hook.SaveSong, save,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ushort, ushort, IntPtr, void>)&SaveSongDetour,
                          out _saveSong, out _saveSongTramp);
        }

        internal static bool InstallSaveFollow()
        {
            if (_saveRequest != null) return true;

            IntPtr formatterClass = SlotFormatterClass();
            IntPtr writeCode = GameSchema.CodeOf(MethodResolver.MethodOn(formatterClass, "Serialize", 2));
            IntPtr readCode = GameSchema.CodeOf(MethodResolver.MethodOn(formatterClass, "Deserialize", 2));
            IntPtr request = GameSchema.CodeOf(GameSchema.SaveRequest);
            if (writeCode == IntPtr.Zero || readCode == IntPtr.Zero || request == IntPtr.Zero) return false;

            return Attach(Hook.SlotWrite, writeCode,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&SlotWriteDetour,
                          out _slotWrite, out _slotWriteTramp)
                 & Attach(Hook.SlotRead, readCode,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&SlotReadDetour,
                          out _slotRead, out _slotReadTramp)
                 & Attach(Hook.SaveRequest, request,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&SaveRequestDetour,
                          out _saveRequest, out _saveRequestTramp);
        }

        private static IntPtr SlotFormatterClass()
        {
            IntPtr stateClass = GameSchema.GeneralSaveStateClass;
            IntPtr field = stateClass == IntPtr.Zero
                ? IntPtr.Zero
                : IL2CPP.il2cpp_class_get_field_from_name(stateClass, "PackIdToSelectedSongId");
            IntPtr slotClass = field == IntPtr.Zero
                ? IntPtr.Zero
                : IL2CPP.il2cpp_class_from_type(IL2CPP.il2cpp_field_get_type(field));

            IntPtr formatter = Positions.FormatterOf(slotClass);
            return formatter == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_object_get_class(formatter);
        }

        private static void DetachPositions()
        {
            Detach(ref _saveRequest, ref _saveRequestTramp);
            Detach(ref _slotRead, ref _slotReadTramp);
            Detach(ref _slotWrite, ref _slotWriteTramp);
            Detach(ref _saveSong, ref _saveSongTramp);
            Detach(ref _savedSong, ref _savedSongTramp);
            Detach(ref _selectPack, ref _selectPackTramp);
            Detach(ref _currentPack, ref _currentPackTramp);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static ushort CurrentPackDetour(IntPtr self, IntPtr methodInfo)
        {
            if (!Faulted && Positions.Ready)
            {
                try
                {
                    if (Positions.LastPack(out ushort last)) return last;
                }
                catch (Exception e)
                {
                    Fault(Hook.CurrentPack, e);
                }
            }

            return _currentPackTramp(self, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void SelectPackDetour(IntPtr self, ushort pack, IntPtr methodInfo)
        {
            bool ours = false;
            if (!Faulted && Positions.Ready)
            {
                try { ours = Positions.SelectPack(pack); }
                catch (Exception e) { Fault(Hook.SelectPack, e); }
            }

            if (!ours) _selectPackTramp(self, pack, methodInfo);
#if DEBUG
            SelectionRestoreProbe.PackSet(pack);
#endif
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static ushort SavedSongDetour(IntPtr self, ushort pack, IntPtr methodInfo)
        {
            ushort song = 0;
            bool ours = false;
            if (!Faulted && Positions.Ready)
            {
                try { ours = Positions.SavedSong(pack, GameSchema.InvalidSongId, out song); }
                catch (Exception e) { Fault(Hook.SavedSong, e); }
            }

            if (!ours) song = _savedSongTramp(self, pack, methodInfo);
#if DEBUG
            SelectionRestoreProbe.SongRead(pack, song);
#endif
            return song;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void SaveSongDetour(IntPtr self, ushort pack, ushort song, IntPtr methodInfo)
        {
            bool ours = false;
            if (!Faulted && Positions.Ready)
            {
                try { ours = Positions.SaveSong(pack, song); }
                catch (Exception e) { Fault(Hook.SaveSong, e); }
            }

            if (!ours) _saveSongTramp(self, pack, song, methodInfo);
#if DEBUG
            SelectionRestoreProbe.SongWritten(pack, song);
#endif
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void SlotWriteDetour(IntPtr formatter, IntPtr writer, IntPtr value, IntPtr methodInfo)
        {
            if (Faulted || !Positions.Created || !CustomResults.Writing)
            {
                _slotWriteTramp(formatter, writer, value, methodInfo);
                return;
            }

            try { Positions.Write(writer); }
            catch (Exception e) { Fault(Hook.SlotWrite, e); }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void SlotReadDetour(IntPtr formatter, IntPtr reader, IntPtr value, IntPtr methodInfo)
        {
            if (Faulted || !Positions.Created || !CustomResults.Reading)
            {
                _slotReadTramp(formatter, reader, value, methodInfo);
                return;
            }

            try { Positions.Read(reader); }
            catch (Exception e) { Fault(Hook.SlotRead, e); }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void SaveRequestDetour(IntPtr self, IntPtr callback, IntPtr methodInfo)
        {
            _saveRequestTramp(self, callback, methodInfo);

            if (Faulted || !Positions.Ready) return;
            try
            {
                CustomResults.Save();
            }
            catch (Exception e)
            {
                Fault(Hook.SaveRequest, e);
            }
        }
    }
}
