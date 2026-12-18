using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void UnlockFillFn(IntPtr self, IntPtr before, IntPtr after, IntPtr methodInfo);

        private static NativeHook<UnlockFillFn> _unlockFill;
        private static UnlockFillFn _unlockFillTramp;
        private static int _unlockSelfOffset = Offsets.Unresolved;
        private static IntPtr _getGameObjectMethod;
        private static IntPtr _setActiveMethod;

#if DEBUG
        internal static long UnlockFills, UnlockHidden;
#endif

        private static bool InstallResultsUnlock()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.UnlockSetupMethod);
            _unlockSelfOffset = FieldResolver.Field("DifficultyUnlockContainer", "self");
            if (target == IntPtr.Zero || _unlockSelfOffset < 0)
            {
                Diagnostics.Error("the results screen's unlock progress will keep showing for custom songs");
                return false;
            }

            return Attach(Hook.ResultsUnlock, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&UnlockFillDetour,
                          out _unlockFill, out _unlockFillTramp);
        }

        private static void DetachResultsUnlock() => Detach(ref _unlockFill, ref _unlockFillTramp);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void UnlockFillDetour(IntPtr self, IntPtr before, IntPtr after, IntPtr methodInfo)
        {
#if DEBUG
            UnlockFills++;
#endif
            if (!Faulted)
            {
                try
                {
                    if (Selection.TryReadSong(out IntPtr playing) && CustomResults.IsOurs(playing))
                    {
#if DEBUG
                        UnlockHidden++;
#endif
                        HideUnlockContainer(self);
                        return;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.ResultsUnlock, e);
                }
            }

            _unlockFillTramp(self, before, after, methodInfo);
        }

        private static void HideUnlockContainer(IntPtr container)
        {
            IntPtr c2d = Memory.Ptr(container + _unlockSelfOffset);
            if (!Memory.LooksLikeObject(c2d)) return;

            if (_getGameObjectMethod == IntPtr.Zero)
                _getGameObjectMethod = MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(c2d), "get_gameObject", 0);
            if (_getGameObjectMethod == IntPtr.Zero) return;

            IntPtr raised = IntPtr.Zero;
            IntPtr go = IL2CPP.il2cpp_runtime_invoke(_getGameObjectMethod, c2d, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(go)) return;

            if (_setActiveMethod == IntPtr.Zero)
                _setActiveMethod = MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(go), "SetActive", 1);
            if (_setActiveMethod == IntPtr.Zero) return;

            byte active = 0;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&active);
            IL2CPP.il2cpp_runtime_invoke(_setActiveMethod, go, (void**)args, ref raised);
        }
    }
}
