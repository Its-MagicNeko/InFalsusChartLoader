using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace InFalsusChartLoader
{
    /// <summary>Compiles GLSL (via embedded naga) and HLSL shaders into DXBC bytecode.</summary>
    internal static unsafe class ShaderCompiler
    {
        private const string ResourceName = "ifcl_naga.dll.gz";

        private const string GlslPreamble =
            "#version 450\n" +
            "layout(location = 0) in vec2 uv;\n" +
            "layout(location = 0) out vec4 fragColor;\n" +
            "layout(set = 0, binding = 0, std140) uniform _IFCL_Params {\n" +
            "    vec2 u_resolution;\n" +
            "    float u_time;\n" +
            "    float u_value;\n" +
            "    float u_progress;\n" +
            "    float u_duration;\n" +
            "    float u_local_time;\n" +
            "    float _ifcl_pad;\n" +
            "};\n" +
            "layout(set = 0, binding = 1) uniform texture2D _ifcl_tex;\n" +
            "layout(set = 0, binding = 2) uniform sampler _ifcl_smp;\n" +
            "#define screenTexture sampler2D(_ifcl_tex, _ifcl_smp)\n" +
            "#line 1\n";

        private const string HlslPreamble =
            "cbuffer _IFCL_Params : register(b0) {\n" +
            "    float2 u_resolution;\n" +
            "    float u_time;\n" +
            "    float u_value;\n" +
            "    float u_progress;\n" +
            "    float u_duration;\n" +
            "    float u_local_time;\n" +
            "    float _ifcl_pad;\n" +
            "};\n" +
            "Texture2D<float4> screenTexture : register(t0);\n" +
            "SamplerState screenTexture_sampler : register(s0);\n" +
            "#line 1\n";

        private static readonly object NagaLock = new();
        private static delegate* unmanaged[Cdecl]<byte*, nuint, byte*, nuint, nuint*, byte*, nuint, nuint*, int> _glslToHlsl;
        private static string _nagaError;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string lpLibFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int D3DCompile(
            byte* pSrcData,
            nuint srcDataSize,
            byte* pSourceName,
            IntPtr pDefines,
            IntPtr pInclude,
            byte* pEntrypoint,
            byte* pTarget,
            uint flags1,
            uint flags2,
            out IntPtr ppCode,
            out IntPtr ppErrorMsgs);

        internal static bool CompilePixelShader(string source, bool isHlsl, out byte[] dxbc, out string error)
        {
            dxbc = null;
            error = null;

            string hlsl;
            if (isHlsl)
            {
                hlsl = HlslPreamble + source;
            }
            else
            {
                if (!TranslateGlsl(GlslPreamble + source, out hlsl, out error))
                    return false;
            }

            return CompileHlsl(hlsl, "ps_5_0", out dxbc, out error);
        }

        internal static bool CompileVertexShader(string hlsl, out byte[] dxbc, out string error) =>
            CompileHlsl(hlsl, "vs_5_0", out dxbc, out error);

        /// <summary>Returns false when the pixel shader binds SV_Position to input register 0.</summary>
        internal static bool IsUvFirstInput(byte[] dxbc)
        {
            if (dxbc == null || dxbc.Length < 32) return true;
            uint chunkCount = BitConverter.ToUInt32(dxbc, 28);
            for (uint i = 0; i < chunkCount; i++)
            {
                int pos = 32 + (int)i * 4;
                if (pos + 4 > dxbc.Length) break;
                int off = BitConverter.ToInt32(dxbc, pos);
                if (off < 0 || off + 16 > dxbc.Length) continue;
                if (dxbc[off] != (byte)'I' || dxbc[off + 1] != (byte)'S' || dxbc[off + 2] != (byte)'G' || dxbc[off + 3] != (byte)'N')
                    continue;

                uint elemCount = BitConverter.ToUInt32(dxbc, off + 8);
                for (uint j = 0; j < elemCount; j++)
                {
                    int entry = off + 16 + (int)j * 24;
                    if (entry + 24 > dxbc.Length) break;
                    uint sysVal = BitConverter.ToUInt32(dxbc, entry + 8);
                    uint reg = BitConverter.ToUInt32(dxbc, entry + 16);
                    if (reg == 0) return sysVal != 1;
                }
            }
            return true;
        }

        private static bool EnsureNaga(out string error)
        {
            if (_glslToHlsl != null) { error = null; return true; }
            if (_nagaError != null) { error = _nagaError; return false; }

            lock (NagaLock)
            {
                if (_glslToHlsl != null) { error = null; return true; }
                if (_nagaError != null) { error = _nagaError; return false; }

                try
                {
                    using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
                    if (stream == null)
                    {
                        _nagaError = "embedded GLSL compiler could not be opened";
                        error = _nagaError;
                        return false;
                    }

                    byte[] dllBytes;
                    using (var gz = new GZipStream(stream, CompressionMode.Decompress))
                    using (var ms = new MemoryStream())
                    {
                        gz.CopyTo(ms);
                        dllBytes = ms.ToArray();
                    }

                    string path = Path.Combine(Path.GetTempPath(), $"ifcl_naga_{Hash64(dllBytes):x16}.dll");
                    if (!File.Exists(path) || new FileInfo(path).Length != dllBytes.Length)
                    {
                        try { File.WriteAllBytes(path, dllBytes); }
                        catch (IOException) { }
                    }

                    IntPtr lib = LoadLibraryW(path);
                    if (lib == IntPtr.Zero)
                    {
                        _nagaError = "GLSL compiler library failed to load";
                        error = _nagaError;
                        return false;
                    }

                    IntPtr proc = GetProcAddress(lib, "ifcl_glsl_to_hlsl");
                    if (proc == IntPtr.Zero)
                    {
                        _nagaError = "GLSL compiler export could not be found";
                        error = _nagaError;
                        return false;
                    }

                    _glslToHlsl = (delegate* unmanaged[Cdecl]<byte*, nuint, byte*, nuint, nuint*, byte*, nuint, nuint*, int>)proc;
                    error = null;
                    return true;
                }
                catch (Exception e)
                {
                    _nagaError = $"GLSL compiler init failed: {Diagnostics.Describe(e)}";
                    error = _nagaError;
                    return false;
                }
            }
        }

        private static bool TranslateGlsl(string glsl, out string hlsl, out string error)
        {
            hlsl = null;
            error = null;
            if (!EnsureNaga(out error)) return false;

            byte[] src = Encoding.UTF8.GetBytes(glsl);
            byte[] outBuf = new byte[Math.Max(8192, src.Length * 4)];
            byte[] errBuf = new byte[4096];

            for (int attempt = 0; attempt < 2; attempt++)
            {
                nuint outLen = 0;
                nuint errLen = 0;
                int rc;
                fixed (byte* pSrc = src)
                fixed (byte* pOut = outBuf)
                fixed (byte* pErr = errBuf)
                {
                    rc = _glslToHlsl(pSrc, (nuint)src.Length, pOut, (nuint)outBuf.Length, &outLen,
                                     pErr, (nuint)errBuf.Length, &errLen);
                }

                if (rc == 0)
                {
                    hlsl = Encoding.UTF8.GetString(outBuf, 0, (int)outLen);
                    return true;
                }

                if (rc == 1 && attempt == 0 && outLen > 0)
                {
                    outBuf = new byte[(int)outLen];
                    continue;
                }

                error = errLen > 0
                    ? Encoding.UTF8.GetString(errBuf, 0, (int)Math.Min(errLen, (nuint)errBuf.Length)).Trim()
                    : $"GLSL translation failed ({rc})";
                return false;
            }

            error = "GLSL output buffer overflow";
            return false;
        }

        private static bool CompileHlsl(string hlsl, string target, out byte[] dxbc, out string error)
        {
            dxbc = null;
            error = null;

            byte[] src = Encoding.UTF8.GetBytes(hlsl);
            byte[] entry = Encoding.ASCII.GetBytes("main\0");
            byte[] profile = Encoding.ASCII.GetBytes(target + "\0");
            byte[] name = Encoding.ASCII.GetBytes("shader\0");

            IntPtr code = IntPtr.Zero;
            IntPtr errs = IntPtr.Zero;
            try
            {
                int hr;
                fixed (byte* pSrc = src)
                fixed (byte* pEntry = entry)
                fixed (byte* pProfile = profile)
                fixed (byte* pName = name)
                {
                    hr = D3DCompile(pSrc, (nuint)src.Length, pName, IntPtr.Zero, IntPtr.Zero,
                                    pEntry, pProfile, 1u << 15, 0, out code, out errs);
                }

                if (hr != 0 || code == IntPtr.Zero)
                {
                    string msg = ReadBlobText(errs);
                    error = string.IsNullOrWhiteSpace(msg)
                        ? $"HLSL compile failed (0x{hr:X8})"
                        : msg.Trim();
                    return false;
                }

                dxbc = ReadBlobBytes(code);
                return dxbc != null && dxbc.Length > 0;
            }
            catch (Exception e)
            {
                error = $"HLSL compile failed: {Diagnostics.Describe(e)}";
                return false;
            }
            finally
            {
                ReleaseCom(code);
                ReleaseCom(errs);
            }
        }

        private static byte[] ReadBlobBytes(IntPtr blob)
        {
            if (blob == IntPtr.Zero) return null;
            IntPtr* vtbl = *(IntPtr**)blob;
            var getPtr = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)vtbl[3];
            var getSize = (delegate* unmanaged[Stdcall]<IntPtr, nuint>)vtbl[4];
            IntPtr ptr = getPtr(blob);
            int size = (int)getSize(blob);
            if (ptr == IntPtr.Zero || size <= 0) return null;
            var bytes = new byte[size];
            Marshal.Copy(ptr, bytes, 0, size);
            return bytes;
        }

        private static string ReadBlobText(IntPtr blob)
        {
            byte[] bytes = ReadBlobBytes(blob);
            return bytes == null ? null : Encoding.UTF8.GetString(bytes).TrimEnd('\0');
        }

        private static ulong Hash64(byte[] data)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < data.Length; i++) h = (h ^ data[i]) * 1099511628211UL;
            return h;
        }

        private static void ReleaseCom(IntPtr com)
        {
            if (com == IntPtr.Zero) return;
            IntPtr* vtbl = *(IntPtr**)com;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[2])(com);
        }
    }
}
