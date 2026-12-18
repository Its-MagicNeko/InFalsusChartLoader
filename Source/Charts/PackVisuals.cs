using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Builds masked custom pack materials cloned from shipped pack slots.</summary>
    internal static unsafe class PackVisuals
    {
        private static readonly string[][] SlotGroups =
        {
            new[]
            {
                "PackSelectLargeNonCompleted",
                "PackSelectLargeNonCompletedHover",
                "PackSelectLargeCompleted",
                "PackSelectLargeCompletedHover",
            },
            new[]
            {
                "BackingImageNonCompleted",
                "BackingImageCompleted",
            },
            new[]
            {
                "OutlineNonCompleted",
                "OutlineCompleted",
            },
            new[]
            {
                "PackSelectNonCompleted",
                "PackSelectNonCompletedHover",
                "PackSelectCompleted",
                "PackSelectCompletedHover",
            },
            new[]
            {
                "SongSelectLargeNonCompleted",
                "SongSelectLargeNonCompletedHover",
                "SongSelectLargeCompleted",
                "SongSelectLargeCompletedHover",
            },
        };

        private static int[][] _slotOffsets;
        private static int _firstSlot = Offsets.Unresolved;

        private sealed class Entry
        {
            internal string[] Paths;
            internal readonly List<IntPtr> Materials = new();
            internal readonly List<IntPtr> Textures = new();
        }

        private static readonly Dictionary<int, Entry> ByPack = new();
        private static readonly List<IntPtr> RetiredMaterials = new();
        private static readonly List<IntPtr> RetiredTextures = new();

        internal static bool Rebuild(IntPtr packAssets, int packId, string[] jacketPaths, out string reason)
        {
            reason = null;

            if (!Memory.LooksLikeObject(packAssets) || packId < 0)
            {
                reason = "the pack's visual row is not there";
                return false;
            }
            if (jacketPaths == null || jacketPaths.Length == 0 || string.IsNullOrEmpty(jacketPaths[0]))
            {
                reason = "the pack names no cover";
                return false;
            }

            IntPtr table = Memory.Ptr(packAssets + PackSetup.VisualsTableOffset);
            if (!Memory.LooksLikeObject(table))
            {
                reason = "the pack visual table is not there";
                return false;
            }

            int count = RuntimeOffsets.ArrayLength(table);
            int stride = count > 0 ? (int)(IL2CPP.il2cpp_array_get_byte_length(table) / (ulong)count) : 0;
            if (stride <= 0 || packId >= count)
            {
                reason = "the pack's visual row is not in the table";
                return false;
            }

            int sourceRow = PackSetup.PackVisualRow(table, count, stride);
            if (sourceRow < 0)
            {
                reason = "no shipped pack row has its own large card and a backing picture to copy";
                return false;
            }

            if (!ResolveSlots(out reason)) return false;

            var resolved = new string[SlotGroups.Length];
            resolved[0] = jacketPaths[0];
            for (int i = 1; i < resolved.Length; i++)
                resolved[i] = i < jacketPaths.Length && !string.IsNullOrEmpty(jacketPaths[i])
                    ? jacketPaths[i]
                    : resolved[0];

            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            IntPtr source = table + dataOffset + sourceRow * stride;
            IntPtr destination = table + dataOffset + packId * stride;

            if (ByPack.TryGetValue(packId, out Entry existing) &&
                SamePaths(existing.Paths, resolved) &&
                existing.Materials.Count > 0 &&
                Memory.Ptr(destination + _firstSlot) == existing.Materials[0])
                return true;

            Retire(packId);

            var entry = new Entry { Paths = resolved };
            var textures = new Dictionary<(string, IntPtr), IntPtr>();

            for (int group = 0; group < SlotGroups.Length; group++)
            {
                string path = resolved[group];
                Png.Image image = JacketFactory.DecodePng(path, out reason);
                if (image == null)
                {
                    RetireEntry(entry);
                    return false;
                }

                int[] offsets = _slotOffsets[group];
                for (int i = 0; i < offsets.Length; i++)
                {
                    int offset = offsets[i];
                    IntPtr origin = Memory.Ptr(source + offset);
                    if (!Memory.LooksLikeObject(origin))
                    {
                        reason = $"the shipped pack row has no '{SlotGroups[group][i]}' material to copy";
                        RetireEntry(entry);
                        return false;
                    }

                    IntPtr mask = JacketFactory.MainTexture(origin, out reason);
                    if (mask == IntPtr.Zero)
                    {
                        RetireEntry(entry);
                        return false;
                    }

                    var texKey = (path, mask);
                    if (!textures.TryGetValue(texKey, out IntPtr texture))
                    {
                        texture = JacketFactory.BuildMaskedTexture(image, mask, out reason);
                        if (texture == IntPtr.Zero)
                        {
                            RetireEntry(entry);
                            return false;
                        }
                        textures[texKey] = texture;
                        entry.Textures.Add(texture);
                    }

                    if (CloneInto(origin, destination, offset, texture, entry, out reason))
                        continue;

                    RetireEntry(entry);
                    return false;
                }
            }

            ByPack[packId] = entry;
            return true;
        }

        internal static void Prune(ICollection<int> keep)
        {
            var gone = new List<int>();
            foreach (int packId in ByPack.Keys)
                if (!keep.Contains(packId)) gone.Add(packId);
            foreach (int packId in gone) Retire(packId);
        }

        internal static void Forget(string path)
        {
            var gone = new List<int>();
            foreach (KeyValuePair<int, Entry> pair in ByPack)
            {
                foreach (string known in pair.Value.Paths)
                {
                    if (!string.Equals(known, path, StringComparison.OrdinalIgnoreCase)) continue;
                    gone.Add(pair.Key);
                    break;
                }
            }
            foreach (int packId in gone) Retire(packId);
        }

        internal static void ReleaseAll()
        {
            foreach (Entry entry in ByPack.Values) RetireEntry(entry);
            ByPack.Clear();
            ReleaseRetired();
        }

        internal static void ReleaseRetired()
        {
            foreach (IntPtr material in RetiredMaterials) JacketFactory.ReleaseMaterial(material);
            RetiredMaterials.Clear();

            foreach (IntPtr texture in RetiredTextures) JacketFactory.ReleaseTexture(texture);
            RetiredTextures.Clear();
        }

        private static void Retire(int packId)
        {
            if (!ByPack.TryGetValue(packId, out Entry entry)) return;
            ByPack.Remove(packId);
            RetireEntry(entry);
        }

        private static void RetireEntry(Entry entry)
        {
            if (entry == null) return;
            RetiredMaterials.AddRange(entry.Materials);
            entry.Materials.Clear();
            RetiredTextures.AddRange(entry.Textures);
            entry.Textures.Clear();
        }

        private static bool CloneInto(IntPtr source, IntPtr destination, int offset, IntPtr texture,
                                      Entry entry, out string reason)
        {
            IntPtr clone = JacketFactory.CloneFrom(source, out reason);
            if (clone == IntPtr.Zero) return false;

            if (!JacketFactory.SetMainTexture(clone, texture, out reason))
            {
                JacketFactory.ReleaseMaterial(clone);
                return false;
            }

            Memory.WritePtr(destination + offset, clone);
            entry.Materials.Add(clone);
            return true;
        }

        private static bool ResolveSlots(out string reason)
        {
            reason = null;
            if (_slotOffsets != null) return true;

            var groups = new int[SlotGroups.Length][];
            for (int group = 0; group < SlotGroups.Length; group++)
            {
                string[] slots = SlotGroups[group];
                var offsets = new int[slots.Length];
                for (int i = 0; i < slots.Length; i++)
                {
                    offsets[i] = FieldResolver.Field("SongSelectPackAssets", slots[i]);
                    if (offsets[i] < 0)
                    {
                        reason = $"the pack's slot '{slots[i]}' could not be read";
                        return false;
                    }
                }
                groups[group] = offsets;
            }

            _slotOffsets = groups;
            _firstSlot = groups[0][0];
            return true;
        }

        private static bool SamePaths(string[] left, string[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
                if (!string.Equals(left[i], right[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }
}
