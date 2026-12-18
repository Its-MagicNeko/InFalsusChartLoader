using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PackListFn(IntPtr self, IntPtr methodInfo);

        private static NativeHook<PackListFn> _packListHook;
        private static PackListFn _packListTramp;

        private static bool InstallPackList()
        {
            GameSchema.EnsureInitialized();
            IntPtr info = GameSchema.PackSelectAwake;
            IntPtr target = GameSchema.CodeOf(info);
            if (target == IntPtr.Zero)
            {
                Diagnostics.Error(SongSelectRefresh.PackListUnavailable);
                return false;
            }

            bool ok = Attach(Hook.PackList, target,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&PackListDetour,
                             out _packListHook, out _packListTramp);
            PackScreenRebuild.Prepare();
            return ok;
        }

        private static void DetachPackList() => Detach(ref _packListHook, ref _packListTramp);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void PackListDetour(IntPtr self, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (!PackSetup.SyncSceneVisuals(self))
                    {
                        Diagnostics.Error("the scene's own visual rows could not be filled; the category layer was not built");
                        return;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.PackList, e);
                }
            }

            _packListTramp(self, methodInfo);

            if (!Faulted)
            {
                try
                {
                    PackScreenRebuild.SnapScrolls(self);
                }
                catch (Exception e)
                {
                    Fault(Hook.PackList, e);
                }
            }
        }
    }
}
