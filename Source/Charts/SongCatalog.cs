using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Adds custom songs and packs to the game's live song and pack tables.</summary>
    internal static unsafe class SongCatalog
    {
        private const int LocaleLimit = 64;

        private static int SongDataAllSongs => Offsets.SongData.AllSongs;
        private static int SongDataAvailability => Offsets.SongData.Availability;
        private static int SongDataNameIndex => Offsets.SongData.NameIndex;
        private static int PackDataPacks => Offsets.PackData.Packs;

        private static int SongInfoSize => Offsets.Song.Size;
        private static int SongInfoId => Offsets.Song.Id;
        private static int SongInfoBaseName => Offsets.Song.BaseName;
        private static int SongInfoCharts => Offsets.Song.Charts;
        private static int SongInfoPreviewStart => Offsets.Song.PreviewStart;
        private static int SongInfoPreviewEnd => Offsets.Song.PreviewEnd;
        private static int SongInfoTitleReading => Offsets.Song.TitleReading;
        private static int SongInfoArtistReading => Offsets.Song.ArtistReading;
        private static int SongInfoRewardStyle => Offsets.Song.RewardStyle;

        private static int ChartInfoSize => Offsets.Chart.Size;
        private static int ChartInfoId => Offsets.Chart.Id;
        private static int ChartInfoAvailable => Offsets.Chart.Available;
        private static int ChartInfoDifficulty => Offsets.Chart.Difficulty;
        private static int ChartInfoDesigner => Offsets.Chart.Designer;
        private static int ChartInfoJacketDesigner => Offsets.Chart.JacketDesigner;
        private static int ChartInfoRating => Offsets.Chart.Rating;
        private static int ChartInfoSection => Offsets.Chart.Section;

        private static int PackInfoSize => Offsets.Pack.Size;
        private static int PackInfoId => Offsets.Pack.Id;
        private static int PackInfoSlug => Offsets.Pack.Slug;
        private static int PackInfoSongs => Offsets.Pack.Songs;

        internal static readonly Dictionary<ushort, PackManifest> LivePacks = new();
        internal static readonly Dictionary<ushort, ChartInfo> ById = new();
        private static readonly Dictionary<string, ushort> ByBaseName = new(StringComparer.Ordinal);
        private static readonly Dictionary<ushort, int> IllustratorShown = new();

        private static byte[] _difficultyFlags;
        private static int _rewardStyleSupress = int.MinValue;
        private static int _locEn = -1, _locJa = -1, _locKo = -1, _locTc = -1, _locSc = -1;
        private static int _gamePicturePackId = int.MinValue;
        private static IntPtr _stringClass;
        private static bool _unusable;

        internal static bool Unusable => _unusable;
        internal static bool IsCustomPack(ushort id) => LivePacks.ContainsKey(id);
        internal static bool UsesGamePictures(ushort id) => LivePacks.TryGetValue(id, out PackManifest pack) && pack.UseGamePictures;
        internal static bool LivePackExists(ushort id) => LivePackSongCount(id, out _);
        internal static bool IsOfficialPack(ushort id) => !IsCustomPack(id) && LivePackExists(id);
        internal static int CustomPackCount => LivePacks.Count;

        internal static IEnumerable<int> LiveCustomPackIds()
        {
            var ids = new List<ushort>(LivePacks.Keys);
            ids.Sort();
            foreach (ushort id in ids) yield return id;
        }

        internal static bool TryIdOf(string baseName, out ushort id)
        {
            id = 0;
            return baseName != null && ByBaseName.TryGetValue(baseName, out id);
        }

        /// <summary>The shipped "all" pack ID whose visuals the root custom pack copies.</summary>
        internal static int GamePicturePackId()
        {
            if (_gamePicturePackId != int.MinValue) return _gamePicturePackId;
            if (!TryGetAssets(out _, out IntPtr packData)) return -1;

            IntPtr method = GameSchema.PackDataTryGetBySlug;
            IntPtr code = GameSchema.CodeOf(method);
            if (code == IntPtr.Zero) return -1;

            IntPtr slug = IL2CPP.ManagedStringToIl2Cpp("all");
            ushort packId = 0;
            var fn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr*, ushort*, IntPtr, byte>)code;
            if (fn(packData, &slug, &packId, method) != 0)
                return _gamePicturePackId = packId;

            Diagnostics.Error("the In Falsus pack could not be found; its pictures cannot be supplied");
            return -1;
        }

        /// <summary>Maps a ChartDifficultyFlag byte to chart slot index 0..3, or -1.</summary>
        internal static int DifficultyIndexOf(byte flag)
        {
            byte[] flags = EnsureDifficultyFlags();
            for (int i = 0; i < flags.Length; i++)
                if (flags[i] == flag) return i;
            return -1;
        }

        private static byte[] EnsureDifficultyFlags()
        {
            if (_difficultyFlags != null) return _difficultyFlags;
            _difficultyFlags = new[]
            {
                (byte)FieldResolver.EnumValue("ChartDifficultyFlag", "Minimal"),
                (byte)FieldResolver.EnumValue("ChartDifficultyFlag", "Evolved"),
                (byte)FieldResolver.EnumValue("ChartDifficultyFlag", "Ultimate"),
                (byte)FieldResolver.EnumValue("ChartDifficultyFlag", "Forbidden"),
            };
            return _difficultyFlags;
        }

        private static int EnsureRewardStyleSupress()
        {
            if (_rewardStyleSupress == int.MinValue)
                _rewardStyleSupress = FieldResolver.EnumValue("RewardStyle", "Supress");
            return _rewardStyleSupress;
        }

        private static void EnsureLocales()
        {
            if (_locEn >= 0) return;
            _locEn = FieldResolver.EnumValue("Strings.Localization", "English");
            _locJa = FieldResolver.EnumValue("Strings.Localization", "Japanese");
            _locKo = FieldResolver.EnumValue("Strings.Localization", "Korean");
            _locTc = FieldResolver.EnumValue("Strings.Localization", "ChineseTC");
            _locSc = FieldResolver.EnumValue("Strings.Localization", "ChineseSC");
        }

        /// <summary>Returns the live SongData and PackData objects once loaded.</summary>
        internal static bool TryGetAssets(out IntPtr songData, out IntPtr packData)
        {
            songData = IntPtr.Zero;
            packData = IntPtr.Zero;

            if (_unusable) return false;

            GameSchema.EnsureInitialized();
            if (GameSchema.DataAccessSongDataField == IntPtr.Zero ||
                GameSchema.DataAccessPackDataField == IntPtr.Zero)
            {
                _unusable = true;
                Diagnostics.Error("the game's data assets could not be found in this build; " +
                                  "no custom song will be registered");
                return false;
            }

            songData = RuntimeOffsets.ReadStaticPtr(GameSchema.DataAccessSongDataField);
            packData = RuntimeOffsets.ReadStaticPtr(GameSchema.DataAccessPackDataField);

            if (!Memory.LooksLikeObject(songData) || !Memory.LooksLikeObject(packData)) return false;

            if (!Offsets.Resolve(songData, packData))
            {
                _unusable = true;
                return false;
            }

            return true;
        }

        /// <summary>Returns the base names of all shipped songs.</summary>
        internal static HashSet<string> ShippedNames()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!TryGetAssets(out IntPtr songData, out _)) return names;

            IntPtr songs = Memory.Ptr(songData + SongDataAllSongs);
            if (!Memory.LooksLikeObject(songs)) return names;

            int count = RuntimeOffsets.ArrayLength(songs) - ById.Count;
            if (count < 0) count = 0;

            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            for (int i = 0; i < count; i++)
            {
                IntPtr slot = songs + dataOffset + i * SongInfoSize;
                string text = Memory.Text(Memory.Ptr(slot + SongInfoBaseName));
                if (text != null) names.Add(text);
            }

            return names;
        }

        /// <summary>Filters out custom songs whose base names collide with shipped songs.</summary>
        internal static List<ChartInfo> SettleNames(List<ChartInfo> charts, IntPtr songData)
        {
            var admitted = new List<ChartInfo>(charts.Count);

            IntPtr songs = Memory.Ptr(songData + SongDataAllSongs);
            int count = RuntimeOffsets.ArrayLength(songs);
            var taken = new HashSet<string>(StringComparer.Ordinal);

            const int SlotsToCheck = 4;
            int stride = SongInfoSize;
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            long byteLength = Memory.ArrayBytes(songs);

            for (int i = 0; i < count && byteLength > 0 && (long)(i + 1) * stride <= byteLength; i++)
            {
                IntPtr slot = songs + dataOffset + i * stride;

                ushort id = Memory.U16(slot + SongInfoId);
                if (i < SlotsToCheck && id != 0 && id != (ushort)i)
                {
                    Diagnostics.Error($"the song table does not index the way this build expects " +
                                      $"(slot {i} carries id {id}, not {i}); no custom song was " +
                                      "registered, because their names cannot be checked against the game's");
                    return admitted;
                }

                string text = Memory.Text(Memory.Ptr(slot + SongInfoBaseName));
                if (text != null) taken.Add(text);
            }

            foreach (ChartInfo chart in charts)
            {
                if (taken.Contains(chart.BaseName))
                {
                    Diagnostics.WarnRelease($"'{chart.BaseName}' is already the name of a song this game " +
                                            $"has, so '{chart.FolderName}' was not loaded. Change the id " +
                                            "in its if file.");
                    continue;
                }

                taken.Add(chart.BaseName);
                admitted.Add(chart);
                ChartCatalog.Adopt(chart);
                ShaderCatalog.Adopt(chart);
            }

            return admitted;
        }

        /// <summary>Rebuilds the custom tail of SongData and PackData and refreshes game indexes.</summary>
        internal static int ReplaceCustoms(IntPtr songData, IntPtr packData, List<ChartInfo> charts,
                                           List<PackManifest> packs)
        {
            IntPtr oldSongs = Memory.Ptr(songData + SongDataAllSongs);
            if (!Memory.LooksLikeObject(oldSongs)) { Diagnostics.Warn("SongData has no song array"); return 0; }

            int oldCount = RuntimeOffsets.ArrayLength(oldSongs);
            if (oldCount <= 0) { Diagnostics.Warn("SongData has no songs to take a template from"); return 0; }

            int shipped = oldCount - ById.Count;
            if (shipped < 0) shipped = 0;

            int newCount = shipped + charts.Count;
            if (newCount <= 0) return 0;

            IntPtr chartTemplate = FirstCharts(oldSongs, oldCount);
            if (chartTemplate == IntPtr.Zero) return 0;

            IntPtr titleTemplate = FirstReadings(oldSongs, oldCount);

            _buildingHandles = new List<IntPtr>();
            try
            {
                List<PackGroup> groups = BuildGroups(packData, charts, packs);
                if (groups == null) return 0;

                if (!PackSetup.ApplyPackAssets(packs))
                {
                    Diagnostics.Error("the custom packs could not be given their rows; the custom songs were " +
                                      "not added");
                    return 0;
                }

                var placement = new Dictionary<ChartInfo, (PackGroup Group, int Index)>();
                foreach (PackGroup group in groups)
                    for (int i = 0; i < group.Songs.Count; i++)
                        placement[group.Songs[i]] = (group, i);

                IntPtr songs = Root(NewArray(oldSongs, newCount));
                if (songs == IntPtr.Zero) return 0;

                int stride = SongInfoSize;
                int dataOffset = RuntimeOffsets.ArrayDataOffset;
                long shippedBytes = (long)shipped * stride;
                if (shippedBytes > 0)
                {
                    Buffer.MemoryCopy((void*)(oldSongs + dataOffset),
                                      (void*)(songs + dataOffset),
                                      shippedBytes, shippedBytes);
                }

                ChartCatalog.Reset();
                ShaderCatalog.Reset();
                ShaderD3D11.RetireAllPixelShaders();
                JacketCatalog.BeginRebuild();

                int suppress = EnsureRewardStyleSupress();
                for (int i = 0; i < charts.Count; i++)
                {
                    int id = shipped + i;
                    IntPtr slot = (IntPtr)((long)songs + dataOffset + (long)id * stride);

                    Buffer.MemoryCopy((void*)(oldSongs + dataOffset), (void*)slot, stride, stride);

                    Memory.WritePtr(slot + SongInfoTitleReading, BuildReadings(titleTemplate, charts[i].Names));
                    Memory.WritePtr(slot + SongInfoArtistReading, Str(charts[i].Composer));

                    Memory.WriteU16(slot + SongInfoId, (ushort)id);
                    Memory.WritePtr(slot + SongInfoBaseName, Str(charts[i].BaseName));

                    Memory.WriteF32(slot + SongInfoPreviewStart, charts[i].PreviewStart);
                    Memory.WriteF32(slot + SongInfoPreviewEnd, charts[i].PreviewEnd);

                    if (suppress >= 0) Memory.WriteI32(slot + SongInfoRewardStyle, suppress);
                    if (Offsets.Song.Copyright >= 0) Memory.WritePtr(slot + Offsets.Song.Copyright, IntPtr.Zero);
                    if (Offsets.Song.IsDiveRecord >= 0) Memory.WriteU8(slot + Offsets.Song.IsDiveRecord, 0);
                    if (Offsets.Song.DiveRecordIndex >= 0) Memory.WriteI32(slot + Offsets.Song.DiveRecordIndex, 0);

                    IntPtr chartInfos = BuildCharts(chartTemplate, charts[i]);
                    Memory.WritePtr(slot + SongInfoCharts, chartInfos);
                    JacketCatalog.RegisterCharts(chartInfos, charts[i]);

                    Diagnostics.Info($"probe: rebuild slot={id} songId={Memory.U16(slot + SongInfoId)} " +
                                     $"charts=0x{chartInfos.ToInt64():X} base='{charts[i].BaseName}'");

                    if (placement.TryGetValue(charts[i], out (PackGroup group, int index) at))
                        WriteSongId(at.group.SongIds, at.index, (ushort)id);
                }

                Memory.WritePtr(songData + SongDataAllSongs, songs);

                ById.Clear();
                ByBaseName.Clear();
                IllustratorShown.Clear();

                for (int i = 0; i < charts.Count; i++)
                {
                    ushort id = (ushort)(shipped + i);
                    ById[id] = charts[i];
                    ByBaseName[charts[i].BaseName] = id;
                    ChartCatalog.Adopt(charts[i]);
                    ShaderCatalog.Adopt(charts[i]);
                }

                ShaderRuntime.PrepareBlit();
                ShaderD3D11.Prewarm(ShaderCatalog.AllShaders());

                if (!WritePackTable(packData, groups)) return 0;

                for (int i = 0; i < charts.Count; i++)
                {
                    int id = shipped + i;
                    PackSetup.SetSongText(PackSetup.SongText.Title, id, charts[i].Names);
                    PackSetup.SetSongText(PackSetup.SongText.Artist, id, charts[i].Composer);
                    PackSetup.SetSongText(PackSetup.SongText.Illustrator, id, IllustratorOf(charts[i], 0));
                }

                Refresh(songData);

                _retiredHandles.AddRange(_activeHandles);
                _activeHandles = _buildingHandles;
                _buildingHandles = null;
                return charts.Count;
            }
            finally
            {
                if (_buildingHandles != null)
                {
                    ReleaseHandles(_buildingHandles);
                    _buildingHandles = null;
                }
            }
        }

        private sealed class PackGroup
        {
            internal ushort PackId;
            internal List<ChartInfo> Songs;
            internal IntPtr SongIds;
        }

        internal static readonly Dictionary<(bool GamePictures, string Id), ushort> PackIds = new();

        private static List<PackGroup> BuildGroups(IntPtr packData, List<ChartInfo> charts, List<PackManifest> packs)
        {
            IntPtr oldPacks = Memory.Ptr(packData + PackDataPacks);
            if (!Memory.LooksLikeObject(oldPacks)) { Diagnostics.Warn("PackData has no pack array"); return null; }

            int oldCount = RuntimeOffsets.ArrayLength(oldPacks);
            int officialNext = NextOfficialPackId(oldPacks, oldCount);

            var wanted = new HashSet<(bool GamePictures, string Id)>();
            foreach (PackManifest pack in packs) wanted.Add((pack.UseGamePictures, pack.Id));
            foreach (var key in new List<(bool GamePictures, string Id)>(PackIds.Keys))
                if (!wanted.Contains(key)) PackIds.Remove(key);

            var groups = new List<PackGroup>();
            var byManifest = new Dictionary<PackManifest, List<ChartInfo>>();
            foreach (PackManifest pack in packs) byManifest[pack] = new List<ChartInfo>();

            foreach (ChartInfo chart in charts)
            {
                if (chart.Pack == null || !byManifest.TryGetValue(chart.Pack, out List<ChartInfo> songs))
                {
                    Diagnostics.Error("a custom song names a pack that was not imported; the custom packs " +
                                      "were not written");
                    return null;
                }
                songs.Add(chart);
            }

            var usedIds = new HashSet<ushort>();
            foreach (PackManifest pack in packs)
            {
                var key = (pack.UseGamePictures, pack.Id);
                if (byManifest[pack].Count > 0 && PackIds.TryGetValue(key, out ushort existingId))
                    usedIds.Add(existingId);
            }

            LivePacks.Clear();
            int candidate = officialNext;
            foreach (PackManifest pack in packs)
            {
                var key = (pack.UseGamePictures, pack.Id);
                List<ChartInfo> songs = byManifest[pack];
                if (songs.Count == 0)
                {
                    pack.PackId = -1;
                    PackIds.Remove(key);
                    continue;
                }

                if (!PackIds.TryGetValue(key, out ushort packId))
                {
                    while (usedIds.Contains((ushort)candidate)) candidate++;
                    packId = (ushort)candidate++;
                    PackIds[key] = packId;
                    usedIds.Add(packId);
                }
                else if (packId < officialNext)
                {
                    Diagnostics.Error("PackData.PackInfo and SongCatalog.PackIds are out of step; " +
                                      "the custom packs were not written");
                    return null;
                }

                pack.PackId = packId;
                groups.Add(new PackGroup { PackId = packId, Songs = songs });
                LivePacks[packId] = pack;
            }

            foreach (PackGroup group in groups)
            {
                group.SongIds = AllocateSongIds(packData, group.Songs.Count);
                if (group.SongIds == IntPtr.Zero) return null;
            }

            return groups;
        }

        private static int NextOfficialPackId(IntPtr packs, int count)
        {
            int next = 0;
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            for (int i = 0; i < count; i++)
            {
                IntPtr row = packs + dataOffset + i * PackInfoSize;
                if (IsCustomRow(row)) continue;
                int id = Memory.U16(row + PackInfoId);
                if (id >= next) next = id + 1;
            }
            return next;
        }

        private static bool IsCustomRow(IntPtr row) =>
            string.Equals(Memory.Text(Memory.Ptr(row + PackInfoSlug), 16), "custom", StringComparison.Ordinal);

        private static bool WritePackTable(IntPtr packData, List<PackGroup> groups)
        {
            IntPtr oldPacks = Memory.Ptr(packData + PackDataPacks);
            if (!Memory.LooksLikeObject(oldPacks)) { Diagnostics.Warn("PackData has no pack array"); return false; }

            int oldCount = RuntimeOffsets.ArrayLength(oldPacks);
            int stride = PackInfoSize;
            int dataOffset = RuntimeOffsets.ArrayDataOffset;

            IntPtr template = IntPtr.Zero;
            var officialRows = new List<IntPtr>();
            for (int i = 0; i < oldCount; i++)
            {
                IntPtr row = oldPacks + dataOffset + i * stride;
                if (IsCustomRow(row)) continue;

                officialRows.Add(row);
                if (template == IntPtr.Zero) template = row;
            }

            if (template == IntPtr.Zero)
            {
                Diagnostics.Error("the game's pack table has no shipped row to take a shape from; " +
                                  "the custom packs were not written");
                return false;
            }

            IntPtr fresh = Root(NewArray(oldPacks, groups.Count + officialRows.Count));
            if (fresh == IntPtr.Zero) return false;

            int at = 0;
            Buffer.MemoryCopy((void*)officialRows[0], (void*)(fresh + dataOffset), stride, stride);
            at++;

            foreach (PackGroup group in groups)
            {
                IntPtr destination = fresh + dataOffset + at * stride;
                Buffer.MemoryCopy((void*)template, (void*)destination, stride, stride);

                Memory.WriteU16(destination + PackInfoId, group.PackId);
                Memory.WritePtr(destination + PackInfoSlug, Str("custom"));
                Memory.WritePtr(destination + PackInfoSongs, group.SongIds);
                if (Offsets.Pack.ExternalURL >= 0)
                    Memory.WritePtr(destination + Offsets.Pack.ExternalURL, IntPtr.Zero);
                at++;
            }

            for (int i = 1; i < officialRows.Count; i++)
            {
                IntPtr destination = fresh + dataOffset + at * stride;
                Buffer.MemoryCopy((void*)officialRows[i], (void*)destination, stride, stride);
                at++;
            }

            Memory.WritePtr(packData + PackDataPacks, fresh);
            PackSetup.RefreshLookup(packData);
            return true;
        }

        /// <summary>Song count of a pack in the live table, or false when absent.</summary>
        internal static bool LivePackSongCount(ushort packId, out int count)
        {
            count = 0;
            if (!TryGetAssets(out _, out IntPtr packData)) return false;

            IntPtr packs = Memory.Ptr(packData + Offsets.PackData.Packs);
            if (!Memory.LooksLikeObject(packs)) return false;

            int rows = RuntimeOffsets.ArrayLength(packs);
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            for (int i = 0; i < rows; i++)
            {
                IntPtr pack = packs + dataOffset + i * PackInfoSize;
                if (Memory.U16(pack + PackInfoId) != packId) continue;

                IntPtr songs = Memory.Ptr(pack + PackInfoSongs);
                count = RuntimeOffsets.ArrayLength(songs);
                return true;
            }

            return false;
        }

        private static string IllustratorOf(ChartInfo info, int difficulty) =>
            info.Illustrators == null ? string.Empty : info.Illustrators[difficulty];

        private static bool VariesByDifficulty(ChartInfo info)
        {
            string[] names = info.Illustrators;
            if (names == null) return false;
            for (int i = 1; i < names.Length; i++)
                if (names[i] != names[0]) return true;
            return false;
        }

        /// <summary>Updates the song's illustrator text for the selected difficulty when illustrators differ.</summary>
        internal static void ShowIllustrator(ushort songId, byte difficultyFlag)
        {
            int difficulty = DifficultyIndexOf(difficultyFlag);
            if (difficulty < 0) return;
            if (!ById.TryGetValue(songId, out ChartInfo info)) return;
            if (!VariesByDifficulty(info)) return;
            if (IllustratorShown.TryGetValue(songId, out int shown) && shown == difficulty) return;

            if (PackSetup.SetSongText(PackSetup.SongText.Illustrator, songId, info.Illustrators[difficulty]))
                IllustratorShown[songId] = difficulty;
        }

        private static void Refresh(IntPtr songData)
        {
            Memory.WritePtr(songData + SongDataNameIndex, IntPtr.Zero);
            Memory.WritePtr(songData + SongDataAvailability, IntPtr.Zero);

            IntPtr method = MethodResolver.MethodInfoOf("SongData", "OnAfterDeserialize", 0);
            if (method == IntPtr.Zero)
            {
                Diagnostics.Error("SongData.OnAfterDeserialize could not be found; the new songs will not show");
                return;
            }

            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, songData, null, ref raised);
            if (raised != IntPtr.Zero)
                Diagnostics.Error($"the game's song list refresh raised: {Raised.Text(raised)}");

            Diagnostics.Info("song list rebuilt");
        }

        private static IntPtr BuildReadings(IntPtr template, string[] names)
        {
            if (!Memory.LooksLikeObject(template)) return IntPtr.Zero;
            if (names == null || names.Length != 5)
            {
                Diagnostics.Error("the song name does not have five language slots");
                return IntPtr.Zero;
            }

            int locales = RuntimeOffsets.ArrayLength(template);
            if (locales <= 0 || locales > LocaleLimit)
            {
                Diagnostics.Warn($"the shipped title readings hold no locale count ({locales}); " +
                                 $"'{names[0]}' keeps its name from the localisation table");
                return IntPtr.Zero;
            }

            IntPtr array = NewArray(template, locales);
            if (array == IntPtr.Zero) return IntPtr.Zero;

            EnsureLocales();
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            for (int i = 0; i < locales; i++)
                Memory.WritePtr(array + dataOffset + i * IntPtr.Size, Str(ReadingFor(names, i)));

            return Root(array);
        }

        private static string ReadingFor(string[] names, int locale)
        {
            if (locale == _locEn) return names[2];
            if (locale == _locJa) return names[3];
            if (locale == _locKo) return names[4];
            if (locale == _locTc) return names[1];
            if (locale == _locSc) return names[0];
            return names[2];
        }

        private static IntPtr BuildCharts(IntPtr template, ChartInfo info)
        {
            IntPtr array = NewArray(template, ChartInfo.Difficulties);
            if (array == IntPtr.Zero) return IntPtr.Zero;

            byte[] flags = EnsureDifficultyFlags();
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            IntPtr source = template + dataOffset;

            for (int d = 0; d < ChartInfo.Difficulties; d++)
            {
                IntPtr slot = array + dataOffset + d * ChartInfoSize;
                Buffer.MemoryCopy((void*)source, (void*)slot, ChartInfoSize, ChartInfoSize);

                if (info.NoChart[d])
                {
                    Memory.WritePtr(slot + ChartInfoId, Str(info.BaseName + "_" + (d + 1)));
                    Memory.WriteU8(slot + ChartInfoAvailable, 0);
                    Memory.WriteU8(slot + ChartInfoDifficulty, flags[d]);
                }
                else
                {
                    Memory.WritePtr(slot + ChartInfoId, Str(Path.GetFileName(info.ChartPaths[d])));
                    Memory.WriteU8(slot + ChartInfoAvailable, 1);
                    Memory.WriteU8(slot + ChartInfoDifficulty, flags[d]);
                }

                string charter = info.Charters[d] ?? string.Empty;
                Memory.WritePtr(slot + ChartInfoDesigner, BuildChartDesigner(charter));
                Memory.WritePtr(slot + ChartInfoJacketDesigner, Str(IllustratorOf(info, d)));

                int? level = info.Level[d];
                Memory.WriteI32(slot + ChartInfoRating, level ?? 0);
                Memory.WritePtr(slot + ChartInfoSection,
                                Str(level is int rated
                                    ? rated.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                    : string.Empty));
            }

            return Root(array);
        }

        private static IntPtr BuildChartDesigner(string charter)
        {
            if (_stringClass == IntPtr.Zero && !InteropTypeIndex.Resolve("System.String", out _stringClass))
                return IntPtr.Zero;

            if (string.IsNullOrEmpty(charter))
                return Root(IL2CPP.il2cpp_array_new(_stringClass, 0));

            IntPtr arr = IL2CPP.il2cpp_array_new(_stringClass, 1);
            if (arr != IntPtr.Zero)
                Memory.WritePtr(arr + RuntimeOffsets.ArrayDataOffset, Str(charter));
            return Root(arr);
        }

        private static IntPtr AllocateSongIds(IntPtr packData, int count)
        {
            IntPtr packs = Memory.Ptr(packData + PackDataPacks);
            if (RuntimeOffsets.ArrayLength(packs) <= 0)
            {
                Diagnostics.Warn("PackData has no packs to take a template from");
                return IntPtr.Zero;
            }

            IntPtr template = Memory.Ptr(packs + RuntimeOffsets.ArrayDataOffset + PackInfoSongs);
            if (!Memory.LooksLikeObject(template))
            {
                Diagnostics.Warn("a shipped pack has no song ids");
                return IntPtr.Zero;
            }

            return Root(NewArray(template, count));
        }

        private static IntPtr FirstCharts(IntPtr songs, int count)
        {
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            for (int i = 0; i < count; i++)
            {
                IntPtr charts = Memory.Ptr(songs + dataOffset + i * SongInfoSize + SongInfoCharts);
                if (RuntimeOffsets.ArrayLength(charts) >= ChartInfo.Difficulties)
                    return charts;
            }

            Diagnostics.Warn("no shipped song has four difficulty records to take a shape from");
            return IntPtr.Zero;
        }

        private static IntPtr FirstReadings(IntPtr songs, int count)
        {
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            for (int i = 0; i < count; i++)
            {
                IntPtr readings = Memory.Ptr(songs + dataOffset + i * SongInfoSize + SongInfoTitleReading);
                if (RuntimeOffsets.ArrayLength(readings) > 0)
                    return readings;
            }

            Diagnostics.Warn("no shipped song carries a title-reading array to take a shape from");
            return IntPtr.Zero;
        }

        /// <summary>Allocates a larger array of the same element type and copies existing entries.</summary>
        internal static IntPtr GrowArray(IntPtr like, int count, bool root = true)
        {
            int oldCount = RuntimeOffsets.ArrayLength(like);
            IntPtr grown = NewArray(like, count);
            if (grown == IntPtr.Zero) return IntPtr.Zero;

            int stride = ElementStride(like, oldCount);
            if (stride <= 0) return IntPtr.Zero;

            long bytes = (long)oldCount * stride;
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            if (bytes > 0)
                Buffer.MemoryCopy((void*)(like + dataOffset), (void*)(grown + dataOffset), bytes, bytes);

            return root ? Root(grown) : grown;
        }

        /// <summary>Allocates an empty array of the same element type.</summary>
        internal static IntPtr NewArray(IntPtr like, int count)
        {
            IntPtr klass = IL2CPP.il2cpp_object_get_class(like);
            IntPtr element = IL2CPP.il2cpp_class_get_element_class(klass);
            if (element == IntPtr.Zero) { Diagnostics.Warn("an array has no element class"); return IntPtr.Zero; }

            IntPtr array = IL2CPP.il2cpp_array_new(element, (ulong)count);
            if (array == IntPtr.Zero) Diagnostics.Warn($"could not allocate an array of {count}");
            return array;
        }

        private static int ElementStride(IntPtr array, int count)
        {
            if (count <= 0) return 0;
            return (int)(IL2CPP.il2cpp_array_get_byte_length(array) / (ulong)count);
        }

        private static void WriteSongId(IntPtr array, int index, ushort value) =>
            Memory.WriteU16(array + RuntimeOffsets.ArrayDataOffset + index * GameSchema.SongIdSize, value);

        private static IntPtr Str(string text) =>
            Root(IL2CPP.ManagedStringToIl2Cpp(text));

        private static List<IntPtr> _activeHandles = new();
        private static readonly List<IntPtr> _retiredHandles = new();
        private static List<IntPtr> _buildingHandles;

        internal static void ReleaseRetired() => ReleaseHandles(_retiredHandles);

        private static IntPtr Root(IntPtr value)
        {
            if (value != IntPtr.Zero)
            {
                IntPtr handle = IL2CPP.il2cpp_gchandle_new(value, false);
                if (handle != IntPtr.Zero)
                    (_buildingHandles ?? _activeHandles).Add(handle);
            }
            return value;
        }

        private static void ReleaseHandles(List<IntPtr> handles)
        {
            foreach (IntPtr handle in handles)
                IL2CPP.il2cpp_gchandle_free(handle);
            handles.Clear();
        }
    }
}
