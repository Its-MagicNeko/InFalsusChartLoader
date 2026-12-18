using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        /// <summary>`GameScene._rk` — the game hands play over to the running chart.</summary>
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr RkFn(IntPtr self, IntPtr methodInfo);

        private static NativeHook<RkFn> _rk;
        private static RkFn _rkTramp;

        private static bool InstallChartStart()
        {
            IntPtr target = MethodResolver.ByName("GameScene", "_rk");
            return target != IntPtr.Zero &&
                   Attach(Hook.ChartStart, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&RkDetour,
                          out _rk, out _rkTramp);
        }

        private static void DetachChartStart() => Detach(ref _rk, ref _rkTramp);

        /// <summary>`GameScene.OnDestroy` — the run is over.</summary>
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void EndFn(IntPtr self, IntPtr methodInfo);

        private static NativeHook<EndFn> _end;
        private static EndFn _endTramp;

        private static bool InstallGameEnd()
        {
            IntPtr target = MethodResolver.ByRuntime("GameScene", "OnDestroy");
            return target != IntPtr.Zero &&
                   Attach(Hook.GameEnd, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&EndDetour,
                          out _end, out _endTramp);
        }

        private static void DetachGameEnd() => Detach(ref _end, ref _endTramp);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void EndDetour(IntPtr self, IntPtr methodInfo)
        {
            _endTramp(self, methodInfo);

            try
            {
                VideoBackground.Stop();
            }
            catch (Exception e)
            {
                Fault(Hook.GameEnd, e);
            }

            Playing = false;
        }

        private static IntPtr _gameSceneClass;
        private static int _gameSceneField = Offsets.Unresolved;

        /// <summary>Whether the game still has a live <c>GameScene</c> singleton.</summary>
        internal static bool GameSceneAlive()
        {
            if (_gameSceneClass == IntPtr.Zero) _gameSceneClass = FieldResolver.ClassPointer("GameScene");
            if (_gameSceneClass == IntPtr.Zero) return true;

            if (_gameSceneField == Offsets.Unresolved)
            {
                _gameSceneField = FieldResolver.Lookup("GameScene", "_xn");
                if (_gameSceneField < 0) _gameSceneField = -2;
            }
            if (_gameSceneField < 0) return true;

            IntPtr statics = FieldResolver.Statics(_gameSceneClass);
            if (statics == IntPtr.Zero) return true;

            return JacketFactory.IsAlive(Memory.Ptr(statics + _gameSceneField));
        }

        /// <summary>Starts this mod's background clip with the chart.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr RkDetour(IntPtr self, IntPtr methodInfo)
        {
#if DEBUG
            ChartStarts++;
#endif
            Playing = true;
            SongSelect = IntPtr.Zero;

            if (!Faulted)
            {
                try
                {
                    VideoBackground.Restart();
                }
                catch (Exception e)
                {
                    Fault(Hook.ChartStart, e);
                }
            }

            return _rkTramp(self, methodInfo);
        }
    }
}
