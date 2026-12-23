using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Records active chart shader overlays into URP RenderGraph right before the pause modal layer.</summary>
    internal static unsafe class ShaderRuntime
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RecordRenderGraphFn(IntPtr self, IntPtr renderGraph, IntPtr frameData, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void DrawProceduralFn(IntPtr self, IntPtr matrix, IntPtr material, int shaderPass,
                                               int topology, int vertexCount, int instanceCount, IntPtr props, IntPtr methodInfo);

        private static NativeHook<RecordRenderGraphFn> _rgHook;
        private static RecordRenderGraphFn _rgTramp;
        private static NativeHook<DrawProceduralFn> _drawProcHook;
        private static DrawProceduralFn _drawProcTramp;

        private static ShaderPass[] _pending;
        private static ShaderPass[] _active;
        private static IntPtr _activeGameScene;
        private static bool _held;
        private static bool _rewound;
        private static double _heldClock = double.NaN;

        private static IntPtr _cachedAccessInstance;
        private static IntPtr _targetPass;

        private static IntPtr _sentinelMaterial;
        private static IntPtr _sentinelHandle;
        private static int _blitPassIndex = -1;
        private static IntPtr _passName;
        private static IntPtr _passNameHandle;
        private static IntPtr _emptyStr;
        private static IntPtr _emptyStrHandle;

        private static int[] _fifo = Array.Empty<int>();
        private static int[] _activeIndices = Array.Empty<int>();
        private static ShaderD3D11.ShaderParams[] _activeParams = Array.Empty<ShaderD3D11.ShaderParams>();
        private static int _fifoHead;
        private static int _fifoTail;

        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double> _engineClockFn;
        private static IntPtr _engineClockInfo;

        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> _getCameraDataFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> _getResourceDataFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte> _getIsPreviewCameraFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr> _getMainCameraFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte> _getIsBackBufferFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr> _getActiveColorFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void> _setCameraColorFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, void> _setDepthBitsFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, byte, int, int, IntPtr, IntPtr> _createRgTexFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, int, IntPtr, void> _blitParamsCtorFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, IntPtr, int, IntPtr, IntPtr> _addBlitPassFn;
        private static delegate* unmanaged[Cdecl]<int, byte, IntPtr, IntPtr> _getBlitMatFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, void> _setHideFlagsFn;

        internal static bool Install()
        {
            GameSchema.EnsureInitialized();
            if (!ResolveFunctions()) return false;
            if (!ShaderD3D11.Install()) return false;

            IntPtr rgTarget = GameSchema.CodeOf(GameSchema.AnalogGlitchRecordRg);
            IntPtr dpTarget = GameSchema.CodeOf(GameSchema.CmdDrawProcedural7);
            if (rgTarget == IntPtr.Zero || dpTarget == IntPtr.Zero)
            {
                ShaderD3D11.Uninstall();
                return false;
            }

            _passName = IL2CPP.ManagedStringToIl2Cpp("IFCL Shader");
            Root(ref _passNameHandle, _passName);
            _emptyStr = IL2CPP.ManagedStringToIl2Cpp(string.Empty);
            Root(ref _emptyStrHandle, _emptyStr);
            PrepareBlit();

            bool okRg = Hooks.Attach(Hooks.Hook.ShaderRenderGraph, rgTarget,
                                     (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&RecordRenderGraphDetour,
                                     out _rgHook, out _rgTramp);
            bool okDp = Hooks.Attach(Hooks.Hook.ShaderDrawProcedural, dpTarget,
                                     (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int, int, int, int, IntPtr, IntPtr, void>)&DrawProceduralDetour,
                                     out _drawProcHook, out _drawProcTramp);

            if (!okRg || !okDp)
            {
                Uninstall();
                return false;
            }

            return true;
        }

        internal static void Uninstall()
        {
            Hooks.Detach(ref _drawProcHook, ref _drawProcTramp);
            Hooks.Detach(ref _rgHook, ref _rgTramp);

            ShaderD3D11.Uninstall();

            _pending = null;
            _active = null;
            _activeGameScene = IntPtr.Zero;
            ClearHold();
            _cachedAccessInstance = IntPtr.Zero;
            _targetPass = IntPtr.Zero;
            _blitPassIndex = -1;

            if (_sentinelMaterial != IntPtr.Zero)
            {
                JacketFactory.ReleaseMaterial(_sentinelMaterial);
                _sentinelMaterial = IntPtr.Zero;
            }
            FreeHandle(ref _sentinelHandle);
            FreeHandle(ref _passNameHandle);
            FreeHandle(ref _emptyStrHandle);
            _passName = _emptyStr = IntPtr.Zero;
        }

        internal static void Arm(string baseName, int difficulty)
        {
            _pending = ShaderCatalog.TryGet(baseName, difficulty, out ShaderPass[] passes) ? passes : null;
        }

        internal static void ClearPending() => _pending = null;

        internal static void Activate(IntPtr gameScene)
        {
            _activeGameScene = gameScene;
            _active = _pending;
            ClearHold();
            if (_active == null) return;

            PrepareBlit();
            if (_blitPassIndex < 0 || _sentinelMaterial == IntPtr.Zero)
                Diagnostics.Error("shader blit pipeline is not ready");
        }

        internal static void Hold()
        {
            if (_active == null) return;
            double clock = ChartClock();
            if (double.IsNaN(clock)) return;
            _held = true;
            _rewound = false;
            _heldClock = clock;
        }

        internal static void OnGameSceneDestroy(IntPtr gameScene)
        {
            if (_activeGameScene != IntPtr.Zero && gameScene != _activeGameScene)
                return;

            _active = null;
            _activeGameScene = IntPtr.Zero;
            ClearHold();
        }

        private static void ClearHold()
        {
            _held = false;
            _rewound = false;
            _heldClock = double.NaN;
        }

        private static bool ResolveFunctions()
        {
            if (GameSchema.AnalogGlitchRecordRg == IntPtr.Zero ||
                GameSchema.CmdDrawProcedural7 == IntPtr.Zero ||
                GameSchema.ContextGetCameraData == IntPtr.Zero ||
                GameSchema.ContextGetResourceData == IntPtr.Zero ||
                GameSchema.CamDataIsPreviewCamera == IntPtr.Zero ||
                GameSchema.ResourceIsBackBuffer == IntPtr.Zero ||
                GameSchema.ResourceGetActiveColor == IntPtr.Zero ||
                GameSchema.ResourceSetCameraColor == IntPtr.Zero ||
                GameSchema.RtdSetDepthBits == IntPtr.Zero ||
                GameSchema.UrpCreateRgTexture == IntPtr.Zero ||
                GameSchema.BlitParamsCtor == IntPtr.Zero ||
                GameSchema.RgAddBlitPass == IntPtr.Zero ||
                GameSchema.BlitterGetMaterial == IntPtr.Zero ||
                GameSchema.BlitterPassIndicesField == IntPtr.Zero ||
                GameSchema.BlitterBilinearPassEnum < 0 ||
                GameSchema.ObjectSetHideFlags == IntPtr.Zero ||
                GameSchema.HideFlagsHideAndDontSave < 0 ||
                GameSchema.GameSceneEngineField == IntPtr.Zero ||
                GameSchema.EngineClockMethod == IntPtr.Zero ||
                GameSchema.RraInstanceField == IntPtr.Zero ||
                GameSchema.RraAnalogGlitchFieldOffset < 0 ||
                GameSchema.CameraGetMain == IntPtr.Zero ||
                GameSchema.AnalogGlitchPassEventOffset < 0 ||
                GameSchema.AnalogGlitchPassFieldOffset < 0 ||
                GameSchema.CamDataCameraOffset < 0 ||
                GameSchema.CamDataDescriptorOffset < 0 ||
                GameSchema.RtdSize <= 0 ||
                GameSchema.TextureHandleSize <= 0 ||
                GameSchema.BlitParamsSize <= 0 ||
                GameSchema.TexDimTex2D < 0 ||
                GameSchema.FilterBilinear < 0 ||
                GameSchema.WrapClamp < 0)
                return false;

            _engineClockInfo = GameSchema.EngineClockMethod;
            _engineClockFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double>)GameSchema.CodeOf(_engineClockInfo);
            _getCameraDataFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.ContextGetCameraData);
            _getResourceDataFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.ContextGetResourceData);
            _getIsPreviewCameraFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)GameSchema.CodeOf(GameSchema.CamDataIsPreviewCamera);
            _getMainCameraFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.CameraGetMain);
            _getIsBackBufferFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)GameSchema.CodeOf(GameSchema.ResourceIsBackBuffer);
            _getActiveColorFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.ResourceGetActiveColor);
            _setCameraColorFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)GameSchema.CodeOf(GameSchema.ResourceSetCameraColor);
            _setDepthBitsFn = (delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, void>)GameSchema.CodeOf(GameSchema.RtdSetDepthBits);
            _createRgTexFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, byte, int, int, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.UrpCreateRgTexture);
            _blitParamsCtorFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, int, IntPtr, void>)GameSchema.CodeOf(GameSchema.BlitParamsCtor);
            _addBlitPassFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, IntPtr, int, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.RgAddBlitPass);
            _getBlitMatFn = (delegate* unmanaged[Cdecl]<int, byte, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.BlitterGetMaterial);
            _setHideFlagsFn = (delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, void>)GameSchema.CodeOf(GameSchema.ObjectSetHideFlags);

            return _engineClockFn != null &&
                   _getCameraDataFn != null && _getResourceDataFn != null &&
                   _getIsPreviewCameraFn != null && _getMainCameraFn != null &&
                   _getIsBackBufferFn != null &&
                   _getActiveColorFn != null && _setCameraColorFn != null &&
                   _setDepthBitsFn != null && _createRgTexFn != null &&
                   _blitParamsCtorFn != null && _addBlitPassFn != null &&
                   _getBlitMatFn != null && _setHideFlagsFn != null;
        }

        private static IntPtr TargetLayer5Pass()
        {
            IntPtr inst = RuntimeOffsets.ReadStaticPtr(GameSchema.RraInstanceField);
            if (!Memory.LooksLikeObject(inst)) return IntPtr.Zero;
            if (inst == _cachedAccessInstance && _targetPass != IntPtr.Zero) return _targetPass;

            IntPtr arr = Memory.Ptr(inst + GameSchema.RraAnalogGlitchFieldOffset);
            int len = RuntimeOffsets.ArrayLength(arr);
            if (len <= 0) return IntPtr.Zero;

            IntPtr bestPass = IntPtr.Zero;
            int bestEvent = int.MinValue;
            for (int i = 0; i < len; i++)
            {
                IntPtr feature = Memory.Ptr(arr + RuntimeOffsets.ArrayDataOffset + i * IntPtr.Size);
                if (!Memory.LooksLikeObject(feature)) continue;
                IntPtr pass = Memory.Ptr(feature + GameSchema.AnalogGlitchPassFieldOffset);
                if (!Memory.LooksLikeObject(pass)) continue;
                int ev = Memory.I32(feature + GameSchema.AnalogGlitchPassEventOffset);
                if (ev >= bestEvent)
                {
                    bestEvent = ev;
                    bestPass = pass;
                }
            }
            if (bestPass == IntPtr.Zero) return IntPtr.Zero;

            _cachedAccessInstance = inst;
            _targetPass = bestPass;
            return bestPass;
        }

        private static double ChartClock()
        {
            IntPtr engine = RuntimeOffsets.ReadStaticPtr(GameSchema.GameSceneEngineField);
            if (!Memory.LooksLikeObject(engine)) return double.NaN;
            return _engineClockFn(engine, _engineClockInfo);
        }

        /// <summary>Pre-resolves the URP Blitter pass index and sentinel material after URP initializes.</summary>
        internal static void PrepareBlit()
        {
            if (_getBlitMatFn == null) return;

            if (_blitPassIndex < 0)
            {
                IntPtr passMap = RuntimeOffsets.ReadStaticPtr(GameSchema.BlitterPassIndicesField);
                if (GameSchema.BlitterBilinearPassEnum >= RuntimeOffsets.ArrayLength(passMap)) return;
                _blitPassIndex = Memory.I32(passMap + RuntimeOffsets.ArrayDataOffset +
                                            GameSchema.BlitterBilinearPassEnum * sizeof(int));
                if (_blitPassIndex < 0) return;
            }

            if (_sentinelMaterial != IntPtr.Zero && JacketFactory.IsAlive(_sentinelMaterial))
                return;

            IntPtr blitMat = _getBlitMatFn(GameSchema.TexDimTex2D, 0, GameSchema.BlitterGetMaterial);
            if (!Memory.LooksLikeObject(blitMat)) return;

            IntPtr clone = JacketFactory.CloneFrom(blitMat, out _);
            if (clone == IntPtr.Zero) return;

            _setHideFlagsFn(clone, GameSchema.HideFlagsHideAndDontSave, GameSchema.ObjectSetHideFlags);
            FreeHandle(ref _sentinelHandle);
            _sentinelMaterial = clone;
            Root(ref _sentinelHandle, clone);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void RecordRenderGraphDetour(IntPtr self, IntPtr renderGraph, IntPtr frameData, IntPtr methodInfo)
        {
            _rgTramp(self, renderGraph, frameData, methodInfo);

            if (Hooks.Faulted) return;
            ShaderPass[] passes = _active;
            if (passes == null || passes.Length == 0) return;
            if (renderGraph == IntPtr.Zero || frameData == IntPtr.Zero) return;

            try
            {
                if (self != TargetLayer5Pass()) return;
                RecordPasses(passes, renderGraph, frameData);
            }
            catch (Exception e)
            {
                Diagnostics.Error($"shader render pass failed: {Diagnostics.Describe(e)}");
                _active = null;
            }
        }

        private static void RecordPasses(ShaderPass[] passes, IntPtr renderGraph, IntPtr frameData)
        {
            double clock = ChartClock();
            if (double.IsNaN(clock)) return;

            if (_held)
            {
                if (clock < _heldClock)
                {
                    _rewound = true;
                    clock = _heldClock;
                }
                else if (_rewound)
                {
                    ClearHold();
                }
                else
                {
                    _heldClock = clock;
                }
            }

            if (_activeIndices.Length < passes.Length)
            {
                _activeIndices = new int[passes.Length];
                _activeParams = new ShaderD3D11.ShaderParams[passes.Length];
                _fifo = new int[passes.Length];
            }

            int activeCount = 0;
            for (int i = 0; i < passes.Length; i++)
            {
                if (!passes[i].Track.Evaluate(clock, out float val, out float prog, out float dur, out float local))
                    continue;

                _activeIndices[activeCount] = i;
                _activeParams[activeCount] = new ShaderD3D11.ShaderParams
                {
                    Time = (float)clock,
                    Value = val,
                    Progress = prog,
                    Duration = dur,
                    LocalTime = local,
                };
                activeCount++;
            }

            if (activeCount == 0) return;

            IntPtr camData = _getCameraDataFn(frameData, GameSchema.ContextGetCameraData);
            IntPtr resData = _getResourceDataFn(frameData, GameSchema.ContextGetResourceData);
            if (!Memory.LooksLikeObject(camData) || !Memory.LooksLikeObject(resData)) return;

            if (_getIsPreviewCameraFn(camData, GameSchema.CamDataIsPreviewCamera) != 0)
                return;
            if (_getIsBackBufferFn(resData, GameSchema.ResourceIsBackBuffer) != 0)
                return;

            IntPtr mainCamera = _getMainCameraFn(GameSchema.CameraGetMain);
            IntPtr camera = Memory.Ptr(camData + GameSchema.CamDataCameraOffset);
            if (!Memory.LooksLikeObject(camera) || camera != mainCamera) return;

            if (_blitPassIndex < 0 || _sentinelMaterial == IntPtr.Zero) return;

            int handleSize = GameSchema.TextureHandleSize;
            int rtdSize = GameSchema.RtdSize;
            int blitSize = GameSchema.BlitParamsSize;

            byte* srcHandle = stackalloc byte[handleSize];
            byte* dstHandle = stackalloc byte[handleSize];
            byte* rtdBuf = stackalloc byte[rtdSize];
            byte* blitBuf = stackalloc byte[blitSize];

            _getActiveColorFn((IntPtr)srcHandle, resData, GameSchema.ResourceGetActiveColor);
            Buffer.MemoryCopy((void*)(camData + GameSchema.CamDataDescriptorOffset), rtdBuf, rtdSize, rtdSize);
            _setDepthBitsFn((IntPtr)rtdBuf, 0, GameSchema.RtdSetDepthBits);

            _fifoHead = 0;
            _fifoTail = 0;

            for (int a = 0; a < activeCount; a++)
            {
                _createRgTexFn((IntPtr)dstHandle, renderGraph, (IntPtr)rtdBuf, _passName, 0,
                               GameSchema.FilterBilinear, GameSchema.WrapClamp, GameSchema.UrpCreateRgTexture);

                int slot = ShaderD3D11.StageSlot(passes[_activeIndices[a]].Shader, in _activeParams[a]);
                _fifo[_fifoTail++] = slot;

                new Span<byte>(blitBuf, blitSize).Clear();
                _blitParamsCtorFn((IntPtr)blitBuf, (IntPtr)srcHandle, (IntPtr)dstHandle, _sentinelMaterial, _blitPassIndex,
                                  GameSchema.BlitParamsCtor);
                _addBlitPassFn(renderGraph, (IntPtr)blitBuf, _passName, 0, _emptyStr, 0, GameSchema.RgAddBlitPass);

                Buffer.MemoryCopy(dstHandle, srcHandle, handleSize, handleSize);
            }

            _setCameraColorFn(resData, (IntPtr)srcHandle, GameSchema.ResourceSetCameraColor);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void DrawProceduralDetour(IntPtr self, IntPtr matrix, IntPtr material, int shaderPass,
                                                 int topology, int vertexCount, int instanceCount, IntPtr props, IntPtr methodInfo)
        {
            if (!Hooks.Faulted && material != IntPtr.Zero && material == _sentinelMaterial && _fifoHead < _fifoTail)
            {
                int slot = _fifo[_fifoHead++];
                ShaderD3D11.SetSlotInstanceCount(slot, (uint)instanceCount);
                instanceCount = ShaderD3D11.TagBit | slot;
            }

            _drawProcTramp(self, matrix, material, shaderPass, topology, vertexCount, instanceCount, props, methodInfo);
        }

        private static void Root(ref IntPtr handle, IntPtr obj)
        {
            if (handle == IntPtr.Zero && obj != IntPtr.Zero)
                handle = IL2CPP.il2cpp_gchandle_new(obj, false);
        }

        private static void FreeHandle(ref IntPtr handle)
        {
            if (handle == IntPtr.Zero) return;
            IL2CPP.il2cpp_gchandle_free(handle);
            handle = IntPtr.Zero;
        }
    }
}
