using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Custom jacket materials, textures, and stateless AssetReference sentinels.</summary>
    internal static class JacketCatalog
    {
        private static int SongInfoBaseName => Offsets.Song.BaseName;
        private static int ChartInfoSize => Offsets.Chart.Size;

        private static readonly Dictionary<string, IntPtr[]> ByBase = new(StringComparer.Ordinal);
        private static readonly HashSet<string> Imported = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, ChartInfo> Folders = new(StringComparer.Ordinal);
        private static readonly List<IntPtr> Retired = new();
        private static readonly List<(IntPtr Charts, ChartInfo Info)> ChartArrays = new();

        private static readonly Dictionary<IntPtr, IntPtr> MaterialToSentinel = new();
        private static readonly Dictionary<IntPtr, IntPtr> SentinelToMaterial = new();
        private static readonly Dictionary<(IntPtr GameRef, IntPtr Material), IntPtr> BgToSentinel = new();
        private static readonly Dictionary<IntPtr, (IntPtr GameRef, IntPtr Material)> SentinelToBg = new();
        private static readonly Dictionary<IntPtr, IntPtr> MaterialToTexSentinel = new();
        private static readonly Dictionary<IntPtr, uint> TexSentinelToHandle = new();
        private static readonly Dictionary<uint, IntPtr> HandleToTexture = new();
        private static readonly Dictionary<IntPtr, IntPtr> SentinelHandles = new();
        private static uint _maxAtlasIndex;
        private static uint _nextTexId = 1;

#if DEBUG
        internal static int Count => ByBase.Count;
        internal static long Asked, Claimed;
#endif

        internal static List<IntPtr> DrainRetired()
        {
            var copy = new List<IntPtr>(Retired);
            Retired.Clear();
            return copy;
        }

        internal static void RegisterCharts(IntPtr charts, ChartInfo info)
        {
            if (info == null || !Memory.LooksLikeObject(charts)) return;
            ChartArrays.Add((charts, info));
        }

        internal static void BeginRebuild() => ChartArrays.Clear();

        internal static HashSet<IntPtr> LiveMaterials()
        {
            var live = new HashSet<IntPtr>();
            foreach (KeyValuePair<string, IntPtr[]> pair in ByBase)
                foreach (IntPtr material in pair.Value)
                    if (material != IntPtr.Zero) live.Add(material);
            return live;
        }

        internal static List<IntPtr> Prune(ICollection<string> keep)
        {
            var dropped = new List<IntPtr>();

            var live = new HashSet<IntPtr>();
            foreach (KeyValuePair<string, IntPtr[]> pair in ByBase)
            {
                if (!keep.Contains(pair.Key)) continue;
                foreach (IntPtr material in pair.Value)
                    if (material != IntPtr.Zero) live.Add(material);
            }

            foreach (string name in new List<string>(Folders.Keys))
            {
                if (keep.Contains(name)) continue;

                ChartInfo info = Folders[name];
                foreach (string path in info.JacketPaths)
                {
                    if (UsedByAnother(path, name)) continue;
                    IntPtr material = JacketFactory.Forget(path, "jacket");
                    if (material != IntPtr.Zero && !live.Contains(material)) dropped.Add(material);
                }

                if (ByBase.TryGetValue(name, out IntPtr[] materials))
                {
                    foreach (IntPtr material in materials)
                        if (material != IntPtr.Zero && !live.Contains(material)) dropped.Add(material);
                    ByBase.Remove(name);
                }

                Imported.Remove(name);
                Folders.Remove(name);
            }

            return dropped;
        }

        /// <summary>Returns a stateless sentinel AssetReferenceT&lt;Material&gt; for a custom jacket material.</summary>
        internal static IntPtr MaterialSentinel(IntPtr fallbackRef, IntPtr material)
        {
            if (MaterialToSentinel.TryGetValue(material, out IntPtr existing)) return existing;
            if (!Memory.LooksLikeObject(fallbackRef)) return IntPtr.Zero;

            IntPtr refClass = IL2CPP.il2cpp_object_get_class(fallbackRef);
            IntPtr sentinel = JacketFactory.CreateAssetReference(refClass, Guid.NewGuid().ToString("N"));
            if (sentinel == IntPtr.Zero) return IntPtr.Zero;

            RootSentinel(sentinel);
            MaterialToSentinel[material] = sentinel;
            SentinelToMaterial[sentinel] = material;
            return sentinel;
        }

        /// <summary>Returns a stateless sentinel AssetReferenceT&lt;Material&gt; carrying both the game ref and custom background.</summary>
        internal static IntPtr BackgroundSentinel(IntPtr gameRef, IntPtr material)
        {
            var key = (gameRef, material);
            if (BgToSentinel.TryGetValue(key, out IntPtr existing)) return existing;
            if (!Memory.LooksLikeObject(gameRef)) return IntPtr.Zero;

            IntPtr refClass = IL2CPP.il2cpp_object_get_class(gameRef);
            IntPtr sentinel = JacketFactory.CreateAssetReference(refClass, Guid.NewGuid().ToString("N"));
            if (sentinel == IntPtr.Zero) return IntPtr.Zero;

            RootSentinel(sentinel);
            BgToSentinel[key] = sentinel;
            SentinelToBg[sentinel] = key;
            return sentinel;
        }

        /// <summary>Returns a unique-GUID sentinel AssetReferenceT&lt;Texture2D&gt; for AtlasManager / SpriteNode.</summary>
        internal static IntPtr TextureSentinel(IntPtr fallbackRef, IntPtr material)
        {
            if (MaterialToTexSentinel.TryGetValue(material, out IntPtr existing)) return existing;

            IntPtr refClass = Memory.LooksLikeObject(fallbackRef)
                ? IL2CPP.il2cpp_object_get_class(fallbackRef)
                : GameSchema.TextureAssetRefClass;
            if (refClass == IntPtr.Zero) return IntPtr.Zero;

            IntPtr texture = JacketFactory.MainTexture(material, out _);
            if (texture == IntPtr.Zero) return IntPtr.Zero;

            if (_maxAtlasIndex == 0) _maxAtlasIndex = JacketFactory.MaxAtlasIndex();
            uint id = _nextTexId++;
            if (_maxAtlasIndex == 0 || id >= _maxAtlasIndex) return IntPtr.Zero;
            uint handle = JacketFactory.MakeAtlasHandle(_maxAtlasIndex - id);
            if (handle == 0) return IntPtr.Zero;

            IntPtr sentinel = JacketFactory.CreateAssetReference(refClass, Guid.NewGuid().ToString("N"));
            if (sentinel == IntPtr.Zero) return IntPtr.Zero;

            RootSentinel(sentinel);
            MaterialToTexSentinel[material] = sentinel;
            TexSentinelToHandle[sentinel] = handle;
            HandleToTexture[handle] = texture;
            return sentinel;
        }

        internal static bool TryResolveMaterial(IntPtr reference, out IntPtr material)
        {
            if (SentinelToMaterial.TryGetValue(reference, out material))
            {
#if DEBUG
                Claimed++;
#endif
                return true;
            }
            return false;
        }

        internal static bool TryResolveBackground(IntPtr reference, out IntPtr gameRef, out IntPtr material)
        {
            if (SentinelToBg.TryGetValue(reference, out var pair))
            {
                gameRef = pair.GameRef;
                material = pair.Material;
#if DEBUG
                Claimed++;
#endif
                return true;
            }

            gameRef = IntPtr.Zero;
            material = IntPtr.Zero;
            return false;
        }

        internal static bool IsTextureSentinel(IntPtr reference) =>
            TexSentinelToHandle.ContainsKey(reference);

        internal static bool TryResolveAtlasHandle(IntPtr reference, out uint handle) =>
            TexSentinelToHandle.TryGetValue(reference, out handle);

        internal static bool TryResolveAtlasTexture(uint handle, out IntPtr texture) =>
            HandleToTexture.TryGetValue(handle, out texture);

        internal static void ForgetMaterial(IntPtr material)
        {
            if (material == IntPtr.Zero) return;

            if (MaterialToSentinel.TryGetValue(material, out IntPtr matSentinel))
            {
                MaterialToSentinel.Remove(material);
                SentinelToMaterial.Remove(matSentinel);
                UnrootSentinel(matSentinel);
            }

            if (MaterialToTexSentinel.TryGetValue(material, out IntPtr texSentinel))
            {
                MaterialToTexSentinel.Remove(material);
                if (TexSentinelToHandle.TryGetValue(texSentinel, out uint handle))
                {
                    TexSentinelToHandle.Remove(texSentinel);
                    HandleToTexture.Remove(handle);
                }
                UnrootSentinel(texSentinel);
            }

            List<(IntPtr GameRef, IntPtr Material)> staleBg = null;
            foreach (var pair in BgToSentinel)
            {
                if (pair.Key.Material != material) continue;
                staleBg ??= new List<(IntPtr, IntPtr)>();
                staleBg.Add(pair.Key);
            }

            if (staleBg != null)
            {
                foreach (var key in staleBg)
                {
                    if (BgToSentinel.TryGetValue(key, out IntPtr bgSentinel))
                    {
                        BgToSentinel.Remove(key);
                        SentinelToBg.Remove(bgSentinel);
                        UnrootSentinel(bgSentinel);
                    }
                }
            }
        }

        private static void RootSentinel(IntPtr sentinel)
        {
            IntPtr h = IL2CPP.il2cpp_gchandle_new(sentinel, false);
            if (h != IntPtr.Zero) SentinelHandles[sentinel] = h;
        }

        private static void UnrootSentinel(IntPtr sentinel)
        {
            if (SentinelHandles.TryGetValue(sentinel, out IntPtr h))
            {
                SentinelHandles.Remove(sentinel);
                if (h != IntPtr.Zero) IL2CPP.il2cpp_gchandle_free(h);
            }
        }

        internal static bool FindByChart(IntPtr chartInfo, out IntPtr material)
        {
            material = IntPtr.Zero;
            if (!Memory.LooksLikeObject(chartInfo)) return false;

            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            foreach ((IntPtr charts, ChartInfo info) in ChartArrays)
            {
                IntPtr first = charts + dataOffset;
                for (int d = 0; d < ChartInfo.Difficulties; d++)
                {
                    if (first + d * ChartInfoSize != chartInfo) continue;
                    if (!ByBase.TryGetValue(info.BaseName, out IntPtr[] byDifficulty)) return false;
                    material = At(byDifficulty, d);
                    return material != IntPtr.Zero;
                }
            }

            if (!Offsets.Ready) return false;

            string id = Memory.Text(Memory.Ptr(chartInfo + Offsets.Chart.Id), 128);
            if (id == null) return false;

            int at = SongCatalog.DifficultyIndexOf(Memory.U8(chartInfo + Offsets.Chart.Difficulty));
            if (at < 0) return false;

            if (!Selection.TryReadSong(out IntPtr playing))
            {
                Diagnostics.Warn($"no song is selected to match the chart '{id}' against; the game's own " +
                                 "picture is used");
                return false;
            }

            if (!SongCatalog.ById.TryGetValue(Memory.U16(playing + Offsets.Song.Id), out ChartInfo owner))
                return false;

            if (owner.ChartNames[at] != id)
            {
                Diagnostics.Warn($"the song being played does not file a chart called '{id}' at this " +
                                 "difficulty; the game's own picture is used");
                return false;
            }

            if (!ByBase.TryGetValue(owner.BaseName, out IntPtr[] ownerMaterials)) return false;
            material = At(ownerMaterials, at);
            return material != IntPtr.Zero;
        }

        private static IntPtr At(IntPtr[] materials, int difficulty)
        {
            if (difficulty >= 0 && difficulty < materials.Length) return materials[difficulty];

            IntPtr only = IntPtr.Zero;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == IntPtr.Zero) return IntPtr.Zero;
                if (i == 0) only = materials[i];
                else if (materials[i] != only) return IntPtr.Zero;
            }
            return only;
        }

        private static bool UsedByAnother(string path, string baseName)
        {
            foreach (KeyValuePair<string, ChartInfo> pair in Folders)
            {
                if (string.Equals(pair.Key, baseName, StringComparison.Ordinal)) continue;
                if (pair.Value.JacketPaths != null && Array.IndexOf(pair.Value.JacketPaths, path) >= 0)
                    return true;
            }
            return false;
        }

        internal static bool Add(ChartInfo info, out string reason)
        {
            Imported.Add(info.BaseName);

            if (Folders.TryGetValue(info.BaseName, out ChartInfo previous))
            {
                foreach (string path in previous.JacketPaths)
                {
                    if (Array.IndexOf(info.JacketPaths, path) >= 0) continue;
                    if (UsedByAnother(path, info.BaseName)) continue;
                    IntPtr material = JacketFactory.Forget(path, "jacket");
                    if (material != IntPtr.Zero) Retired.Add(material);
                }
            }

            Folders[info.BaseName] = info;
            reason = null;

            var materials = new IntPtr[ChartInfo.Difficulties];
            var built = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
            bool all = true;

            for (int d = 0; d < materials.Length; d++)
            {
                string path = info.JacketPaths[d];
                if (!built.TryGetValue(path, out IntPtr material))
                {
                    material = JacketFactory.Build(path, out string why);
                    built[path] = material;

                    if (material == IntPtr.Zero)
                    {
                        all = false;
#if DEBUG
                        if (reason == null) reason = $"difficulty {d}: {why}";
#else
                        _ = why;
#endif
                    }
                }
                materials[d] = material;
            }

            ByBase[info.BaseName] = materials;
            return all;
        }

        internal static bool IsOurs(IntPtr songInfo)
        {
            string baseName = NameOf(songInfo);
            return baseName != null && Imported.Contains(baseName);
        }

        internal static string NameOf(IntPtr songInfo)
        {
            if (!Offsets.Ready || !Memory.LooksLikeObject(songInfo)) return null;
            return Memory.Text(Memory.Ptr(songInfo + SongInfoBaseName), 128);
        }

        internal static bool Find(IntPtr songInfo, out IntPtr material)
        {
            material = IntPtr.Zero;

            string baseName = NameOf(songInfo);
            if (baseName == null) return false;

            if (ByBase.TryGetValue(baseName, out IntPtr[] materials))
            {
                material = At(materials, Selection.Difficulty());
                if (material != IntPtr.Zero)
                {
#if DEBUG
                    Asked++;
#endif
                    return true;
                }
            }

            if (Imported.Contains(baseName))
            {
#if DEBUG
                Hooks.SongJacketAsked++;
#endif
                Diagnostics.Warn($"jacket asked for '{baseName}' - ours, but no picture was available " +
                                 "for the selected difficulty");
            }

            return false;
        }
    }
}
