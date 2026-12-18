using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void HubRefreshFn(IntPtr self, IntPtr methodInfo);

        private static NativeHook<HubRefreshFn> _hubRefresh;
        private static HubRefreshFn _hubRefreshTramp;
        private static IntPtr _hubRefreshInfo;
        private static IntPtr _hub;

        private static bool InstallHub()
        {
            GameSchema.EnsureInitialized();
            IntPtr info = GameSchema.HubEnterMethod;
            IntPtr target = GameSchema.CodeOf(info);
            if (target == IntPtr.Zero) return false;

            _hubRefreshInfo = info;
            return Attach(Hook.HubRefresh, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&HubRefreshDetour,
                          out _hubRefresh, out _hubRefreshTramp);
        }

        private static void DetachHub()
        {
            Detach(ref _hubRefresh, ref _hubRefreshTramp);
            _hubRefreshInfo = IntPtr.Zero;
            _hub = IntPtr.Zero;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void HubRefreshDetour(IntPtr self, IntPtr methodInfo)
        {
            if (Memory.LooksLikeObject(self)) _hub = self;
            _hubRefreshTramp(self, methodInfo);
        }

        internal static void RefreshHub()
        {
            if (_hubRefreshInfo == IntPtr.Zero || !JacketFactory.IsAlive(_hub)) return;

            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(_hubRefreshInfo, _hub, null, ref raised);
            if (raised != IntPtr.Zero)
                Diagnostics.Error($"the hub's song counts could not be refreshed: {Raised.Text(raised)}");
        }
    }
}
