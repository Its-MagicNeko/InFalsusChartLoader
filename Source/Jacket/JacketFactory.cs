using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Builds Unity textures, materials, masked pack art, and sentinel AssetReferences.</summary>
    internal static unsafe class JacketFactory
    {
        private const int MethodsWalkLimit = 4096;

        private static readonly string[] ShaderNames = { "Unlit/Texture", "Sprites/Default", "UI/Default" };
        private static readonly string[] TextureCtorWanted = { "Int32", "Int32", "TextureFormat", "Boolean", "Boolean" };
        private static readonly string[] LoadRawWanted = { "IntPtr", "Int32" };
        private static readonly string[] MaterialShaderWanted = { "Shader" };
        private static readonly string[] MaterialCopyWanted = { "Material" };
        private static readonly string[] RenderTextureCtorWanted = { "Int32", "Int32", "Int32", "RenderTextureFormat" };

        private static IntPtr _textureClass;
        private static IntPtr _materialClass;
        private static IntPtr _shaderClass;
        private static IntPtr _renderTextureClass;
        private static IntPtr _graphicsClass;

        private static IntPtr _objectDestroy;
        private static IntPtr _texLoadRaw;
        private static IntPtr _texApply;
        private static IntPtr _texGetWidth;
        private static IntPtr _texReadPixels;
        private static IntPtr _texGetPixels32;
        private static IntPtr _matSetMainTexture;
        private static IntPtr _matGetMainTexture;
        private static IntPtr _matCtorShader;
        private static IntPtr _matCtorCopy;
        private static IntPtr _rtGetActive;
        private static IntPtr _rtSetActive;
        private static IntPtr _rtCtor;
        private static IntPtr _graphicsBlit;
        private static IntPtr _cachedShader;
        private static IntPtr _cachedShaderHandle;

        private static int _rgba32Format = int.MinValue;
        private static int _rtDefaultFormat = int.MinValue;
        private static int _atlasStandalone = int.MinValue;
        private static int _assetGuidOffset = int.MinValue;
        private static int _cachedPtrOffset = int.MinValue;
        private static bool _resolved;

        private static readonly Dictionary<(IntPtr, int, int), byte[]> AlphaMasks = new();
        private static readonly Dictionary<string, IntPtr> Built = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, (Png.Image Image, string Reason)> Decoded =
            new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, IntPtr> Methods = new(StringComparer.Ordinal);

        private static bool Resolve()
        {
            if (_resolved) return true;

            _textureClass = Require("UnityEngine.Texture2D");
            _materialClass = Require("UnityEngine.Material");
            _shaderClass = Require("UnityEngine.Shader");

            IntPtr objectClass = InteropTypeIndex.ResolveOptional("UnityEngine.Object");
            if (objectClass != IntPtr.Zero)
            {
                IL2CPP.il2cpp_runtime_class_init(objectClass);
                _objectDestroy = Entry(objectClass, "Destroy", 1);
            }

            if (_textureClass != IntPtr.Zero)
            {
                _texLoadRaw = MethodBySignature(_textureClass, "LoadRawTextureData", LoadRawWanted);
                _texApply = Entry(_textureClass, "Apply", 2);
                _texGetWidth = Entry(_textureClass, "get_width", 0);
                _texReadPixels = Entry(_textureClass, "ReadPixels", 4);
                _texGetPixels32 = Entry(_textureClass, "GetPixels32", 0);
            }

            if (_materialClass != IntPtr.Zero)
            {
                _matSetMainTexture = Entry(_materialClass, "set_mainTexture", 1);
                _matGetMainTexture = Entry(_materialClass, "get_mainTexture", 0);
                _matCtorShader = MethodBySignature(_materialClass, ".ctor", MaterialShaderWanted);
                _matCtorCopy = MethodBySignature(_materialClass, ".ctor", MaterialCopyWanted);
            }

            _resolved = _textureClass != IntPtr.Zero && _materialClass != IntPtr.Zero && _shaderClass != IntPtr.Zero;
            return _resolved;
        }

        private static bool ResolveMaskMethods(out string reason)
        {
            reason = null;
            if (_rtCtor != IntPtr.Zero) return true;

            if (_renderTextureClass == IntPtr.Zero) _renderTextureClass = Require("UnityEngine.RenderTexture");
            if (_graphicsClass == IntPtr.Zero) _graphicsClass = Require("UnityEngine.Graphics");
            if (_renderTextureClass == IntPtr.Zero || _graphicsClass == IntPtr.Zero) return false;

            IntPtr rtGetActive = Entry(_renderTextureClass, "get_active", 0);
            IntPtr rtSetActive = Entry(_renderTextureClass, "set_active", 1);
            IntPtr rtCtor = MethodBySignature(_renderTextureClass, ".ctor", RenderTextureCtorWanted);
            IntPtr graphicsBlit = Entry(_graphicsClass, "Blit", 4);

            if (rtGetActive == IntPtr.Zero || rtSetActive == IntPtr.Zero || graphicsBlit == IntPtr.Zero ||
                _texReadPixels == IntPtr.Zero || _texGetPixels32 == IntPtr.Zero)
            {
                reason = "the pack picture's alpha readback methods could not be found";
                return false;
            }
            if (rtCtor == IntPtr.Zero)
            {
                reason = "the alpha render target constructor could not be found";
                return false;
            }

            _rtGetActive = rtGetActive;
            _rtSetActive = rtSetActive;
            _rtCtor = rtCtor;
            _graphicsBlit = graphicsBlit;
            return true;
        }

        private static IntPtr Require(string fullName)
        {
            IntPtr klass = InteropTypeIndex.ResolveOptional(fullName);
            if (klass != IntPtr.Zero)
            {
                IL2CPP.il2cpp_runtime_class_init(klass);
                return klass;
            }

            Diagnostics.Error($"{fullName}: no class to ask in this build");
            return IntPtr.Zero;
        }

        internal static IntPtr Build(string pngPath, out string reason) => Build(pngPath, "jacket", out reason);

        internal static IntPtr Build(string pngPath, string what, out string reason)
        {
            reason = null;
            string key = what + "\n" + pngPath;
            if (Built.TryGetValue(key, out IntPtr known)) return known;

            IntPtr material = BuildUncached(pngPath, what, out reason);
            if (material != IntPtr.Zero) Built[key] = material;
            return material;
        }

        internal static IntPtr Forget(string pngPath, string what)
        {
            string key = what + "\n" + pngPath;
            if (!Built.TryGetValue(key, out IntPtr material)) return IntPtr.Zero;
            Built.Remove(key);
            return material;
        }

        internal static bool Release(IntPtr material)
        {
            if (material == IntPtr.Zero) return false;
            IntPtr texture = MainTexture(material, out _);
            Destroy(material);
            if (texture != IntPtr.Zero) Destroy(texture);
            return true;
        }

        internal static void ReleaseMaterial(IntPtr material)
        {
            if (material != IntPtr.Zero) Destroy(material);
        }

        internal static void ReleaseTexture(IntPtr texture)
        {
            if (texture != IntPtr.Zero) Destroy(texture);
        }

        internal static void ReleaseObject(IntPtr obj)
        {
            if (obj != IntPtr.Zero) Destroy(obj);
        }

        private static void Destroy(IntPtr instance)
        {
            if (_objectDestroy == IntPtr.Zero) return;

            try
            {
                IntPtr* args = stackalloc IntPtr[1];
                args[0] = instance;
                IntPtr raised = IntPtr.Zero;
                IL2CPP.il2cpp_runtime_invoke(_objectDestroy, IntPtr.Zero, (void**)args, ref raised);
                if (raised != IntPtr.Zero)
                    Diagnostics.Warn($"an old picture could not be destroyed: {Raised.Text(raised)}");
            }
            catch (Exception e)
            {
                Diagnostics.Warn($"an old picture could not be destroyed: {Diagnostics.Describe(e)}");
            }
        }

        internal static void Predecode(ICollection<string> paths)
        {
            var todo = new List<string>(paths.Count);
            foreach (string path in paths)
                if (!string.IsNullOrEmpty(path) && !Decoded.ContainsKey(path))
                    todo.Add(path);

            if (todo.Count == 0) return;

            var results = new (Png.Image Image, string Reason)[todo.Count];
            Parallel.For(0, todo.Count, ModCore.ParallelOptions, i =>
            {
                Png.Image image = ReadPng(todo[i], out string reason);
                results[i] = (image, reason);
            });

            for (int i = 0; i < todo.Count; i++)
                Decoded[todo[i]] = results[i];
        }

        internal static Png.Image DecodePng(string path, out string reason)
        {
            if (path != null && Decoded.TryGetValue(path, out (Png.Image Image, string Reason) cached))
            {
                reason = cached.Reason;
                return cached.Image;
            }

            reason = null;
            return null;
        }

        internal static void ClearDecoded() => Decoded.Clear();

        internal static bool HasBuilt(string pngPath, string what) => Built.ContainsKey(what + "\n" + pngPath);

        private static Png.Image ReadPng(string path, out string reason)
        {
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception e)
            {
#if DEBUG
                reason = $"{Path.GetFileName(path)} could not be read: {Diagnostics.Describe(e)}";
#else
                reason = null;
                _ = e;
#endif
                return null;
            }

            return Png.Decode(bytes, out reason);
        }

        private static IntPtr BuildUncached(string pngPath, string what, out string reason)
        {
            reason = null;
            if (!Resolve())
            {
#if DEBUG
                reason = "the game's texture and material types could not be found";
#endif
                return IntPtr.Zero;
            }

            Png.Image image = DecodePng(pngPath, out reason);
            if (image == null) return IntPtr.Zero;

            IntPtr texture = BuildTexture(image, out reason);
            if (texture == IntPtr.Zero) return IntPtr.Zero;

            IntPtr material = BuildMaterial(texture, out reason);
            if (material == IntPtr.Zero)
            {
                ReleaseTexture(texture);
                return IntPtr.Zero;
            }

            Diagnostics.Info($"{what} '{Path.GetFileName(pngPath)}' ready ({image.Width}x{image.Height})");
            return material;
        }

        internal static IntPtr BuildFromTexture(IntPtr texture, string what, out string reason)
        {
            reason = null;
            if (!Resolve())
            {
#if DEBUG
                reason = "the game's texture and material types could not be found";
#endif
                return IntPtr.Zero;
            }

            IntPtr material = BuildMaterial(texture, out reason);
            if (material != IntPtr.Zero) Diagnostics.Info($"{what} material built over its own texture");
            return material;
        }

        private static int Rgba32Format()
        {
            if (_rgba32Format == int.MinValue)
                _rgba32Format = FieldResolver.EnumValue("UnityEngine.TextureFormat", "RGBA32");
            return _rgba32Format;
        }

        internal static int RenderTextureDefaultFormat()
        {
            if (_rtDefaultFormat == int.MinValue)
                _rtDefaultFormat = FieldResolver.EnumValue("UnityEngine.RenderTextureFormat", "Default");
            return _rtDefaultFormat;
        }

        private static IntPtr CreateEmptyTexture(int width, int height, out string reason)
        {
            reason = null;
            IntPtr texture = IL2CPP.il2cpp_object_new(_textureClass);
            if (texture == IntPtr.Zero)
            {
#if DEBUG
                reason = "the jacket's texture could not be created";
#endif
                return IntPtr.Zero;
            }

            IntPtr constructor = MethodBySignature(_textureClass, ".ctor", TextureCtorWanted);
            if (constructor == IntPtr.Zero)
            {
#if DEBUG
                reason = "Texture2D's constructor could not be found";
#endif
                return IntPtr.Zero;
            }

            int format = Rgba32Format();
            if (format < 0) return IntPtr.Zero;

            int w = width, h = height;
            byte mipChain = 0, linear = 0;

            IntPtr* ctorArgs = stackalloc IntPtr[5];
            ctorArgs[0] = (IntPtr)(&w);
            ctorArgs[1] = (IntPtr)(&h);
            ctorArgs[2] = (IntPtr)(&format);
            ctorArgs[3] = (IntPtr)(&mipChain);
            ctorArgs[4] = (IntPtr)(&linear);
            if (!Invoke(constructor, texture, ctorArgs, 5, out reason)) return IntPtr.Zero;

            if (IsKnownToHaveNoNativeObject(texture))
            {
#if DEBUG
                reason = "Texture2D's constructor returned but the texture has no native object";
#endif
                return IntPtr.Zero;
            }

            int built = WidthOf(texture);
            if (built != width)
            {
#if DEBUG
                reason = $"Texture2D's constructor returned but the texture reports {built} pixels wide instead of {width}";
#endif
                return IntPtr.Zero;
            }

            return texture;
        }

        private static IntPtr BuildTexture(Png.Image image, out string reason)
        {
            IntPtr texture = CreateEmptyTexture(image.Width, image.Height, out reason);
            if (texture == IntPtr.Zero) return IntPtr.Zero;

            if (_texLoadRaw == IntPtr.Zero)
            {
#if DEBUG
                reason = "Texture2D.LoadRawTextureData could not be found";
#endif
                ReleaseTexture(texture);
                return IntPtr.Zero;
            }

            fixed (byte* src = image.Rgba)
            {
                IntPtr dataPtr = (IntPtr)src;
                int size = image.Rgba.Length;
                IntPtr* args = stackalloc IntPtr[2];
                args[0] = (IntPtr)(&dataPtr);
                args[1] = (IntPtr)(&size);
                if (!Invoke(_texLoadRaw, texture, args, 2, out reason))
                {
                    ReleaseTexture(texture);
                    return IntPtr.Zero;
                }
            }

            if (_texApply == IntPtr.Zero)
            {
#if DEBUG
                reason = "Texture2D.Apply could not be found";
#endif
                ReleaseTexture(texture);
                return IntPtr.Zero;
            }

            byte updateMipmaps = 0, makeNoLongerReadable = 1;
            IntPtr* applyArgs = stackalloc IntPtr[2];
            applyArgs[0] = (IntPtr)(&updateMipmaps);
            applyArgs[1] = (IntPtr)(&makeNoLongerReadable);
            if (!Invoke(_texApply, texture, applyArgs, 2, out reason))
            {
                ReleaseTexture(texture);
                return IntPtr.Zero;
            }

            return texture;
        }

        private static IntPtr BuildMaterial(IntPtr texture, out string reason)
        {
            reason = null;

            IntPtr shader = ResolveShader();
            if (shader == IntPtr.Zero) Diagnostics.Warn("no shader could be found for the jacket material");

            IntPtr material = IL2CPP.il2cpp_object_new(_materialClass);
            if (material == IntPtr.Zero || _matCtorShader == IntPtr.Zero)
            {
#if DEBUG
                reason = "Material could not be created";
#endif
                return IntPtr.Zero;
            }

            IntPtr* ctorArgs = stackalloc IntPtr[1];
            ctorArgs[0] = shader;
            if (!Invoke(_matCtorShader, material, ctorArgs, 1, out reason)) return IntPtr.Zero;

            if (IsKnownToHaveNoNativeObject(material)) return IntPtr.Zero;
            if (_matSetMainTexture == IntPtr.Zero)
            {
                ReleaseMaterial(material);
                return IntPtr.Zero;
            }

            IntPtr* textureArgs = stackalloc IntPtr[1];
            textureArgs[0] = texture;
            if (!Invoke(_matSetMainTexture, material, textureArgs, 1, out reason))
            {
                ReleaseMaterial(material);
                return IntPtr.Zero;
            }

            return material;
        }

        private static IntPtr ResolveShader()
        {
            if (IsAlive(_cachedShader)) return _cachedShader;
            if (_cachedShaderHandle != IntPtr.Zero)
            {
                IL2CPP.il2cpp_gchandle_free(_cachedShaderHandle);
                _cachedShaderHandle = IntPtr.Zero;
                _cachedShader = IntPtr.Zero;
            }

            IntPtr find = Entry(_shaderClass, "Find", 1);
            if (find == IntPtr.Zero) return IntPtr.Zero;

            IntPtr* findArgs = stackalloc IntPtr[1];
            foreach (string name in ShaderNames)
            {
                findArgs[0] = IL2CPP.ManagedStringToIl2Cpp(name);
                if (findArgs[0] == IntPtr.Zero) continue;

                IntPtr raised = IntPtr.Zero;
                IntPtr found = IL2CPP.il2cpp_runtime_invoke(find, IntPtr.Zero, (void**)findArgs, ref raised);
                if (raised == IntPtr.Zero && found != IntPtr.Zero && Memory.LooksLikeObject(found))
                {
                    _cachedShader = found;
                    _cachedShaderHandle = IL2CPP.il2cpp_gchandle_new(found, false);
                    return found;
                }
            }

            return IntPtr.Zero;
        }

        internal static IntPtr CloneFrom(IntPtr source, out string reason)
        {
            reason = null;
            if (!Resolve() || !Memory.LooksLikeObject(source) || _matCtorCopy == IntPtr.Zero)
            {
                reason = "the material could not be cloned";
                return IntPtr.Zero;
            }

            IntPtr material = IL2CPP.il2cpp_object_new(_materialClass);
            if (material == IntPtr.Zero) { reason = "the clone material could not be created"; return IntPtr.Zero; }

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = source;
            if (!Invoke(_matCtorCopy, material, args, 1, out reason)) return IntPtr.Zero;

            if (IsKnownToHaveNoNativeObject(material))
            {
                reason = "the clone returned but has no native object";
                return IntPtr.Zero;
            }

            return material;
        }

        internal static IntPtr MainTexture(IntPtr material, out string reason)
        {
            reason = null;
            if (!Resolve() || _matGetMainTexture == IntPtr.Zero)
            {
                reason = "Material.get_mainTexture could not be found";
                return IntPtr.Zero;
            }

            IntPtr raised = IntPtr.Zero;
            IntPtr texture = IL2CPP.il2cpp_runtime_invoke(_matGetMainTexture, material, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(texture))
            {
                reason = "the material's main texture could not be read";
                return IntPtr.Zero;
            }

            return texture;
        }

        internal static bool SetMainTexture(IntPtr material, IntPtr texture, out string reason)
        {
            reason = null;
            if (!Resolve() || _matSetMainTexture == IntPtr.Zero)
            {
                reason = "Material.set_mainTexture could not be found";
                return false;
            }

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = texture;
            return Invoke(_matSetMainTexture, material, args, 1, out reason);
        }

        /// <summary>Allocates a sentinel AssetReferenceT instance with a unique m_AssetGUID.</summary>
        internal static IntPtr CreateAssetReference(IntPtr refClass, string guid)
        {
            if (refClass == IntPtr.Zero) return IntPtr.Zero;

            if (_assetGuidOffset == int.MinValue)
                _assetGuidOffset = FieldResolver.Field("AssetReference", "m_AssetGUID");
            if (_assetGuidOffset < 0) return IntPtr.Zero;

            IntPtr obj = IL2CPP.il2cpp_object_new(refClass);
            if (obj == IntPtr.Zero) return IntPtr.Zero;

            IntPtr guidStr = IL2CPP.ManagedStringToIl2Cpp(guid);
            Memory.WritePtr(obj + _assetGuidOffset, guidStr);
            return obj;
        }

        /// <summary>Constructs an AtlasHandle using the game's own constructor.</summary>
        internal static uint MakeAtlasHandle(uint atlasIndex)
        {
            if (_atlasStandalone == int.MinValue)
                _atlasStandalone = FieldResolver.EnumValue("AtlasType", "Standalone");

            IntPtr ctor = GameSchema.AtlasHandleCtor;
            IntPtr code = GameSchema.CodeOf(ctor);
            if (code == IntPtr.Zero || _atlasStandalone < 0) return 0;

            uint handle = 0;
            var fn = (delegate* unmanaged[Cdecl]<uint*, uint, int, IntPtr, void>)code;
            fn(&handle, atlasIndex, _atlasStandalone, ctor);
            return handle;
        }

        /// <summary>Reads the highest representable AtlasHandle index from the game's own layout.</summary>
        internal static uint MaxAtlasIndex()
        {
            uint handle = MakeAtlasHandle(uint.MaxValue);
            IntPtr getIndex = GameSchema.AtlasHandleGetIndex;
            IntPtr code = GameSchema.CodeOf(getIndex);
            if (handle == 0 || code == IntPtr.Zero) return 0;

            var fn = (delegate* unmanaged[Cdecl]<uint*, IntPtr, uint>)code;
            return fn(&handle, getIndex);
        }

        internal static IntPtr BuildMaskedTexture(Png.Image image, IntPtr mask, out string reason)
        {
            reason = null;
            if (!Resolve()) { reason = "the game's texture types could not be found"; return IntPtr.Zero; }
            if (image == null) return IntPtr.Zero;

            byte[] alpha = ReadAlphaMask(mask, image.Width, image.Height, out reason);
            if (alpha == null) return IntPtr.Zero;

            var masked = new byte[image.Rgba.Length];
            Buffer.BlockCopy(image.Rgba, 0, masked, 0, masked.Length);

            int count = image.Width * image.Height;
            fixed (byte* dst = masked)
            fixed (byte* shape = alpha)
            {
                byte* a = dst + 3;
                for (int i = 0; i < count; i++, a += 4)
                    *a = (byte)((*a * shape[i] + 127) / 255);
            }

            return BuildTexture(new Png.Image { Width = image.Width, Height = image.Height, Rgba = masked }, out reason);
        }

        private static byte[] ReadAlphaMask(IntPtr mask, int width, int height, out string reason)
        {
            reason = null;
            var key = (mask, width, height);
            if (AlphaMasks.TryGetValue(key, out byte[] cached)) return cached;

            if (!ResolveMaskMethods(out reason)) return null;

            int rtFormat = RenderTextureDefaultFormat();
            if (rtFormat < 0) { reason = "RenderTextureFormat.Default could not be read"; return null; }

            IntPtr target = IntPtr.Zero;
            IntPtr readable = IntPtr.Zero;
            IntPtr previous = IntPtr.Zero;
            bool activeChanged = false;
            IntPtr* restore = stackalloc IntPtr[1];

            try
            {
                IntPtr raised = IntPtr.Zero;
                previous = IL2CPP.il2cpp_runtime_invoke(_rtGetActive, IntPtr.Zero, null, ref raised);
                if (raised != IntPtr.Zero) { reason = Raised.Text(raised); return null; }

                target = IL2CPP.il2cpp_object_new(_renderTextureClass);
                if (target == IntPtr.Zero) { reason = "the alpha render target could not be allocated"; return null; }

                int w = width, h = height, depth = 0;
                IntPtr* args = stackalloc IntPtr[4];
                args[0] = (IntPtr)(&w);
                args[1] = (IntPtr)(&h);
                args[2] = (IntPtr)(&depth);
                args[3] = (IntPtr)(&rtFormat);
                if (!Invoke(_rtCtor, target, args, 4, out reason)) return null;

                float* scale = stackalloc float[2];
                scale[0] = scale[1] = 1f;
                float* offset = stackalloc float[2];
                offset[0] = offset[1] = 0f;
                args[0] = mask;
                args[1] = target;
                args[2] = (IntPtr)scale;
                args[3] = (IntPtr)offset;
                if (!Invoke(_graphicsBlit, IntPtr.Zero, args, 4, out reason)) return null;

                readable = CreateEmptyTexture(width, height, out reason);
                if (readable == IntPtr.Zero) return null;

                args[0] = target;
                if (!Invoke(_rtSetActive, IntPtr.Zero, args, 1, out reason)) return null;
                activeChanged = true;

                float* rect = stackalloc float[4];
                rect[0] = rect[1] = 0f;
                rect[2] = width;
                rect[3] = height;
                int zero = 0;
                byte recalculate = 0;
                args[0] = (IntPtr)rect;
                args[1] = args[2] = (IntPtr)(&zero);
                args[3] = (IntPtr)(&recalculate);
                if (!Invoke(_texReadPixels, readable, args, 4, out reason)) return null;

                raised = IntPtr.Zero;
                IntPtr pixels = IL2CPP.il2cpp_runtime_invoke(_texGetPixels32, readable, null, ref raised);
                int count = width * height;
                if (raised != IntPtr.Zero || !Memory.LooksLikeObject(pixels) ||
                    RuntimeOffsets.ArrayLength(pixels) != count)
                {
                    reason = "the pack picture's alpha pixels could not be read";
                    return null;
                }

                var alpha = new byte[count];
                byte* rgba = (byte*)(pixels + RuntimeOffsets.ArrayDataOffset);
                fixed (byte* dst = alpha)
                {
                    for (int i = 0; i < count; i++)
                        dst[i] = rgba[i * 4 + 3];
                }

                AlphaMasks[key] = alpha;
                return alpha;
            }
            catch (Exception e)
            {
                reason = "the pack picture's alpha could not be baked: " + Diagnostics.Describe(e);
                return null;
            }
            finally
            {
                if (activeChanged)
                {
                    restore[0] = previous;
                    IntPtr raised = IntPtr.Zero;
                    IL2CPP.il2cpp_runtime_invoke(_rtSetActive, IntPtr.Zero, (void**)restore, ref raised);
                    if (raised != IntPtr.Zero)
                        Diagnostics.Error("the render target could not be restored: " + Raised.Text(raised));
                }
                ReleaseTexture(readable);
                ReleaseTexture(target);
            }
        }

        private static IntPtr Entry(IntPtr klass, string name, int parameters) =>
            IL2CPP.il2cpp_class_get_method_from_name(klass, name, parameters);

        private static IntPtr MethodBySignature(IntPtr klass, string methodName, string[] wanted)
        {
            string key = IL2CPP.il2cpp_class_get_name_(klass) + "." + methodName + ":" + string.Join(",", wanted);
            if (Methods.TryGetValue(key, out IntPtr known)) return known;

            IntPtr iter = IntPtr.Zero;
            IntPtr method;
            int walked = 0;
            while ((method = IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
            {
                if (++walked > MethodsWalkLimit) break;
                if (IL2CPP.il2cpp_method_get_name_(method) != methodName) continue;
                if ((int)IL2CPP.il2cpp_method_get_param_count(method) != wanted.Length) continue;
                if (!Matches(method, wanted)) continue;

                Methods[key] = method;
                return method;
            }

            Methods[key] = IntPtr.Zero;
            return IntPtr.Zero;
        }

        private static bool Matches(IntPtr method, string[] wanted)
        {
            for (int i = 0; i < wanted.Length; i++)
            {
                IntPtr type = IL2CPP.il2cpp_method_get_param(method, (uint)i);
                if (type == IntPtr.Zero) return false;
                IntPtr paramClass = IL2CPP.il2cpp_class_from_type(type);
                if (paramClass == IntPtr.Zero) return false;
                if (IL2CPP.il2cpp_class_get_name_(paramClass) != wanted[i]) return false;
            }
            return true;
        }

        private static bool IsKnownToHaveNoNativeObject(IntPtr instance)
        {
            if (_cachedPtrOffset == int.MinValue) _cachedPtrOffset = CachedPointerOffset();
            return _cachedPtrOffset > 0 && Memory.Ptr(instance + _cachedPtrOffset) == IntPtr.Zero;
        }

        internal static bool IsAlive(IntPtr instance) =>
            Memory.LooksLikeObject(instance) && !IsKnownToHaveNoNativeObject(instance);

        private static int CachedPointerOffset()
        {
            IntPtr klass = InteropTypeIndex.ResolveOptional("UnityEngine.Object");
            if (klass == IntPtr.Zero) return -1;
            IL2CPP.il2cpp_runtime_class_init(klass);
            IntPtr field = IL2CPP.il2cpp_class_get_field_from_name(klass, "m_CachedPtr");
            return field == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(field);
        }

        private static bool Invoke(IntPtr method, IntPtr instance, IntPtr* args, int count, out string reason)
        {
            reason = null;
            for (int i = 0; i < count; i++)
            {
                if (args[i] != IntPtr.Zero) continue;
#if DEBUG
                reason = $"argument {i} could not be built, so the call was not made";
#endif
                return false;
            }

            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;

#if DEBUG
            reason = $"a call into the game's rendering types raised: {Raised.Text(raised)}";
#endif
            return false;
        }

        private static int WidthOf(IntPtr texture)
        {
            if (_texGetWidth == IntPtr.Zero) return -1;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = IL2CPP.il2cpp_runtime_invoke(_texGetWidth, texture, null, ref raised);
            if (raised != IntPtr.Zero || boxed == IntPtr.Zero) return -1;
            return *(int*)(boxed + RuntimeOffsets.BoxedData);
        }
    }
}
