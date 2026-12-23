using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void MusicPauseFn(IntPtr self, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void MusicResumeFn(IntPtr self, float volume, double time, IntPtr methodInfo);

        private static NativeHook<MusicPauseFn> _musicPause;
        private static MusicPauseFn _musicPauseTramp;
        private static NativeHook<MusicResumeFn> _musicResume;
        private static MusicResumeFn _musicResumeTramp;

        private static bool InstallPause()
        {
            GameSchema.EnsureInitialized();
            IntPtr pause = GameSchema.CodeOf(GameSchema.MusicPauseMethod);
            IntPtr resume = GameSchema.CodeOf(GameSchema.MusicResumeMethod);
            if (pause == IntPtr.Zero || resume == IntPtr.Zero) return false;

            return Attach(Hook.MusicPause, pause,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&MusicPauseDetour,
                          out _musicPause, out _musicPauseTramp)
                 & Attach(Hook.MusicResume, resume,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, float, double, IntPtr, void>)&MusicResumeDetour,
                          out _musicResume, out _musicResumeTramp);
        }

        private static void DetachPause()
        {
            Detach(ref _musicResume, ref _musicResumeTramp);
            Detach(ref _musicPause, ref _musicPauseTramp);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void MusicPauseDetour(IntPtr self, IntPtr methodInfo)
        {
#if DEBUG
            MusicPauses++;
#endif
            _musicPauseTramp(self, methodInfo);

            if (!Faulted)
            {
                try
                {
                    VideoBackground.Hold();
                    ShaderRuntime.Hold();
                }
                catch (Exception e)
                {
                    Fault(Hook.MusicPause, e);
                }
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void MusicResumeDetour(IntPtr self, float volume, double time, IntPtr methodInfo)
        {
#if DEBUG
            MusicResumes++;
#endif
            _musicResumeTramp(self, volume, time, methodInfo);

            if (!Faulted)
            {
                try
                {
                    VideoBackground.Resume(atMusicReturn: true);
                }
                catch (Exception e)
                {
                    Fault(Hook.MusicResume, e);
                }
            }
        }
    }
}
