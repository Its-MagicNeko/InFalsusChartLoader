using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void AudioReadFn(IntPtr record, IntPtr unused);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte AudioNameFn(IntPtr self, IntPtr name, IntPtr index, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte AudioLengthFn(IntPtr self, int index, IntPtr length, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr AudioFileNameFn(IntPtr self, int index, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int AudioLengthFastFn(IntPtr self, int index, IntPtr methodInfo);

        private static NativeHook<AudioReadFn> _audioRead;
        private static AudioReadFn _audioReadTramp;
        private static NativeHook<AudioNameFn> _audioName;
        private static AudioNameFn _audioNameTramp;
        private static NativeHook<AudioLengthFn> _audioLength;
        private static AudioLengthFn _audioLengthTramp;
        private static NativeHook<AudioFileNameFn> _audioFileName;
        private static AudioFileNameFn _audioFileNameTramp;
        private static NativeHook<AudioLengthFastFn> _audioLengthFast;
        private static AudioLengthFastFn _audioLengthFastTramp;

        private static bool InstallAudioLoad()
        {
            GameSchema.EnsureInitialized();

            IntPtr read = GameSchema.CodeOf(GameSchema.AsyncExecute);
            IntPtr name = GameSchema.CodeOf(GameSchema.StreamingGetId);
            IntPtr length = GameSchema.CodeOf(GameSchema.StreamingGetLength);
            IntPtr fileName = GameSchema.CodeOf(GameSchema.StreamingGetFileName);
            IntPtr lengthFast = GameSchema.CodeOf(GameSchema.StreamingGetLengthFast);
            if (read == IntPtr.Zero || name == IntPtr.Zero || length == IntPtr.Zero ||
                fileName == IntPtr.Zero || lengthFast == IntPtr.Zero)
                return false;

            return Attach(Hook.AudioRead, read,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&AudioReadDetour,
                          out _audioRead, out _audioReadTramp)
                 & Attach(Hook.AudioName, name,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, byte>)&AudioNameDetour,
                          out _audioName, out _audioNameTramp)
                 & Attach(Hook.AudioLength, length,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr, byte>)&AudioLengthDetour,
                          out _audioLength, out _audioLengthTramp)
                 & Attach(Hook.AudioFileName, fileName,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr>)&AudioFileNameDetour,
                          out _audioFileName, out _audioFileNameTramp)
                 & Attach(Hook.AudioLengthFast, lengthFast,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, int>)&AudioLengthFastDetour,
                          out _audioLengthFast, out _audioLengthFastTramp);
        }

        private static void DetachAudioLoad()
        {
            Detach(ref _audioLengthFast, ref _audioLengthFastTramp);
            Detach(ref _audioFileName, ref _audioFileNameTramp);
            Detach(ref _audioLength, ref _audioLengthTramp);
            Detach(ref _audioName, ref _audioNameTramp);
            Detach(ref _audioRead, ref _audioReadTramp);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void AudioReadDetour(IntPtr record, IntPtr unused)
        {
#if DEBUG
            AudioReadCalls++;
#endif

            if (!Faulted)
            {
                try
                {
                    if (AudioCatalog.TryServe(record))
                    {
#if DEBUG
                        AudioReadServed++;
#endif
                        return;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.AudioRead, e);
                }
            }

            _audioReadTramp(record, unused);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte AudioNameDetour(IntPtr self, IntPtr name, IntPtr index, IntPtr methodInfo)
        {
#if DEBUG
            AudioNameCalls++;
#endif

            if (!Faulted)
            {
                try
                {
                    if (AudioCatalog.TryResolve(name, index))
                    {
#if DEBUG
                        AudioNameHits++;
#endif
                        return 1;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.AudioName, e);
                }
            }

            return _audioNameTramp(self, name, index, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte AudioLengthDetour(IntPtr self, int index, IntPtr length, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (AudioCatalog.TryLength(index, length))
                        return 1;
                }
                catch (Exception e)
                {
                    Fault(Hook.AudioLength, e);
                }
            }

            return _audioLengthTramp(self, index, length, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr AudioFileNameDetour(IntPtr self, int index, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (AudioCatalog.TryFileName(index, out IntPtr fileName))
                        return fileName;
                }
                catch (Exception e)
                {
                    Fault(Hook.AudioFileName, e);
                }
            }

            return _audioFileNameTramp(self, index, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static int AudioLengthFastDetour(IntPtr self, int index, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (AudioCatalog.TryLengthFast(index, out int length))
                        return length;
                }
                catch (Exception e)
                {
                    Fault(Hook.AudioLengthFast, e);
                }
            }

            return _audioLengthFastTramp(self, index, methodInfo);
        }
    }
}
