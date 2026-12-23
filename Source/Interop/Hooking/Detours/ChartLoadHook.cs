using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ChartLoadFn(IntPtr result, IntPtr name, IntPtr methodInfo);

        private static NativeHook<ChartLoadFn> _chartLoad;
        private static ChartLoadFn _chartLoadTramp;

        private static bool InstallChartLoad()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.ChartLoadMethod);
            return target != IntPtr.Zero &&
                   Attach(Hook.ChartLoader, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr>)&ChartLoadDetour,
                          out _chartLoad, out _chartLoadTramp);
        }

        private static void DetachChartLoad() => Detach(ref _chartLoad, ref _chartLoadTramp);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr ChartLoadDetour(IntPtr result, IntPtr name, IntPtr methodInfo)
        {
#if DEBUG
            ChartLoadCalls++;
#endif

            if (!Faulted)
            {
                try
                {
                    if (ChartCatalog.TryServe(name, result))
                    {
#if DEBUG
                        ChartLoadServed++;
#endif
                        return result;
                    }
                    ShaderRuntime.ClearPending();
                }
                catch (Exception e)
                {
                    Fault(Hook.ChartLoader, e);
                }
            }

            return _chartLoadTramp(result, name, methodInfo);
        }
    }
}
