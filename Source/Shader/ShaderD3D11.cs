using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace InFalsusChartLoader
{
    /// <summary>Intercepts tagged D3D11 DrawInstanced calls to run custom chart pixel shaders.</summary>
    internal static unsafe class ShaderD3D11
    {
        internal const int SlotCapacity = 512;
        private const int SlotMask = SlotCapacity - 1;
        internal const int TagBit = 1 << 30;
        private const uint TagMask = ~(uint)SlotMask;

        private const int D3DDriverTypeWarp = 5;
        private const uint D3D11SdkVersion = 7;
        private const uint D3D11UsageDynamic = 2;
        private const uint D3D11BindConstantBuffer = 4;
        private const uint D3D11CpuAccessWrite = 1u << 16;
        private const uint D3D11MapWriteDiscard = 4;

        private const int VtblUnknownAddRef = 1;
        private const int VtblUnknownRelease = 2;
        private const int VtblDevCreateBuffer = 3;
        private const int VtblDevCreateVertexShader = 12;
        private const int VtblDevCreatePixelShader = 15;
        private const int VtblCtxGetDevice = 3;
        private const int VtblCtxPsSetShader = 9;
        private const int VtblCtxVsSetShader = 11;
        private const int VtblCtxMap = 14;
        private const int VtblCtxUnmap = 15;
        private const int VtblCtxPsSetConstantBuffers = 16;
        private const int VtblCtxDrawInstanced = 21;
        private const int VtblCtxPsGetShader = 74;
        private const int VtblCtxVsGetShader = 76;
        private const int VtblCtxPsGetConstantBuffers = 77;
        private const int VtblCtxRsGetViewports = 95;

        private const string VsUvFirstSource =
            "struct VOut { float2 uv : LOC0; float4 pos : SV_Position; };\n" +
            "VOut main(uint id : SV_VertexID) {\n" +
            "    float2 u = float2(id & 2, (id << 1) & 2);\n" +
            "    VOut o;\n" +
            "    o.uv = float2(u.x, 1.0 - u.y);\n" +
            "    o.pos = float4(u * 2.0 - 1.0, 0.0, 1.0);\n" +
            "    return o;\n" +
            "}\n";

        private const string VsPosFirstSource =
            "struct VOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };\n" +
            "VOut main(uint id : SV_VertexID) {\n" +
            "    float2 u = float2(id & 2, (id << 1) & 2);\n" +
            "    VOut o;\n" +
            "    o.pos = float4(u * 2.0 - 1.0, 0.0, 1.0);\n" +
            "    o.uv = float2(u.x, 1.0 - u.y);\n" +
            "    return o;\n" +
            "}\n";

        [StructLayout(LayoutKind.Sequential)]
        internal struct ShaderParams
        {
            internal float ResX;
            internal float ResY;
            internal float Time;
            internal float Value;
            internal float Progress;
            internal float Duration;
            internal float LocalTime;
            internal float Pad;
        }

        private struct DrawSlot
        {
            internal CompiledShader Shader;
            internal ShaderParams Params;
            internal uint InstanceCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11BufferDesc
        {
            internal uint ByteWidth;
            internal uint Usage;
            internal uint BindFlags;
            internal uint CpuAccessFlags;
            internal uint MiscFlags;
            internal uint StructureByteStride;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11MappedSubresource
        {
            internal IntPtr Data;
            internal uint RowPitch;
            internal uint DepthPitch;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11Viewport
        {
            internal float TopLeftX;
            internal float TopLeftY;
            internal float Width;
            internal float Height;
            internal float MinDepth;
            internal float MaxDepth;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void DrawInstancedFn(IntPtr ctx, uint vertexCount, uint instanceCount, uint startVertex, uint startInstance);

        private static readonly DrawSlot[] Slots = new DrawSlot[SlotCapacity];
        private static int _nextSlot;

        private static readonly object ResourceLock = new();
        private static IntPtr _device;
        private static IntPtr _vsUvFirst;
        private static IntPtr _vsPosFirst;
        private static IntPtr _cb;
        private static byte[] _vsUvFirstDxbc;
        private static byte[] _vsPosFirstDxbc;
        private static readonly Dictionary<CompiledShader, IntPtr> PsCache = new();
        private static readonly List<IntPtr> RetiredCom = new();
        private static List<CompiledShader> _prewarmShaders;
        private static int _errorReported;

        private static NativeHook<DrawInstancedFn> _drawHook;
        private static DrawInstancedFn _drawTramp;

        [DllImport("d3d11.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int D3D11CreateDevice(
            IntPtr pAdapter,
            int driverType,
            IntPtr software,
            uint flags,
            IntPtr pFeatureLevels,
            uint featureLevels,
            uint sdkVersion,
            out IntPtr ppDevice,
            out uint pFeatureLevel,
            out IntPtr ppImmediateContext);

        internal static bool Install()
        {
            if (_drawHook != null) return true;

            if (!ShaderCompiler.CompileVertexShader(VsUvFirstSource, out _vsUvFirstDxbc, out _) ||
                !ShaderCompiler.CompileVertexShader(VsPosFirstSource, out _vsPosFirstDxbc, out _))
                return false;

            IntPtr target = ResolveDrawInstancedAddress();
            if (target == IntPtr.Zero) return false;

            return Hooks.Attach(Hooks.Hook.ShaderD3D11Draw, target,
                                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, void>)&DrawInstancedDetour,
                                out _drawHook, out _drawTramp);
        }

        internal static void Uninstall()
        {
            Hooks.Detach(ref _drawHook, ref _drawTramp);

            lock (ResourceLock)
            {
                _prewarmShaders = null;
                Volatile.Write(ref _errorReported, 0);
                ReleaseAllLocked();
                DrainRetiredLocked();
            }
        }

        internal static int StageSlot(CompiledShader shader, in ShaderParams parameters)
        {
            int idx = (_nextSlot++) & SlotMask;
            Slots[idx].Params = parameters;
            Slots[idx].InstanceCount = 1;
            Volatile.Write(ref Slots[idx].Shader, shader);
            return idx;
        }

        internal static void SetSlotInstanceCount(int slot, uint instanceCount) =>
            Slots[slot & SlotMask].InstanceCount = instanceCount;

        internal static void Prewarm(List<CompiledShader> shaders)
        {
            lock (ResourceLock)
            {
                _prewarmShaders = shaders != null && shaders.Count > 0 ? shaders : null;
                if (_device != IntPtr.Zero && _prewarmShaders != null)
                    PrewarmLocked(_device, _prewarmShaders);
            }
        }

        internal static void ReleaseRetired()
        {
            lock (ResourceLock)
            {
                DrainRetiredLocked();
            }
        }

        internal static void RetireAllPixelShaders()
        {
            lock (ResourceLock)
            {
                foreach (IntPtr ps in PsCache.Values)
                    if (ps != IntPtr.Zero) RetiredCom.Add(ps);
                PsCache.Clear();
            }
        }

        private static IntPtr ResolveDrawInstancedAddress()
        {
            IntPtr dev = IntPtr.Zero;
            IntPtr ctx = IntPtr.Zero;
            try
            {
                if (D3D11CreateDevice(IntPtr.Zero, D3DDriverTypeWarp, IntPtr.Zero, 0, IntPtr.Zero, 0, D3D11SdkVersion,
                                      out dev, out _, out ctx) != 0 || ctx == IntPtr.Zero)
                    return IntPtr.Zero;

                IntPtr* vtbl = *(IntPtr**)ctx;
                return vtbl[VtblCtxDrawInstanced];
            }
            finally
            {
                ReleaseCom(ctx);
                ReleaseCom(dev);
            }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        private static void DrawInstancedDetour(IntPtr ctx, uint vertexCount, uint instanceCount,
                                                uint startVertex, uint startInstance)
        {
            if (Volatile.Read(ref _device) == IntPtr.Zero && ctx != IntPtr.Zero)
            {
                try { CaptureDevice(ctx); }
                catch (Exception e) { ReportError(e); }
            }

            if ((instanceCount & TagMask) != (uint)TagBit)
            {
                _drawTramp(ctx, vertexCount, instanceCount, startVertex, startInstance);
                return;
            }

            int idx = (int)(instanceCount & SlotMask);
            uint origInstances = Slots[idx].InstanceCount;
            CompiledShader shader = Volatile.Read(ref Slots[idx].Shader);
            if (shader == null)
            {
                ReportFailure("empty shader slot");
                _drawTramp(ctx, vertexCount, origInstances, startVertex, startInstance);
                return;
            }
            ShaderParams parameters = Slots[idx].Params;

            IntPtr* vtbl = *(IntPtr**)ctx;
            IntPtr dev = IntPtr.Zero;
            IntPtr oldVs = IntPtr.Zero;
            IntPtr oldPs = IntPtr.Zero;
            IntPtr oldCb = IntPtr.Zero;
            bool swapped = false;
            bool drawn = false;

            try
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, void>)vtbl[VtblCtxGetDevice])(ctx, &dev);
                if (dev == IntPtr.Zero)
                {
                    ReportFailure("D3D11 device unavailable");
                    return;
                }

                if (!TryAcquireResources(dev, shader, out IntPtr vs, out IntPtr ps, out IntPtr cb))
                {
                    ReportFailure("shader resources not ready");
                    return;
                }

                uint nVp = 1;
                D3D11Viewport vp = default;
                ((delegate* unmanaged[Stdcall]<IntPtr, uint*, D3D11Viewport*, void>)vtbl[VtblCtxRsGetViewports])(ctx, &nVp, &vp);
                if (nVp < 1 || vp.Width <= 0f || vp.Height <= 0f)
                {
                    ReportFailure("D3D11 viewport unavailable");
                    return;
                }
                parameters.ResX = vp.Width;
                parameters.ResY = vp.Height;

                D3D11MappedSubresource mapped = default;
                int mapHr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, D3D11MappedSubresource*, int>)vtbl[VtblCtxMap])(
                    ctx, cb, 0, D3D11MapWriteDiscard, 0, &mapped);
                if (mapHr != 0 || mapped.Data == IntPtr.Zero)
                {
                    ReportFailure("D3D11 constant buffer map failed");
                    return;
                }
                *(ShaderParams*)mapped.Data = parameters;
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)vtbl[VtblCtxUnmap])(ctx, cb, 0);

                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, IntPtr, IntPtr, void>)vtbl[VtblCtxVsGetShader])(ctx, &oldVs, IntPtr.Zero, IntPtr.Zero);
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, IntPtr, IntPtr, void>)vtbl[VtblCtxPsGetShader])(ctx, &oldPs, IntPtr.Zero, IntPtr.Zero);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)vtbl[VtblCtxPsGetConstantBuffers])(ctx, 0, 1, &oldCb);

                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)vtbl[VtblCtxVsSetShader])(ctx, vs, IntPtr.Zero, 0);
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)vtbl[VtblCtxPsSetShader])(ctx, ps, IntPtr.Zero, 0);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)vtbl[VtblCtxPsSetConstantBuffers])(ctx, 0, 1, &cb);
                swapped = true;

                _drawTramp(ctx, vertexCount, origInstances, startVertex, startInstance);
                drawn = true;
            }
            catch (Exception e)
            {
                ReportError(e);
            }
            finally
            {
                if (swapped)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)vtbl[VtblCtxVsSetShader])(ctx, oldVs, IntPtr.Zero, 0);
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)vtbl[VtblCtxPsSetShader])(ctx, oldPs, IntPtr.Zero, 0);
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)vtbl[VtblCtxPsSetConstantBuffers])(ctx, 0, 1, &oldCb);
                }
                if (!drawn) _drawTramp(ctx, vertexCount, origInstances, startVertex, startInstance);
                ReleaseCom(oldVs);
                ReleaseCom(oldPs);
                ReleaseCom(oldCb);
                ReleaseCom(dev);
            }
        }

        private static void ReportError(Exception e) => ReportFailure(Diagnostics.Describe(e));

        private static void ReportFailure(string reason)
        {
            if (Interlocked.Exchange(ref _errorReported, 1) == 0)
                Diagnostics.Error($"shader draw failed: {reason}");
        }

        private static void CaptureDevice(IntPtr ctx)
        {
            IntPtr* vtbl = *(IntPtr**)ctx;
            IntPtr dev = IntPtr.Zero;
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, void>)vtbl[VtblCtxGetDevice])(ctx, &dev);
            if (dev == IntPtr.Zero) return;

            lock (ResourceLock)
            {
                if (_device == IntPtr.Zero)
                {
                    PrewarmLocked(dev, _prewarmShaders);
                    Volatile.Write(ref _device, dev);
                    dev = IntPtr.Zero;
                }
            }

            ReleaseCom(dev);
        }

        private static void PrewarmLocked(IntPtr dev, List<CompiledShader> shaders)
        {
            IntPtr* devVtbl = *(IntPtr**)dev;
            EnsureDeviceResourcesLocked(dev, devVtbl);
            if (shaders == null) return;
            for (int i = 0; i < shaders.Count; i++)
            {
                CompiledShader shader = shaders[i];
                if (shader != null && !PsCache.ContainsKey(shader))
                    PsCache[shader] = CreatePixelShader(dev, devVtbl, shader.Dxbc);
            }
        }

        private static bool TryAcquireResources(IntPtr dev, CompiledShader shader,
                                                out IntPtr vs, out IntPtr ps, out IntPtr cb)
        {
            vs = ps = cb = IntPtr.Zero;

            lock (ResourceLock)
            {
                IntPtr* devVtbl = *(IntPtr**)dev;
                if (_device != dev)
                {
                    ReleaseAllLocked();
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint>)devVtbl[VtblUnknownAddRef])(dev);
                    Volatile.Write(ref _device, dev);
                    PrewarmLocked(dev, _prewarmShaders);
                }

                vs = shader.UvFirst ? _vsUvFirst : _vsPosFirst;
                cb = _cb;
                if (vs == IntPtr.Zero || cb == IntPtr.Zero) return false;

                return PsCache.TryGetValue(shader, out ps) && ps != IntPtr.Zero;
            }
        }

        private static void EnsureDeviceResourcesLocked(IntPtr dev, IntPtr* devVtbl)
        {
            if (_vsUvFirst == IntPtr.Zero)
                _vsUvFirst = CreateVertexShader(dev, devVtbl, _vsUvFirstDxbc);
            if (_vsPosFirst == IntPtr.Zero)
                _vsPosFirst = CreateVertexShader(dev, devVtbl, _vsPosFirstDxbc);
            if (_cb == IntPtr.Zero)
                _cb = CreateDynamicConstantBuffer(dev, devVtbl);
        }

        private static IntPtr CreateVertexShader(IntPtr dev, IntPtr* devVtbl, byte[] dxbc)
        {
            if (dxbc == null || dxbc.Length == 0) return IntPtr.Zero;
            IntPtr shader = IntPtr.Zero;
            fixed (byte* p = dxbc)
            {
                int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, nuint, IntPtr, IntPtr*, int>)devVtbl[VtblDevCreateVertexShader])(
                    dev, p, (nuint)dxbc.Length, IntPtr.Zero, &shader);
                return hr == 0 ? shader : IntPtr.Zero;
            }
        }

        private static IntPtr CreatePixelShader(IntPtr dev, IntPtr* devVtbl, byte[] dxbc)
        {
            if (dxbc == null || dxbc.Length == 0) return IntPtr.Zero;
            IntPtr shader = IntPtr.Zero;
            fixed (byte* p = dxbc)
            {
                int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, nuint, IntPtr, IntPtr*, int>)devVtbl[VtblDevCreatePixelShader])(
                    dev, p, (nuint)dxbc.Length, IntPtr.Zero, &shader);
                return hr == 0 ? shader : IntPtr.Zero;
            }
        }

        private static IntPtr CreateDynamicConstantBuffer(IntPtr dev, IntPtr* devVtbl)
        {
            var desc = new D3D11BufferDesc
            {
                ByteWidth = (uint)sizeof(ShaderParams),
                Usage = D3D11UsageDynamic,
                BindFlags = D3D11BindConstantBuffer,
                CpuAccessFlags = D3D11CpuAccessWrite,
                MiscFlags = 0,
                StructureByteStride = 0,
            };
            IntPtr buf = IntPtr.Zero;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, D3D11BufferDesc*, IntPtr, IntPtr*, int>)devVtbl[VtblDevCreateBuffer])(
                dev, &desc, IntPtr.Zero, &buf);
            return hr == 0 ? buf : IntPtr.Zero;
        }

        private static void ReleaseAllLocked()
        {
            ReleaseCom(_vsUvFirst); _vsUvFirst = IntPtr.Zero;
            ReleaseCom(_vsPosFirst); _vsPosFirst = IntPtr.Zero;
            ReleaseCom(_cb); _cb = IntPtr.Zero;
            foreach (IntPtr ps in PsCache.Values) ReleaseCom(ps);
            PsCache.Clear();
            IntPtr dev = _device;
            Volatile.Write(ref _device, IntPtr.Zero);
            ReleaseCom(dev);
        }

        private static void DrainRetiredLocked()
        {
            for (int i = 0; i < RetiredCom.Count; i++)
                ReleaseCom(RetiredCom[i]);
            RetiredCom.Clear();
        }

        private static void ReleaseCom(IntPtr com)
        {
            if (com == IntPtr.Zero) return;
            IntPtr* vtbl = *(IntPtr**)com;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[VtblUnknownRelease])(com);
        }
    }
}
