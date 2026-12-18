using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr SongJacketFn(IntPtr songData, IntPtr songInfo, byte large, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ChartJacketFn(IntPtr songData, IntPtr chartInfo, byte large, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ReleaserLoadReleasingFn(IntPtr owner, IntPtr* releaser, IntPtr reference,
                                                        byte forceReload, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ReleaserLoadBlockingFn(IntPtr owner, IntPtr reference, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr GameplayBackgroundFn(IntPtr backgrounds, int background, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void AtlasBeginLoadFn(IntPtr atlas, IntPtr assetRef, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte AtlasTryResolveFn(IntPtr atlas, IntPtr assetRef, byte block,
                                                uint* handle, float* uv, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr AtlasGetTextureFn(IntPtr atlas, uint handle, IntPtr methodInfo);

        private static NativeHook<SongJacketFn> _matBySong;
        private static SongJacketFn _matBySongTramp;
        private static NativeHook<ChartJacketFn> _matByChart;
        private static ChartJacketFn _matByChartTramp;
        private static NativeHook<SongJacketFn> _texBySong;
        private static SongJacketFn _texBySongTramp;
        private static NativeHook<ChartJacketFn> _texByChart;
        private static ChartJacketFn _texByChartTramp;
        private static NativeHook<ReleaserLoadReleasingFn> _loadReleasing;
        private static ReleaserLoadReleasingFn _loadReleasingTramp;
        private static NativeHook<ReleaserLoadBlockingFn> _loadBlocking;
        private static ReleaserLoadBlockingFn _loadBlockingTramp;
        private static NativeHook<GameplayBackgroundFn> _background;
        private static GameplayBackgroundFn _backgroundTramp;
        private static NativeHook<AtlasBeginLoadFn> _atlasBeginLoad;
        private static AtlasBeginLoadFn _atlasBeginLoadTramp;
        private static NativeHook<AtlasTryResolveFn> _atlasTryResolve;
        private static AtlasTryResolveFn _atlasTryResolveTramp;
        private static NativeHook<AtlasGetTextureFn> _atlasGetTexture;
        private static AtlasGetTextureFn _atlasGetTextureTramp;

        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> _releaserReleaseFn;
        private static IntPtr _releaserReleaseMethod;
        private static IntPtr _lastBgClone;
        private static bool _backgroundCloneFailed;

        private static bool InstallJacket()
        {
            GameSchema.EnsureInitialized();

            IntPtr matBySong = GameSchema.CodeOf(GameSchema.SongDataMatBySong);
            if (matBySong == IntPtr.Zero) return false;

            bool ok = Attach(Hook.JacketReference, matBySong,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr>)&MatBySongDetour,
                             out _matBySong, out _matBySongTramp);

            IntPtr loadRel = MethodResolver.CodeOf(GameSchema.ReleaserClass, GameSchema.ReleaserLoadReleasing, "Releaser.LoadReleasing");
            if (loadRel != IntPtr.Zero)
                ok &= Attach(Hook.JacketMaterial, loadRel,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr*, IntPtr, byte, IntPtr, IntPtr>)&LoadReleasingDetour,
                             out _loadReleasing, out _loadReleasingTramp);
            else
                ok = false;

            _releaserReleaseMethod = GameSchema.ReleaserRelease;
            _releaserReleaseFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)GameSchema.CodeOf(_releaserReleaseMethod);

            IntPtr matByChart = GameSchema.CodeOf(GameSchema.SongDataMatByChart);
            if (matByChart != IntPtr.Zero)
                ok &= Attach(Hook.ChartReference, matByChart,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr>)&MatByChartDetour,
                             out _matByChart, out _matByChartTramp);
            else
                ok = false;

            IntPtr loadBlk = MethodResolver.CodeOf(GameSchema.ReleaserClass, GameSchema.ReleaserLoadBlocking, "Releaser.LoadBlocking");
            if (loadBlk != IntPtr.Zero)
                ok &= Attach(Hook.ChartMaterial, loadBlk,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr>)&LoadBlockingDetour,
                             out _loadBlocking, out _loadBlockingTramp);
            else
                ok = false;

            IntPtr bg = GameSchema.CodeOf(GameSchema.GameplayBackgroundGet);
            if (bg != IntPtr.Zero)
                ok &= Attach(Hook.Background, bg,
                             (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr>)&BackgroundDetour,
                             out _background, out _backgroundTramp);
            else
                ok = false;

            return ok & InstallTextureAndAtlas();
        }

        private static bool InstallTextureAndAtlas()
        {
            IntPtr texByChart = GameSchema.CodeOf(GameSchema.SongDataTexByChart);
            IntPtr texBySong = GameSchema.CodeOf(GameSchema.SongDataTexBySong);
            IntPtr beginLoad = GameSchema.CodeOf(GameSchema.AtlasBeginLoad);
            IntPtr tryResolve = GameSchema.CodeOf(GameSchema.AtlasTryResolve);
            IntPtr getTex = GameSchema.CodeOf(GameSchema.AtlasGetTexture);

            if (texByChart == IntPtr.Zero && texBySong == IntPtr.Zero &&
                beginLoad == IntPtr.Zero && tryResolve == IntPtr.Zero && getTex == IntPtr.Zero)
                return true;

            if (texByChart == IntPtr.Zero || texBySong == IntPtr.Zero ||
                beginLoad == IntPtr.Zero || tryResolve == IntPtr.Zero || getTex == IntPtr.Zero)
                return false;

            return Attach(Hook.TexByChart, texByChart,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr>)&TexByChartDetour,
                          out _texByChart, out _texByChartTramp)
                 & Attach(Hook.TexBySong, texBySong,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr>)&TexBySongDetour,
                          out _texBySong, out _texBySongTramp)
                 & Attach(Hook.AtlasBeginLoad, beginLoad,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&AtlasBeginLoadDetour,
                          out _atlasBeginLoad, out _atlasBeginLoadTramp)
                 & Attach(Hook.AtlasTryResolve, tryResolve,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, uint*, float*, IntPtr, byte>)&AtlasTryResolveDetour,
                          out _atlasTryResolve, out _atlasTryResolveTramp)
                 & Attach(Hook.AtlasGetTexture, getTex,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, uint, IntPtr, IntPtr>)&AtlasGetTextureDetour,
                          out _atlasGetTexture, out _atlasGetTextureTramp);
        }

        private static void DetachJacket()
        {
            ReleaseBackgroundClone();
            Detach(ref _atlasGetTexture, ref _atlasGetTextureTramp);
            Detach(ref _atlasTryResolve, ref _atlasTryResolveTramp);
            Detach(ref _atlasBeginLoad, ref _atlasBeginLoadTramp);
            Detach(ref _texBySong, ref _texBySongTramp);
            Detach(ref _texByChart, ref _texByChartTramp);
            Detach(ref _background, ref _backgroundTramp);
            Detach(ref _loadBlocking, ref _loadBlockingTramp);
            Detach(ref _matByChart, ref _matByChartTramp);
            Detach(ref _loadReleasing, ref _loadReleasingTramp);
            Detach(ref _matBySong, ref _matBySongTramp);
            _releaserReleaseFn = null;
        }

        internal static void ReleaseBackgroundClone()
        {
            if (_lastBgClone == IntPtr.Zero) return;
            IntPtr clone = _lastBgClone;
            _lastBgClone = IntPtr.Zero;
            if (!VideoBackground.Owns(clone))
                JacketFactory.ReleaseMaterial(clone);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr MatBySongDetour(IntPtr songData, IntPtr songInfo, byte large, IntPtr methodInfo)
        {
            IntPtr fallback = _matBySongTramp(songData, songInfo, large, methodInfo);
#if DEBUG
            SongJacketCalls++;
#endif
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.Find(songInfo, out IntPtr material))
                    {
                        IntPtr sentinel = JacketCatalog.MaterialSentinel(fallback, material);
                        if (sentinel != IntPtr.Zero)
                        {
#if DEBUG
                            SongJacketMatched++;
#endif
                            return sentinel;
                        }
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.JacketReference, e);
                }
            }

            return fallback;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr MatByChartDetour(IntPtr songData, IntPtr chartInfo, byte large, IntPtr methodInfo)
        {
            IntPtr fallback = _matByChartTramp(songData, chartInfo, large, methodInfo);
#if DEBUG
            ChartJacketCalls++;
#endif
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.FindByChart(chartInfo, out IntPtr material))
                    {
                        IntPtr sentinel = JacketCatalog.MaterialSentinel(fallback, material);
                        if (sentinel != IntPtr.Zero)
                        {
#if DEBUG
                            ChartJacketMatched++;
#endif
                            return sentinel;
                        }
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.ChartReference, e);
                }
            }

            return fallback;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr TexBySongDetour(IntPtr songData, IntPtr songInfo, byte large, IntPtr methodInfo)
        {
            IntPtr fallback = _texBySongTramp(songData, songInfo, large, methodInfo);
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.Find(songInfo, out IntPtr material))
                    {
                        IntPtr sentinel = JacketCatalog.TextureSentinel(fallback, material);
                        if (sentinel != IntPtr.Zero) return sentinel;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.TexBySong, e);
                }
            }
            return fallback;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr TexByChartDetour(IntPtr songData, IntPtr chartInfo, byte large, IntPtr methodInfo)
        {
            IntPtr fallback = _texByChartTramp(songData, chartInfo, large, methodInfo);
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.FindByChart(chartInfo, out IntPtr material))
                    {
                        IntPtr sentinel = JacketCatalog.TextureSentinel(fallback, material);
                        if (sentinel != IntPtr.Zero) return sentinel;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.TexByChart, e);
                }
            }
            return fallback;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr LoadReleasingDetour(IntPtr owner, IntPtr* releaser, IntPtr reference,
                                                  byte forceReload, IntPtr methodInfo)
        {
#if DEBUG
            ReleaserCalls++;
#endif
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.TryResolveMaterial(reference, out IntPtr material))
                    {
                        if (forceReload != 0 && releaser != null &&
                            Memory.LooksLikeObject(*releaser) && _releaserReleaseFn != null)
                            _releaserReleaseFn(*releaser, _releaserReleaseMethod);
#if DEBUG
                        ReleaserClaimed++;
#endif
                        return material;
                    }

                    if (JacketCatalog.TryResolveAtlasHandle(reference, out uint texHandle) &&
                        JacketCatalog.TryResolveAtlasTexture(texHandle, out IntPtr texture))
                    {
                        if (forceReload != 0 && releaser != null &&
                            Memory.LooksLikeObject(*releaser) && _releaserReleaseFn != null)
                            _releaserReleaseFn(*releaser, _releaserReleaseMethod);
#if DEBUG
                        ReleaserClaimed++;
#endif
                        return texture;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.JacketMaterial, e);
                }
            }

            return _loadReleasingTramp(owner, releaser, reference, forceReload, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr LoadBlockingDetour(IntPtr owner, IntPtr reference, IntPtr methodInfo)
        {
#if DEBUG
            BlockingCalls++;
#endif
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.TryResolveMaterial(reference, out IntPtr material))
                    {
#if DEBUG
                        BlockingClaimed++;
#endif
                        return material;
                    }

                    if (JacketCatalog.TryResolveAtlasHandle(reference, out uint texHandle) &&
                        JacketCatalog.TryResolveAtlasTexture(texHandle, out IntPtr texture))
                    {
#if DEBUG
                        BlockingClaimed++;
#endif
                        return texture;
                    }

                    if (JacketCatalog.TryResolveBackground(reference, out IntPtr gameRef, out IntPtr bgMat))
                    {
#if DEBUG
                        BlockingClaimed++;
#endif
                        return CloneBackground(owner, gameRef, bgMat, methodInfo);
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.ChartMaterial, e);
                }
            }

            return _loadBlockingTramp(owner, reference, methodInfo);
        }

        private static IntPtr CloneBackground(IntPtr owner, IntPtr gameRef, IntPtr ours, IntPtr methodInfo)
        {
            IntPtr game = _loadBlockingTramp(owner, gameRef, methodInfo);
            if (_backgroundCloneFailed) return game;

            string reason = null;
            if (!Memory.LooksLikeObject(game)) reason = "the game's own material did not load";
            IntPtr clone = reason == null ? BackgroundClone.Build(game, ours, out reason) : IntPtr.Zero;

            if (clone != IntPtr.Zero)
            {
                ReleaseBackgroundClone();
                if (!VideoBackground.Owns(clone)) _lastBgClone = clone;
                Diagnostics.Info("the background material is a clone of the game's own");
                return clone;
            }

            _backgroundCloneFailed = true;
            Diagnostics.Error($"the background material could not be cloned from the game's own: " +
                              $"{reason}; this mod's background substitution is off for this session");
            return game;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr BackgroundDetour(IntPtr backgrounds, int background, IntPtr methodInfo)
        {
            IntPtr fallback = _backgroundTramp(backgrounds, background, methodInfo);
#if DEBUG
            BackgroundCalls++;
#endif
            if (!Faulted)
            {
                try
                {
                    string why = null;
                    var entry = default(BackgroundCatalog.Entry);
                    bool matched = Selection.TryReadSong(out IntPtr song) &&
                                   BackgroundCatalog.Find(song, Selection.Difficulty(), out entry, out why);

                    if (matched)
                    {
                        IntPtr sentinel = JacketCatalog.BackgroundSentinel(fallback, entry.Material);
                        if (sentinel != IntPtr.Zero)
                        {
#if DEBUG
                            BackgroundMatched++;
#endif
                            return sentinel;
                        }
                    }
                    else
                    {
                        VideoBackground.Stop();
                        if (why != null)
                        {
#if DEBUG
                            BackgroundUnset++;
#endif
                            Diagnostics.Warn($"the in-play background was not replaced: {why}");
                        }
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.Background, e);
                }
            }

            return fallback;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void AtlasBeginLoadDetour(IntPtr atlas, IntPtr assetRef, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.IsTextureSentinel(assetRef))
                        return;
                }
                catch (Exception e)
                {
                    Fault(Hook.AtlasBeginLoad, e);
                }
            }

            _atlasBeginLoadTramp(atlas, assetRef, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte AtlasTryResolveDetour(IntPtr atlas, IntPtr assetRef, byte block,
                                                  uint* handle, float* uv, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.TryResolveAtlasHandle(assetRef, out uint customHandle))
                    {
                        if (handle != null) *handle = customHandle;
                        if (uv != null)
                        {
                            uv[0] = 0f;
                            uv[1] = 0f;
                            uv[2] = 1f;
                            uv[3] = 1f;
                        }
                        return 1;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.AtlasTryResolve, e);
                }
            }

            return _atlasTryResolveTramp(atlas, assetRef, block, handle, uv, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static IntPtr AtlasGetTextureDetour(IntPtr atlas, uint handle, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (JacketCatalog.TryResolveAtlasTexture(handle, out IntPtr texture))
                        return texture;
                }
                catch (Exception e)
                {
                    Fault(Hook.AtlasGetTexture, e);
                }
            }

            return _atlasGetTextureTramp(atlas, handle, methodInfo);
        }
    }
}
