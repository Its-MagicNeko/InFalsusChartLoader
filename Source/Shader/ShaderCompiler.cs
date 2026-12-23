using System;
using System.Collections.Generic;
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

        private const uint D3DCompileOptLevel3 = 1u << 15;
        private const uint D3DNamePosition = 1;
        private const int VtblUnknownRelease = 2;
        private const int VtblBlobGetBufferPointer = 3;
        private const int VtblBlobGetBufferSize = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct DxbcHeader
        {
            internal uint FourCc;
            internal fixed byte Digest[16];
            internal ushort Major;
            internal ushort Minor;
            internal uint TotalSize;
            internal uint ChunkCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DxbcChunkHeader
        {
            internal byte C0;
            internal byte C1;
            internal byte C2;
            internal byte C3;
            internal uint ChunkSize;
            internal uint ElementCount;
            internal uint Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DxbcSignatureElement
        {
            internal uint NameOffset;
            internal uint SemanticIndex;
            internal uint SystemValueType;
            internal uint ComponentType;
            internal uint Register;
            internal byte Mask;
            internal byte ReadWriteMask;
            internal ushort Unused;
        }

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
        private static readonly object CacheLock = new();
        private static readonly Dictionary<(bool IsHlsl, string Source), CompiledShader> ShaderCache = new();
        private static delegate* unmanaged[Cdecl]<byte*, nuint, byte**, nuint*, int> _glslToHlsl;
        private static delegate* unmanaged[Cdecl]<byte*, nuint, void> _freeBuf;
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

        internal static bool CompilePixelShader(string source, bool isHlsl, out CompiledShader shader, out string error)
        {
            error = null;
            var key = (isHlsl, source);
            lock (CacheLock)
            {
                if (ShaderCache.TryGetValue(key, out shader)) return true;
            }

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

            if (!CompileHlsl(hlsl, "ps_5_0", out byte[] dxbc, out error))
                return false;

            if (!TryIsUvFirstInput(dxbc, out bool uvFirst))
            {
                error = "compiled shader has no input signature";
                return false;
            }

            shader = new CompiledShader(dxbc, uvFirst);
            lock (CacheLock)
            {
                ShaderCache[key] = shader;
            }
            return true;
        }

        internal static bool CompileVertexShader(string hlsl, out byte[] dxbc, out string error) =>
            CompileHlsl(hlsl, "vs_5_0", out dxbc, out error);

        /// <summary>Inspects the DXBC input signature to determine whether register 0 is UV rather than SV_Position.</summary>
        private static bool TryIsUvFirstInput(byte[] dxbc, out bool uvFirst)
        {
            uvFirst = false;
            if (dxbc == null || dxbc.Length < sizeof(DxbcHeader)) return false;

            fixed (byte* p = dxbc)
            {
                var header = (DxbcHeader*)p;
                int tableEnd = sizeof(DxbcHeader) + (int)header->ChunkCount * sizeof(int);
                if (tableEnd < sizeof(DxbcHeader) || tableEnd > dxbc.Length) return false;

                int* offsets = (int*)(p + sizeof(DxbcHeader));
                for (uint i = 0; i < header->ChunkCount; i++)
                {
                    int off = offsets[i];
                    if (off < 0 || off + sizeof(DxbcChunkHeader) > dxbc.Length) continue;
                    var chunk = (DxbcChunkHeader*)(p + off);
                    if (chunk->C0 != (byte)'I' || chunk->C1 != (byte)'S' || chunk->C2 != (byte)'G' || chunk->C3 != (byte)'N')
                        continue;

                    int elemBase = off + sizeof(DxbcChunkHeader);
                    for (uint j = 0; j < chunk->ElementCount; j++)
                    {
                        int entryOff = elemBase + (int)j * sizeof(DxbcSignatureElement);
                        if (entryOff + sizeof(DxbcSignatureElement) > dxbc.Length) break;
                        var elem = (DxbcSignatureElement*)(p + entryOff);
                        if (elem->Register == 0)
                        {
                            uvFirst = elem->SystemValueType != D3DNamePosition;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>Extracts and loads the embedded GLSL translator eagerly during mod startup.</summary>
        internal static void Preload()
        {
            lock (NagaLock)
            {
                if (_glslToHlsl != null || _nagaError != null) return;

                try
                {
                    using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
                    if (stream == null)
                    {
                        _nagaError = "embedded GLSL compiler could not be opened";
                        return;
                    }

                    byte[] dllBytes;
                    using (var gz = new GZipStream(stream, CompressionMode.Decompress))
                    using (var ms = new MemoryStream())
                    {
                        gz.CopyTo(ms);
                        dllBytes = ms.ToArray();
                    }

                    string tempDir = Path.GetTempPath();
                    string fileName = $"ifcl_naga_{Hash64(dllBytes):x16}.dll";
                    string path = Path.Combine(tempDir, fileName);

                    foreach (string old in Directory.GetFiles(tempDir, "ifcl_naga_*"))
                    {
                        if (string.Equals(Path.GetFileName(old), fileName, StringComparison.OrdinalIgnoreCase)) continue;
                        try { File.Delete(old); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            Diagnostics.Info($"stale GLSL compiler in use: {Path.GetFileName(old)}");
                        }
                    }

                    if (!File.Exists(path) || new FileInfo(path).Length != dllBytes.Length)
                    {
                        string tmp = $"{path}.{Environment.ProcessId}.tmp";
                        try
                        {
                            File.WriteAllBytes(tmp, dllBytes);
                            File.Move(tmp, path, overwrite: true);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            try { File.Delete(tmp); }
                            catch (IOException de) { Diagnostics.Warn($"temp cleanup failed: {Diagnostics.Describe(de)}"); }
                            if (!File.Exists(path) || new FileInfo(path).Length != dllBytes.Length)
                            {
                                _nagaError = $"GLSL compiler could not be extracted: {Diagnostics.Describe(ex)}";
                                return;
                            }
                        }
                    }

                    IntPtr lib = LoadLibraryW(path);
                    if (lib == IntPtr.Zero)
                    {
                        _nagaError = "GLSL compiler library failed to load";
                        return;
                    }

                    IntPtr proc = GetProcAddress(lib, "ifcl_glsl_to_hlsl");
                    IntPtr free = GetProcAddress(lib, "ifcl_free_buf");
                    if (proc == IntPtr.Zero || free == IntPtr.Zero)
                    {
                        _nagaError = "GLSL compiler export could not be found";
                        return;
                    }

                    _glslToHlsl = (delegate* unmanaged[Cdecl]<byte*, nuint, byte**, nuint*, int>)proc;
                    _freeBuf = (delegate* unmanaged[Cdecl]<byte*, nuint, void>)free;
                }
                catch (Exception e)
                {
                    _nagaError = $"GLSL compiler init failed: {Diagnostics.Describe(e)}";
                }
            }
        }

        private static bool TranslateGlsl(string glsl, out string hlsl, out string error)
        {
            hlsl = null;
            error = null;
            if (_glslToHlsl == null || _freeBuf == null)
            {
                error = _nagaError ?? "GLSL compiler is not loaded";
                return false;
            }

            byte[] src = Encoding.UTF8.GetBytes(glsl);
            byte* outPtr = null;
            nuint outLen = 0;
            try
            {
                int rc;
                fixed (byte* pSrc = src)
                    rc = _glslToHlsl(pSrc, (nuint)src.Length, &outPtr, &outLen);

                string text = outPtr != null && outLen > 0
                    ? Encoding.UTF8.GetString(outPtr, (int)outLen)
                    : null;

                if (rc == 0)
                {
                    hlsl = text ?? string.Empty;
                    return true;
                }

                error = !string.IsNullOrWhiteSpace(text) ? text.Trim() : $"GLSL translation failed ({rc})";
                return false;
            }
            finally
            {
                if (outPtr != null && outLen > 0)
                    _freeBuf(outPtr, outLen);
            }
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
                                    pEntry, pProfile, D3DCompileOptLevel3, 0, out code, out errs);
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
            var getPtr = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)vtbl[VtblBlobGetBufferPointer];
            var getSize = (delegate* unmanaged[Stdcall]<IntPtr, nuint>)vtbl[VtblBlobGetBufferSize];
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
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[VtblUnknownRelease])(com);
        }
    }
}
