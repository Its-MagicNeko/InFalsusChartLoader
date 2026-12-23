using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Tracks live SongSelectScene and releases retired resources on scene switches.</summary>
    internal static unsafe partial class Hooks
    {
        internal static IntPtr SongSelect;

#if DEBUG
        internal static long PlayGateCalls, PlayGateYes;
        internal static long SceneSwitchCalls;
        internal static int SceneSwitchLastState = int.MinValue;
        internal static IntPtr SceneSwitchWait;
        internal static string SceneSwitchWaitName;
#endif

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte PlayGateFn(IntPtr self, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte MoveNextFn(IntPtr self, IntPtr methodInfo);

        private static NativeHook<PlayGateFn> _gate;
        private static PlayGateFn _gateTramp;
        private static NativeHook<MoveNextFn> _moveNext;
        private static MoveNextFn _moveNextTramp;
        private static bool _releaseReported;

        private static bool InstallPlayGate()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.SongSelectPlayGate);
            if (target == IntPtr.Zero) return false;

            return Attach(Hook.PlayGate, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&PlayGateDetour,
                          out _gate, out _gateTramp);
        }

        private static void DetachPlayGate() => Detach(ref _gate, ref _gateTramp);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte PlayGateDetour(IntPtr self, IntPtr methodInfo)
        {
            byte answer = _gateTramp(self, methodInfo);
#if DEBUG
            PlayGateCalls++;
            if (answer != 0) PlayGateYes++;
#endif
            if (Memory.LooksLikeObject(self)) SongSelect = self;
            return answer;
        }

        private static bool InstallSceneSwitch()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.CoreSceneLoadMoveNext);
            if (target == IntPtr.Zero) return false;

            return Attach(Hook.SceneSwitch, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&MoveNextDetour,
                          out _moveNext, out _moveNextTramp);
        }

        private static void DetachSceneSwitch() => Detach(ref _moveNext, ref _moveNextTramp);

        private static void ReleaseFailed(Exception e)
        {
            if (_releaseReported) return;
            _releaseReported = true;
            Diagnostics.Error("retired resources could not be cleared after scene switch: " + Diagnostics.Describe(e));
        }

#if DEBUG
        private static string ClassNameOf(IntPtr instance)
        {
            try
            {
                IntPtr klass = IL2CPP.il2cpp_object_get_class(instance);
                return klass == IntPtr.Zero ? null : IL2CPP.il2cpp_class_get_name_(klass);
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static string WaitProgress()
        {
            if (SceneSwitchWait == IntPtr.Zero) return null;
            int doneOffset = GameSchema.ResolveWaitBoolOffset(SceneSwitchWait);
            if (doneOffset < 0) return SceneSwitchWaitName;
            return $"{SceneSwitchWaitName}/+0x{doneOffset:X}={Memory.U8(SceneSwitchWait + doneOffset)}";
        }
#endif

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte MoveNextDetour(IntPtr self, IntPtr methodInfo)
        {
            byte more = _moveNextTramp(self, methodInfo);
#if DEBUG
            SceneSwitchCalls++;
#endif
            if (more == 0)
            {
                try { AudioCatalog.ReleaseRetired(); }
                catch (Exception e) { ReleaseFailed(e); }
                try { PackVisuals.ReleaseRetired(); }
                catch (Exception e) { ReleaseFailed(e); }
                try { SongCatalog.ReleaseRetired(); }
                catch (Exception e) { ReleaseFailed(e); }
                try { ShaderD3D11.ReleaseRetired(); }
                catch (Exception e) { ReleaseFailed(e); }
            }

#if DEBUG
            if (!Memory.LooksLikeObject(self)) return more;

            int stateOff = GameSchema.CoroutineStateOffset;
            int currOff = GameSchema.CoroutineCurrentOffset;
            if (stateOff >= 0)
            {
                int state = Memory.I32(self + stateOff);
                if (state != SceneSwitchLastState)
                {
                    SceneSwitchLastState = state;
                    Diagnostics.Info($"scene switch: state {state}{(more == 0 ? " (finished)" : "")}");
                }
            }

            if (currOff >= 0)
            {
                IntPtr current = more == 0 ? IntPtr.Zero : Memory.Ptr(self + currOff);
                if (current == IntPtr.Zero)
                {
                    SceneSwitchWait = IntPtr.Zero;
                    SceneSwitchWaitName = null;
                }
                else if (current != SceneSwitchWait)
                {
                    SceneSwitchWait = current;
                    SceneSwitchWaitName = ClassNameOf(current);
                }
            }
#endif
            return more;
        }
    }
}
