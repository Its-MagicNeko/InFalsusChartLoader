using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Manages custom pack visual rows, scene visual sync, PackData lookup, and DynamicStringMapping text.</summary>
    internal static unsafe class PackSetup
    {
        private static int PackAssetsTable = Offsets.Unresolved;
        private static int PackIdTypeMapping = Offsets.Unresolved;
        private static int SongTitleTypeMapping = Offsets.Unresolved;
        private static int SongArtistTypeMapping = Offsets.Unresolved;
        private static int SongIllustratorTypeMapping = Offsets.Unresolved;
        private static int RowLargeCard = Offsets.Unresolved;
        private static int RowSmallCard = Offsets.Unresolved;
        private static int RowBacking = Offsets.Unresolved;
        private static int RowBackingCompleted = Offsets.Unresolved;

        private static int _textValuesSize = -1;
        private static int _valEn = -1, _valJa = -1, _valKo = -1, _valTc = -1, _valSc = -1;
        private static int _mappingOffset = int.MinValue;
        private static bool _fieldsResolved;
        private static bool _fieldsMissing;
        private static bool _noRowReported;

        private static readonly Dictionary<IntPtr, IntPtr> SetItemMethods = new();

        internal static int VisualsTableOffset => PackAssetsTable;

        internal static bool TryGetVisuals(out IntPtr packAssets)
        {
            packAssets = IntPtr.Zero;
            if (!ResolveFields()) return false;

            packAssets = RuntimeOffsets.ReadStaticPtr(GameSchema.DataAccessPackAssetsField);
            return Memory.LooksLikeObject(packAssets);
        }

        internal static bool ExtendVisuals(IntPtr packAssets, int packIndex, bool useGamePictures = false,
                                           bool root = true)
        {
            IntPtr table = Memory.Ptr(packAssets + PackAssetsTable);
            if (!Memory.LooksLikeObject(table))
            {
                Diagnostics.Warn("the pack visual table is missing");
                NoRow();
                return false;
            }

            int count = RuntimeOffsets.ArrayLength(table);
            long bytes = IL2CPP.il2cpp_array_get_byte_length(table);
            int stride = count > 0 ? (int)(bytes / count) : 0;
            if (stride <= 0)
            {
                Diagnostics.Warn("the pack visual table has no element size");
                NoRow();
                return false;
            }

            IntPtr target = table;
            bool grew = false;
            if (packIndex >= count)
            {
                target = SongCatalog.GrowArray(table, packIndex + 1, root);
                if (target == IntPtr.Zero)
                {
                    Diagnostics.Warn("the pack visual table could not be grown");
                    NoRow();
                    return false;
                }
                grew = true;
            }

            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            if (grew)
            {
                for (int i = count; i < packIndex; i++)
                {
                    Buffer.MemoryCopy(
                        (void*)(table + dataOffset),
                        (void*)(target + dataOffset + i * stride),
                        stride, stride);
                }
            }

            if (useGamePictures)
            {
                int gameRow = SongCatalog.GamePicturePackId();
                if (gameRow < 0 || gameRow >= count)
                {
                    NoRow();
                    if (grew) Memory.WritePtr(packAssets + PackAssetsTable, target);
                    return false;
                }

                Buffer.MemoryCopy(
                    (void*)(table + dataOffset + gameRow * stride),
                    (void*)(target + dataOffset + packIndex * stride),
                    stride, stride);
            }
            else if (grew)
            {
                int from = SourceRow(table, count, stride);
                int backingFrom = BackingRow(table, count, stride);
                if (from < 0 || backingFrom < 0)
                {
                    Diagnostics.Warn("no shipped pack row has materials to copy");
                    NoRow();
                    return false;
                }

                Buffer.MemoryCopy(
                    (void*)(table + dataOffset + from * stride),
                    (void*)(target + dataOffset + packIndex * stride),
                    stride, stride);

                IntPtr sourceBacking = table + dataOffset + backingFrom * stride;
                IntPtr destination = target + dataOffset + packIndex * stride;
                Memory.WritePtr(destination + RowBacking, Memory.Ptr(sourceBacking + RowBacking));
                Memory.WritePtr(destination + RowBackingCompleted, Memory.Ptr(sourceBacking + RowBackingCompleted));
            }

            if (grew)
            {
                Memory.WritePtr(packAssets + PackAssetsTable, target);
                Diagnostics.Info($"pack visuals extended to {packIndex + 1} rows, {stride} bytes");
            }
            return true;
        }

        internal static bool ApplyPackAssets(List<PackManifest> packs)
        {
            if (!TryGetVisuals(out IntPtr packAssets))
            {
                Diagnostics.Error("the pack visual table could not be reached; the custom packs were not applied");
                return false;
            }

            var live = new List<int>();
            foreach (PackManifest pack in packs)
            {
                if (pack.PackId < 0) continue;

                if (!pack.UseGamePictures) live.Add(pack.PackId);
                if (!ExtendVisuals(packAssets, pack.PackId, pack.UseGamePictures)) return false;
                if (!SetPackName(pack.PackId, pack.Names))
                {
                    Diagnostics.Error("the custom pack's name could not be written; the custom packs were not applied");
                    return false;
                }

                if (!pack.UseGamePictures &&
                    !PackVisuals.Rebuild(packAssets, pack.PackId, pack.JacketPaths, out string reason))
                {
                    Diagnostics.Error($"the pack '{pack.Name}' could not be given its pictures: {reason}");
                    return false;
                }
            }

            PackVisuals.Prune(live);
            return true;
        }

        /// <summary>Synchronizes custom pack visual rows into PackSelectScene, prefabs, small card pools, and button.</summary>
        internal static bool SyncSceneVisuals(IntPtr scene)
        {
            if (!Memory.LooksLikeObject(scene)) return false;
            if (SongCatalog.CustomPackCount == 0) return true;
            if (!TryGetVisuals(out IntPtr dataAssets)) return false;

            int sceneField = FieldResolver.Field("PackSelectScene", "packSelectSceneAssets");
            int prefabField = FieldResolver.Field("PackSelectScene", "packOutlineMemberPrefab");
            int prefabAssetsField = FieldResolver.Field("PackOutlineMember", "packSelectSceneAssets");
            int visualField = FieldResolver.Field("PackSelectScene", "packVisualMemberLarge");
            int largeAssetsField = FieldResolver.Field("PackVisualMemberLarge", "packSelectSceneAssets");
            if (sceneField < 0 || prefabField < 0 || prefabAssetsField < 0 || visualField < 0 || largeAssetsField < 0)
                return false;

            IntPtr prefab = Memory.Ptr(scene + prefabField);
            IntPtr visual = Memory.Ptr(scene + visualField);
            if (!Memory.LooksLikeObject(prefab) || !Memory.LooksLikeObject(visual)) return false;

            var seen = new HashSet<IntPtr>();
            if (!SyncOne(Memory.Ptr(scene + sceneField), dataAssets, seen)) return false;
            if (!SyncOne(Memory.Ptr(prefab + prefabAssetsField), dataAssets, seen)) return false;
            if (!SyncOne(Memory.Ptr(visual + largeAssetsField), dataAssets, seen)) return false;
            if (!SyncScrollContainerVisuals(scene, "topScrollContainer", dataAssets, seen)) return false;
            if (!SyncScrollContainerVisuals(scene, "bottomScrollContainer", dataAssets, seen)) return false;
            if (!SyncButtonVisuals(SongSelectRefresh.Scene(), seen)) return false;

            return true;
        }

        private static bool SyncScrollContainerVisuals(IntPtr scene, string fieldName, IntPtr dataAssets, HashSet<IntPtr> seen)
        {
            int containerField = FieldResolver.Field("PackSelectScene", fieldName);
            int smallAssetsField = FieldResolver.Field("PackVisualMemberSmall", "packSelectSceneAssets");
            int initialField = FieldResolver.Field("PackSelectScrollContainer", "initialPooledPacks");
            if (containerField < 0 || smallAssetsField < 0 || initialField < 0 || GameSchema.PackScrollActiveSmallsOffset < 0)
                return false;

            IntPtr container = Memory.Ptr(scene + containerField);
            if (!Memory.LooksLikeObject(container)) return true;

            if (!SyncSmallList(Memory.Ptr(container + initialField), smallAssetsField, dataAssets, seen))
                return false;

            if (!SyncSmallList(Memory.Ptr(container + GameSchema.PackScrollActiveSmallsOffset), smallAssetsField, dataAssets, seen))
                return false;

            return true;
        }

        private static bool SyncSmallList(IntPtr list, int smallAssetsField, IntPtr dataAssets, HashSet<IntPtr> seen)
        {
            if (!Memory.TryList(list, out IntPtr items, out int count)) return true;
            for (int i = 0; i < count; i++)
            {
                IntPtr small = Memory.Ptr(items + i * IntPtr.Size);
                if (!Memory.LooksLikeObject(small)) continue;
                if (!SyncOne(Memory.Ptr(small + smallAssetsField), dataAssets, seen)) return false;
            }
            return true;
        }

        private static bool SyncButtonVisuals(IntPtr scene, HashSet<IntPtr> seen)
        {
            if (!Memory.LooksLikeObject(scene)) return true;
            if (SongCatalog.CustomPackCount == 0) return true;
            if (!TryGetVisuals(out IntPtr dataAssets)) return false;

            int buttonField = FieldResolver.Field("SongSelectScene", "packSelectButtonContainer");
            int assetsField = FieldResolver.Field("PackSelectButtonContainer", "packSelectSceneAssets");
            if (buttonField < 0 || assetsField < 0) return false;

            IntPtr button = Memory.Ptr(scene + buttonField);
            if (!Memory.LooksLikeObject(button)) return true;

            return SyncOne(Memory.Ptr(button + assetsField), dataAssets, seen);
        }

        private static bool SyncOne(IntPtr sceneAssets, IntPtr dataAssets, HashSet<IntPtr> seen)
        {
            if (!Memory.LooksLikeObject(sceneAssets) || sceneAssets == dataAssets || !seen.Add(sceneAssets))
                return true;

            IntPtr dataTable = Memory.Ptr(dataAssets + PackAssetsTable);
            if (!Memory.LooksLikeObject(dataTable)) return false;

            int dataCount = RuntimeOffsets.ArrayLength(dataTable);
            int stride = dataCount > 0 ? (int)(IL2CPP.il2cpp_array_get_byte_length(dataTable) / (ulong)dataCount) : 0;
            if (stride <= 0) return false;

            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            var ids = new List<int>(SongCatalog.LiveCustomPackIds());
            if (ids.Count == 0) return true;

            int maxId = ids[ids.Count - 1];
            if (maxId < 0 || maxId >= dataCount) return false;
            if (!ExtendVisuals(sceneAssets, maxId, root: false)) return false;

            IntPtr sceneTable = Memory.Ptr(sceneAssets + PackAssetsTable);
            int sceneCount = RuntimeOffsets.ArrayLength(sceneTable);
            int sceneStride = sceneCount > 0 ? (int)(IL2CPP.il2cpp_array_get_byte_length(sceneTable) / (ulong)sceneCount) : 0;
            if (sceneStride != stride || maxId >= sceneCount) return false;

            foreach (int id in ids)
            {
                if (id < 0 || id >= dataCount) return false;
                Buffer.MemoryCopy(
                    (void*)(dataTable + dataOffset + id * stride),
                    (void*)(sceneTable + dataOffset + id * stride),
                    stride, stride);
            }

            return true;
        }

        internal static int SourceRow(IntPtr table, int count, int stride)
        {
            if (!ResolveFields() || stride <= 0 || count <= 0) return -1;
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            for (int i = 1; i < count; i++)
            {
                if (!SongCatalog.IsOfficialPack((ushort)i)) continue;
                IntPtr row = table + dataOffset + i * stride;
                if (Memory.LooksLikeObject(Memory.Ptr(row + RowLargeCard)) ||
                    Memory.LooksLikeObject(Memory.Ptr(row + RowSmallCard)))
                    return i;
            }
            return -1;
        }

        internal static int BackingRow(IntPtr table, int count, int stride)
        {
            if (!ResolveFields() || stride <= 0 || count <= 0) return -1;
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            for (int i = 1; i < count; i++)
            {
                if (!SongCatalog.IsOfficialPack((ushort)i)) continue;
                IntPtr row = table + dataOffset + i * stride;
                if (Memory.LooksLikeObject(Memory.Ptr(row + RowBacking))) return i;
            }
            return -1;
        }

        internal static int PackVisualRow(IntPtr table, int count, int stride)
        {
            if (!ResolveFields() || stride <= 0 || count <= 0) return -1;
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            IntPtr shared = Memory.Ptr(table + dataOffset + RowLargeCard);

            for (int i = 1; i < count; i++)
            {
                if (!SongCatalog.IsOfficialPack((ushort)i)) continue;
                IntPtr row = table + dataOffset + i * stride;
                IntPtr large = Memory.Ptr(row + RowLargeCard);
                IntPtr backing = Memory.Ptr(row + RowBacking);
                if (Memory.LooksLikeObject(large) && Memory.LooksLikeObject(backing) && large != shared)
                    return i;
            }
            return -1;
        }

        internal static void NoRow()
        {
            if (_noRowReported) return;
            _noRowReported = true;
            Diagnostics.WarnRelease("the custom pack has no row of visuals of its own; it will wear " +
                                    "whatever this build draws for it");
        }

        /// <summary>Rebuilds PackData's song-to-pack lookup using PackData.OnAfterDeserialize.</summary>
        internal static void RefreshLookup(IntPtr packData)
        {
            IntPtr method = MethodResolver.MethodInfoOf("PackData", "OnAfterDeserialize", 0);
            if (method == IntPtr.Zero)
            {
                Diagnostics.Warn("PackData.OnAfterDeserialize could not be found; the pack lookup is stale");
                return;
            }

            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, packData, null, ref raised);
            if (raised != IntPtr.Zero)
                Diagnostics.Warn($"the game's pack lookup rebuild raised: {Raised.Text(raised)}");

            Diagnostics.Info("pack lookup rebuilt");
        }

        private static bool ResolveFields()
        {
            if (_fieldsResolved) return true;
            if (_fieldsMissing) return false;

            GameSchema.EnsureInitialized();

            PackAssetsTable = FieldResolver.Field("PackSelectSceneAssets", "packToAssets");
            PackIdTypeMapping = FieldResolver.Field("DynamicStringMapping", "packIdTypeMapping");
            SongTitleTypeMapping = FieldResolver.Field("DynamicStringMapping", "songIdTitleTypeMapping");
            SongArtistTypeMapping = FieldResolver.Field("DynamicStringMapping", "songIdArtistTypeMapping");
            SongIllustratorTypeMapping = FieldResolver.Field("DynamicStringMapping", "jacketIllustratorNameTypeMapping");

            RowLargeCard = FieldResolver.Field("SongSelectPackAssets", "PackSelectLargeNonCompleted");
            RowSmallCard = FieldResolver.Field("SongSelectPackAssets", "PackSelectNonCompleted");
            RowBacking = FieldResolver.Field("SongSelectPackAssets", "BackingImageNonCompleted");
            RowBackingCompleted = FieldResolver.Field("SongSelectPackAssets", "BackingImageCompleted");

            IntPtr textValuesClass = FieldResolver.ClassPointer("DynamicStringMapping.TextMappingValues");
            _textValuesSize = RuntimeOffsets.ValueSize(textValuesClass);
            _valEn = FieldResolver.FieldOn(textValuesClass, "English");
            _valJa = FieldResolver.FieldOn(textValuesClass, "Japanese");
            _valKo = FieldResolver.FieldOn(textValuesClass, "Korean");
            _valTc = FieldResolver.FieldOn(textValuesClass, "TraditionalChinese");
            _valSc = FieldResolver.FieldOn(textValuesClass, "SimplifiedChinese");

            if (PackAssetsTable < 0 || PackIdTypeMapping < 0 || SongTitleTypeMapping < 0 ||
                SongArtistTypeMapping < 0 || SongIllustratorTypeMapping < 0 ||
                RowLargeCard < 0 || RowSmallCard < 0 || RowBacking < 0 || RowBackingCompleted < 0 ||
                GameSchema.DataAccessPackAssetsField == IntPtr.Zero ||
                GameSchema.DataAccessDynamicStringsField == IntPtr.Zero ||
                _textValuesSize <= 0 || _valEn < 0 || _valJa < 0 || _valKo < 0 || _valTc < 0 || _valSc < 0)
            {
                _fieldsMissing = true;
                Diagnostics.Error("the pack's fields could not be read in this build; the custom pack keeps " +
                                  "the game's own visuals and text");
                return false;
            }

            _fieldsResolved = true;
            return true;
        }

        internal static bool SetPackName(int packId, string[] names) =>
            ResolveFields() && SetText(PackIdTypeMapping, packId, names);

        internal enum SongText { Title, Artist, Illustrator }

        internal static bool SetSongText(SongText which, int songId, string text) =>
            SetSongText(which, songId, new[] { text, text, text, text, text });

        internal static bool SetSongText(SongText which, int songId, string[] names)
        {
            if (!ResolveFields()) return false;
            int mappingField = which == SongText.Title ? SongTitleTypeMapping
                             : which == SongText.Artist ? SongArtistTypeMapping
                             : SongIllustratorTypeMapping;
            return SetText(mappingField, songId, names);
        }

        private static bool SetText(int mappingField, int id, string[] names)
        {
            if (names == null || names.Length != 5) return false;

            IntPtr mapping = RuntimeOffsets.ReadStaticPtr(GameSchema.DataAccessDynamicStringsField);
            if (!Memory.LooksLikeObject(mapping)) return false;

            IntPtr typeMapping = Memory.Ptr(mapping + mappingField);
            if (!Memory.LooksLikeObject(typeMapping)) return false;

            int at = MappingOffset(typeMapping);
            if (at < 0) return false;

            IntPtr table = Memory.Ptr(typeMapping + at);
            if (!Memory.LooksLikeObject(table)) return false;

            return Insert(table, id, names);
        }

        private static int MappingOffset(IntPtr typeMapping)
        {
            if (_mappingOffset != int.MinValue) return _mappingOffset;

            IntPtr klass = IL2CPP.il2cpp_object_get_class(typeMapping);
            int offset = FieldResolver.FieldOn(klass, "Mapping");
            if (offset > 0) return _mappingOffset = offset;

            Diagnostics.Error("StringTypeMapping.Mapping could not be found in this build");
            return _mappingOffset = -1;
        }

        private static bool Insert(IntPtr table, int packId, string[] names)
        {
            ushort id = (ushort)packId;

            byte* values = stackalloc byte[_textValuesSize];
            for (int i = 0; i < _textValuesSize; i++) values[i] = 0;
            *(IntPtr*)(values + _valEn) = IL2CPP.ManagedStringToIl2Cpp(names[2]);
            *(IntPtr*)(values + _valJa) = IL2CPP.ManagedStringToIl2Cpp(names[3]);
            *(IntPtr*)(values + _valKo) = IL2CPP.ManagedStringToIl2Cpp(names[4]);
            *(IntPtr*)(values + _valTc) = IL2CPP.ManagedStringToIl2Cpp(names[1]);
            *(IntPtr*)(values + _valSc) = IL2CPP.ManagedStringToIl2Cpp(names[0]);

            IntPtr* args = stackalloc IntPtr[2];
            args[0] = (IntPtr)(&id);
            args[1] = (IntPtr)values;

            IntPtr dictClass = IL2CPP.il2cpp_object_get_class(table);
            if (!SetItemMethods.TryGetValue(dictClass, out IntPtr setItem))
            {
                setItem = MethodResolver.MethodOn(dictClass, "set_Item", 2);
                if (setItem != IntPtr.Zero) SetItemMethods[dictClass] = setItem;
            }
            if (setItem == IntPtr.Zero) return false;

            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(setItem, table, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                Diagnostics.Warn($"writing localised text raised: {Raised.Text(raised)}");
                return false;
            }

            return true;
        }
    }
}
