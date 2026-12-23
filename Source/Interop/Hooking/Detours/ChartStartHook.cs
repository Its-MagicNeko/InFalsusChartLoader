using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ChartStartFn(IntPtr self, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void GameEndFn(IntPtr self, IntPtr methodInfo);

        private static NativeHook<ChartStartFn> _chartStart;
        private static ChartStartFn _chartStartTramp;
        private static NativeHook<GameEndFn> _gameEnd;
        private static GameEndFn _gameEndTramp;

        private static bool InstallChartStart()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.GameSceneStartChart);
            return target != IntPtr.Zero &&
                   Attach(Hook.ChartStart, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&ChartStartDetour,
                          out _chartStart, out _chartStartTramp);
        }

        private static void DetachChartStart() => Detach(ref _chartStart, ref _chartStartTramp);

        private static bool InstallGameEnd()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.GameSceneOnDestroy);
            return target != IntPtr.Zero &&
                   Attach(Hook.GameEnd, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&GameEndDetour,
                          out _gameEnd, out _gameEndTramp);
        }

        private static void DetachGameEnd() => Detach(ref _gameEnd, ref _gameEndTramp);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void GameEndDetour(IntPtr self, IntPtr methodInfo)
        {
            _gameEndTramp(self, methodInfo);

            try
            {
                ShaderRuntime.OnGameSceneDestroy(self);
                VideoBackground.Stop();
                ReleaseBackgroundClone();
            }
            catch (Exception e)
            {
                Fault(Hook.GameEnd, e);
            }

            Playing = false;
        }

        /// <summary>Whether the game still has a live GameScene singleton.</summary>
        internal static bool GameSceneAlive()
        {
            GameSchema.EnsureInitialized();
            if (GameSchema.GameSceneInstanceField == IntPtr.Zero) return true;
            return JacketFactory.IsAlive(RuntimeOffsets.ReadStaticPtr(GameSchema.GameSceneInstanceField));
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr ChartStartDetour(IntPtr self, IntPtr methodInfo)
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
                    ShaderRuntime.Activate(self);
                    VideoBackground.Restart();
                }
                catch (Exception e)
                {
                    Fault(Hook.ChartStart, e);
                }
            }

            return _chartStartTramp(self, methodInfo);
        }
    }
}
