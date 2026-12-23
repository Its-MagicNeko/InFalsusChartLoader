using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Records active chart shader overlays into URP RenderGraph right before the pause modal layer.</summary>
    internal static unsafe class ShaderRuntime
    {
        private const int MaxActivePerFrame = 64;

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
        private static IntPtr _mainCameraTag;
        private static IntPtr _mainCameraTagHandle;
        private static IntPtr _passName;
        private static IntPtr _passNameHandle;
        private static IntPtr _emptyStr;
        private static IntPtr _emptyStrHandle;

        private static readonly int[] Fifo = new int[MaxActivePerFrame];
        private static int _fifoHead;
        private static int _fifoTail;

        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double> _engineClockFn;
        private static IntPtr _engineClockInfo;

        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> _getCameraDataFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> _getResourceDataFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte> _getIsPreviewCameraFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte> _compareTagFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte> _getIsBackBufferFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr> _getActiveColorFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void> _setCameraColorFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, void> _setDepthBitsFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, byte, int, int, IntPtr, IntPtr> _createRgTexFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, int, IntPtr, void> _blitParamsCtorFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, IntPtr, int, IntPtr, IntPtr> _addBlitPassFn;
        private static delegate* unmanaged[Cdecl]<int, byte, IntPtr, IntPtr> _getBlitMatFn;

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

            bool okRg = Attach(rgTarget,
                               (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&RecordRenderGraphDetour,
                               out _rgHook, out _rgTramp);
            bool okDp = Attach(dpTarget,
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
            _drawProcHook?.Detach();
            _drawProcHook = null;
            _drawProcTramp = null;

            _rgHook?.Detach();
            _rgHook = null;
            _rgTramp = null;

            ShaderD3D11.Uninstall();

            _pending = null;
            _active = null;
            _activeGameScene = IntPtr.Zero;
            ClearHold();
            _cachedAccessInstance = IntPtr.Zero;
            _targetPass = IntPtr.Zero;

            if (_sentinelMaterial != IntPtr.Zero)
            {
                JacketFactory.ReleaseMaterial(_sentinelMaterial);
                _sentinelMaterial = IntPtr.Zero;
            }
            FreeHandle(ref _sentinelHandle);
            FreeHandle(ref _mainCameraTagHandle);
            FreeHandle(ref _passNameHandle);
            FreeHandle(ref _emptyStrHandle);
            _mainCameraTag = _passName = _emptyStr = IntPtr.Zero;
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
        }

        internal static void Hold()
        {
            if (_active == null) return;
            _held = true;
            _rewound = false;
            _heldClock = ChartClock();
        }

        internal static void OnGameSceneDestroy(IntPtr gameScene)
        {
            if (gameScene != IntPtr.Zero && _activeGameScene != IntPtr.Zero && gameScene != _activeGameScene)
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

        private static bool Attach<T>(IntPtr target, IntPtr detour, out NativeHook<T> slot, out T tramp) where T : Delegate
        {
            byte[] before = Hooks.Prologue(target);
            slot = new NativeHook<T> { Target = target, Detour = detour };
            slot.Attach();
            tramp = slot.Trampoline;
            return Hooks.Patched(target, before);
        }

        private static bool ResolveFunctions()
        {
            if (GameSchema.AnalogGlitchRecordRg == IntPtr.Zero ||
                GameSchema.CmdDrawProcedural7 == IntPtr.Zero ||
                GameSchema.ContextGetCameraData == IntPtr.Zero ||
                GameSchema.ContextGetResourceData == IntPtr.Zero ||
                GameSchema.CameraCompareTag == IntPtr.Zero ||
                GameSchema.ResourceIsBackBuffer == IntPtr.Zero ||
                GameSchema.ResourceGetActiveColor == IntPtr.Zero ||
                GameSchema.ResourceSetCameraColor == IntPtr.Zero ||
                GameSchema.RtdSetDepthBits == IntPtr.Zero ||
                GameSchema.UrpCreateRgTexture == IntPtr.Zero ||
                GameSchema.BlitParamsCtor == IntPtr.Zero ||
                GameSchema.RgAddBlitPass == IntPtr.Zero ||
                GameSchema.BlitterGetMaterial == IntPtr.Zero ||
                GameSchema.RraInstanceField == IntPtr.Zero ||
                GameSchema.RraAnalogGlitchFieldOffset < 0 ||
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

            _getCameraDataFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.ContextGetCameraData);
            _getResourceDataFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.ContextGetResourceData);
            _getIsPreviewCameraFn = GameSchema.CamDataIsPreviewCamera != IntPtr.Zero
                ? (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)GameSchema.CodeOf(GameSchema.CamDataIsPreviewCamera)
                : null;
            _compareTagFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte>)GameSchema.CodeOf(GameSchema.CameraCompareTag);
            _getIsBackBufferFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)GameSchema.CodeOf(GameSchema.ResourceIsBackBuffer);
            _getActiveColorFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.ResourceGetActiveColor);
            _setCameraColorFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)GameSchema.CodeOf(GameSchema.ResourceSetCameraColor);
            _setDepthBitsFn = (delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, void>)GameSchema.CodeOf(GameSchema.RtdSetDepthBits);
            _createRgTexFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, byte, int, int, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.UrpCreateRgTexture);
            _blitParamsCtorFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, int, IntPtr, void>)GameSchema.CodeOf(GameSchema.BlitParamsCtor);
            _addBlitPassFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte, IntPtr, int, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.RgAddBlitPass);
            _getBlitMatFn = (delegate* unmanaged[Cdecl]<int, byte, IntPtr, IntPtr>)GameSchema.CodeOf(GameSchema.BlitterGetMaterial);

            return _getCameraDataFn != null && _getResourceDataFn != null &&
                   _compareTagFn != null && _getIsBackBufferFn != null &&
                   _getActiveColorFn != null && _setCameraColorFn != null &&
                   _setDepthBitsFn != null && _createRgTexFn != null &&
                   _blitParamsCtorFn != null && _addBlitPassFn != null &&
                   _getBlitMatFn != null;
        }

        private static IntPtr TargetLayer5Pass()
        {
            IntPtr inst = RuntimeOffsets.ReadStaticPtr(GameSchema.RraInstanceField);
            if (!Memory.LooksLikeObject(inst)) return IntPtr.Zero;
            if (inst == _cachedAccessInstance && _targetPass != IntPtr.Zero) return _targetPass;

            IntPtr arr = Memory.Ptr(inst + GameSchema.RraAnalogGlitchFieldOffset);
            int len = RuntimeOffsets.ArrayLength(arr);
            if (len <= 0) return IntPtr.Zero;

            IntPtr lastFeature = Memory.Ptr(arr + RuntimeOffsets.ArrayDataOffset + (len - 1) * IntPtr.Size);
            if (!Memory.LooksLikeObject(lastFeature)) return IntPtr.Zero;

            IntPtr pass = Memory.Ptr(lastFeature + GameSchema.AnalogGlitchPassFieldOffset);
            if (!Memory.LooksLikeObject(pass)) return IntPtr.Zero;

            _cachedAccessInstance = inst;
            _targetPass = pass;
            return pass;
        }

        private static double ChartClock()
        {
            if (GameSchema.GameSceneEngineField == IntPtr.Zero) return double.NaN;
            if (_engineClockFn == null)
            {
                _engineClockInfo = GameSchema.EngineClockMethod;
                IntPtr code = GameSchema.CodeOf(_engineClockInfo);
                if (code == IntPtr.Zero) return double.NaN;
                _engineClockFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double>)code;
            }

            IntPtr engine = RuntimeOffsets.ReadStaticPtr(GameSchema.GameSceneEngineField);
            if (!Memory.LooksLikeObject(engine)) return double.NaN;
            return _engineClockFn(engine, _engineClockInfo);
        }

        private static bool EnsureRuntimeObjects()
        {
            if (_mainCameraTag == IntPtr.Zero)
            {
                _mainCameraTag = IL2CPP.ManagedStringToIl2Cpp("MainCamera");
                Root(ref _mainCameraTagHandle, _mainCameraTag);
            }
            if (_passName == IntPtr.Zero)
            {
                _passName = IL2CPP.ManagedStringToIl2Cpp("IFCL Shader");
                Root(ref _passNameHandle, _passName);
            }
            if (_emptyStr == IntPtr.Zero)
            {
                _emptyStr = IL2CPP.ManagedStringToIl2Cpp(string.Empty);
                Root(ref _emptyStrHandle, _emptyStr);
            }
            if (_sentinelMaterial != IntPtr.Zero && JacketFactory.IsAlive(_sentinelMaterial))
                return true;

            IntPtr blitMat = _getBlitMatFn(GameSchema.TexDimTex2D, 0, GameSchema.BlitterGetMaterial);
            if (!Memory.LooksLikeObject(blitMat)) return false;

            IntPtr clone = JacketFactory.CloneFrom(blitMat, out _);
            if (clone == IntPtr.Zero) return false;

            FreeHandle(ref _sentinelHandle);
            _sentinelMaterial = clone;
            Root(ref _sentinelHandle, clone);
            return true;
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
                if (double.IsNaN(_heldClock))
                {
                    _heldClock = clock;
                }
                else if (clock < _heldClock)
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

            IntPtr camData = _getCameraDataFn(frameData, GameSchema.ContextGetCameraData);
            IntPtr resData = _getResourceDataFn(frameData, GameSchema.ContextGetResourceData);
            if (!Memory.LooksLikeObject(camData) || !Memory.LooksLikeObject(resData)) return;

            if (_getIsPreviewCameraFn != null && _getIsPreviewCameraFn(camData, GameSchema.CamDataIsPreviewCamera) != 0)
                return;
            if (_getIsBackBufferFn(resData, GameSchema.ResourceIsBackBuffer) != 0)
                return;

            if (!EnsureRuntimeObjects()) return;

            IntPtr camera = Memory.Ptr(camData + GameSchema.CamDataCameraOffset);
            if (!Memory.LooksLikeObject(camera)) return;
            if (_compareTagFn(camera, _mainCameraTag, GameSchema.CameraCompareTag) == 0) return;

            int activeCount = 0;
            int* activeIndices = stackalloc int[MaxActivePerFrame];
            ShaderD3D11.ShaderParams* activeParams = stackalloc ShaderD3D11.ShaderParams[MaxActivePerFrame];

            for (int i = 0; i < passes.Length && activeCount < MaxActivePerFrame; i++)
            {
                if (!passes[i].Track.Evaluate(clock, out float val, out float prog, out float dur, out float local))
                    continue;

                activeIndices[activeCount] = i;
                activeParams[activeCount] = new ShaderD3D11.ShaderParams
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

                int slot = ShaderD3D11.StageSlot(passes[activeIndices[a]].Shader, in activeParams[a]);
                Fifo[_fifoTail++] = slot;

                new Span<byte>(blitBuf, blitSize).Clear();
                _blitParamsCtorFn((IntPtr)blitBuf, (IntPtr)srcHandle, (IntPtr)dstHandle, _sentinelMaterial, 1,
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
            if (material != IntPtr.Zero && material == _sentinelMaterial && _fifoHead < _fifoTail)
            {
                int slot = Fifo[_fifoHead++];
                instanceCount = unchecked((int)(ShaderD3D11.MagicTag | (uint)slot));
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
