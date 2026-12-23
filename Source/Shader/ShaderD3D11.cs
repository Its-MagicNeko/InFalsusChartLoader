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
        internal const uint MagicMask = 0xFFFF0000u;
        internal const uint MagicTag = 0x49460000u;
        internal const int SlotCapacity = 512;
        private const int SlotMask = SlotCapacity - 1;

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

        [StructLayout(LayoutKind.Sequential, Size = 32)]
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
        private static byte[] _vsUvFirstDxbc;
        private static byte[] _vsPosFirstDxbc;
        private static readonly Dictionary<CompiledShader, IntPtr> PsCache = new();
        private static readonly Dictionary<IntPtr, IntPtr> CbByContext = new();
        private static readonly List<IntPtr> RetiredCom = new();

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

            var hook = new NativeHook<DrawInstancedFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, void>)&DrawInstancedDetour,
            };
            byte[] before = Hooks.Prologue(target);
            hook.Attach();
            if (!Hooks.Patched(target, before)) return false;

            _drawHook = hook;
            _drawTramp = hook.Trampoline;
            return true;
        }

        internal static void Uninstall()
        {
            _drawHook?.Detach();
            _drawHook = null;
            _drawTramp = null;

            lock (ResourceLock)
            {
                ReleaseAllLocked();
                DrainRetiredLocked();
            }
        }

        internal static int StageSlot(CompiledShader shader, in ShaderParams parameters)
        {
            int idx = (_nextSlot++) & SlotMask;
            Slots[idx].Params = parameters;
            Volatile.Write(ref Slots[idx].Shader, shader);
            return idx;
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
                if (D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0, IntPtr.Zero, 0, 7,
                                      out dev, out _, out ctx) != 0 || ctx == IntPtr.Zero)
                    return IntPtr.Zero;

                IntPtr* vtbl = *(IntPtr**)ctx;
                return vtbl[21];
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
            if (vertexCount != 3 || (instanceCount & MagicMask) != MagicTag)
            {
                _drawTramp(ctx, vertexCount, instanceCount, startVertex, startInstance);
                return;
            }

            int idx = (int)(instanceCount & SlotMask);
            CompiledShader shader = Volatile.Read(ref Slots[idx].Shader);
            if (shader == null)
            {
                _drawTramp(ctx, 3, 1, 0, 0);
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
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, void>)vtbl[3])(ctx, &dev);
                if (dev == IntPtr.Zero) return;

                if (!TryAcquireResources(dev, ctx, shader, out IntPtr vs, out IntPtr ps, out IntPtr cb))
                    return;

                uint nVp = 1;
                D3D11Viewport vp = default;
                ((delegate* unmanaged[Stdcall]<IntPtr, uint*, D3D11Viewport*, void>)vtbl[95])(ctx, &nVp, &vp);
                if (nVp >= 1 && vp.Width > 0f && vp.Height > 0f)
                {
                    parameters.ResX = vp.Width;
                    parameters.ResY = vp.Height;
                }

                D3D11MappedSubresource mapped = default;
                int mapHr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, D3D11MappedSubresource*, int>)vtbl[14])(
                    ctx, cb, 0, 4, 0, &mapped);
                if (mapHr == 0 && mapped.Data != IntPtr.Zero)
                {
                    *(ShaderParams*)mapped.Data = parameters;
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)vtbl[15])(ctx, cb, 0);
                }

                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, IntPtr, IntPtr, void>)vtbl[76])(ctx, &oldVs, IntPtr.Zero, IntPtr.Zero);
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, IntPtr, IntPtr, void>)vtbl[74])(ctx, &oldPs, IntPtr.Zero, IntPtr.Zero);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)vtbl[77])(ctx, 0, 1, &oldCb);

                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)vtbl[11])(ctx, vs, IntPtr.Zero, 0);
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)vtbl[9])(ctx, ps, IntPtr.Zero, 0);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)vtbl[16])(ctx, 0, 1, &cb);
                swapped = true;

                _drawTramp(ctx, 3, 1, 0, 0);
                drawn = true;
            }
            catch
            {
            }
            finally
            {
                if (swapped)
                {
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)vtbl[11])(ctx, oldVs, IntPtr.Zero, 0);
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)vtbl[9])(ctx, oldPs, IntPtr.Zero, 0);
                    ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)vtbl[16])(ctx, 0, 1, &oldCb);
                }
                if (!drawn) _drawTramp(ctx, 3, 1, 0, 0);
                ReleaseCom(oldVs);
                ReleaseCom(oldPs);
                ReleaseCom(oldCb);
                ReleaseCom(dev);
            }
        }

        private static bool TryAcquireResources(IntPtr dev, IntPtr ctx, CompiledShader shader,
                                                out IntPtr vs, out IntPtr ps, out IntPtr cb)
        {
            vs = ps = cb = IntPtr.Zero;

            lock (ResourceLock)
            {
                if (_device != dev)
                {
                    ReleaseAllLocked();
                    _device = dev;
                }

                IntPtr* devVtbl = *(IntPtr**)dev;

                if (_vsUvFirst == IntPtr.Zero)
                    _vsUvFirst = CreateVertexShader(dev, devVtbl, _vsUvFirstDxbc);
                if (_vsPosFirst == IntPtr.Zero)
                    _vsPosFirst = CreateVertexShader(dev, devVtbl, _vsPosFirstDxbc);

                vs = shader.UvFirst ? _vsUvFirst : _vsPosFirst;
                if (vs == IntPtr.Zero) return false;

                if (!PsCache.TryGetValue(shader, out ps))
                {
                    ps = CreatePixelShader(dev, devVtbl, shader.Dxbc);
                    PsCache[shader] = ps;
                }
                if (ps == IntPtr.Zero) return false;

                if (!CbByContext.TryGetValue(ctx, out cb))
                {
                    cb = CreateDynamicConstantBuffer(dev, devVtbl);
                    if (cb != IntPtr.Zero) CbByContext[ctx] = cb;
                }
                return cb != IntPtr.Zero;
            }
        }

        private static IntPtr CreateVertexShader(IntPtr dev, IntPtr* devVtbl, byte[] dxbc)
        {
            if (dxbc == null || dxbc.Length == 0) return IntPtr.Zero;
            IntPtr shader = IntPtr.Zero;
            fixed (byte* p = dxbc)
            {
                int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, nuint, IntPtr, IntPtr*, int>)devVtbl[12])(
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
                int hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte*, nuint, IntPtr, IntPtr*, int>)devVtbl[15])(
                    dev, p, (nuint)dxbc.Length, IntPtr.Zero, &shader);
                return hr == 0 ? shader : IntPtr.Zero;
            }
        }

        private static IntPtr CreateDynamicConstantBuffer(IntPtr dev, IntPtr* devVtbl)
        {
            var desc = new D3D11BufferDesc
            {
                ByteWidth = 32,
                Usage = 2,
                BindFlags = 4,
                CpuAccessFlags = 0x10000,
                MiscFlags = 0,
                StructureByteStride = 0,
            };
            IntPtr buf = IntPtr.Zero;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, D3D11BufferDesc*, IntPtr, IntPtr*, int>)devVtbl[3])(
                dev, &desc, IntPtr.Zero, &buf);
            return hr == 0 ? buf : IntPtr.Zero;
        }

        private static void ReleaseAllLocked()
        {
            ReleaseCom(_vsUvFirst); _vsUvFirst = IntPtr.Zero;
            ReleaseCom(_vsPosFirst); _vsPosFirst = IntPtr.Zero;
            foreach (IntPtr ps in PsCache.Values) ReleaseCom(ps);
            PsCache.Clear();
            foreach (IntPtr cb in CbByContext.Values) ReleaseCom(cb);
            CbByContext.Clear();
            _device = IntPtr.Zero;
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
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[2])(com);
        }
    }
}
