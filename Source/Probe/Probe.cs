#if DEBUG
using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Debug-only reporting for startup, registration, and runtime counters.</summary>
    internal static class Probe
    {
        private static int SongInfoSize => Offsets.Song.Size;
        private static int SongInfoId => Offsets.Song.Id;
        private static int SongInfoBaseName => Offsets.Song.BaseName;
        private static int SongInfoCharts => Offsets.Song.Charts;
        private static int SongInfoTitleReading => Offsets.Song.TitleReading;
        private static int SongInfoArtistReading => Offsets.Song.ArtistReading;

        internal static void Startup(string chartsFolder, bool codecReady, int installed, int attempted)
        {
            line($"charts folder   {chartsFolder ?? "<none>"}");
            line($"charts folder exists? {chartsFolder != null && System.IO.Directory.Exists(chartsFolder)}");
            line($"chart decoder   {(codecReady ? "reached" : "NOT REACHED")}");
            line($"hooks           {installed}/{attempted}");
            line($"offsets         {FieldResolver.Stats()}");

            long baseAddress = GameAssembly.Base.ToInt64();
            line($"game assembly   0x{baseAddress:X}" +
                 (baseAddress == 0 ? "  <-- NOT FOUND; no hook can work" : ""));
        }

        internal static void Imported(ChartInfo info, int audioIndex, int audioBytes, int jacketCount)
        {
            line($"kept '{Path(info)}' as '{info.BaseName}', audio index {audioIndex} ({audioBytes} bytes), " +
                 $"jackets built {jacketCount}");
            line($"  name='{info.Name}' composer='{info.Composer}' illust={Slots(info.Illustrators)}");
            line($"  levels={Slots(info.Level)} charters={Slots(info.Charters)}");
            line($"  preview={info.PreviewStart}..{info.PreviewEnd}s");
            line($"  audio={System.IO.Path.GetFileName(info.SongPath)} jackets={Jackets(info)} " +
                 $"background={Backgrounds(info)}");
        }

        private static string Jackets(ChartInfo info)
        {
            var names = new List<string>(ChartInfo.Difficulties);
            foreach (string path in info.JacketPaths) names.Add(System.IO.Path.GetFileName(path));
            int distinct = new HashSet<string>(names, StringComparer.Ordinal).Count;
            return string.Join(", ", names) + (distinct == 1 ? "  (one file)" : $"  ({distinct} files)");
        }

        private static string Backgrounds(ChartInfo info)
        {
            if (info.BackgroundPaths == null) return "(none; the game's own)";
            var names = new string[ChartInfo.Difficulties];
            for (int d = 0; d < names.Length; d++)
            {
                string path = info.BackgroundPaths[d];
                names[d] = path == null ? "-" : System.IO.Path.GetFileName(path);
            }
            return string.Join("/", names);
        }

        private static string Slots(string[] values)
        {
            if (values == null) return "(none)";
            var text = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
                text[i] = string.IsNullOrEmpty(values[i]) ? "-" : values[i];
            return string.Join("/", text);
        }

        private static string Slots(int?[] values)
        {
            if (values == null) return "(none)";
            var text = new string[values.Length];
            for (int i = 0; i < values.Length; i++) text[i] = values[i]?.ToString() ?? "-";
            return string.Join("/", text);
        }

        internal static void Before(IntPtr songData, IntPtr packData, IntPtr packAssets)
        {
            line("--- before ---");
            line($"resolve         DataAccess ok, SongData=0x{songData.ToInt64():X} " +
                 $"PackData=0x{packData.ToInt64():X} PackAssets=0x{packAssets.ToInt64():X}");
            line($"sizes           {Sizes(songData, packData, packAssets)}");
        }

        internal static void After(IntPtr songData, IntPtr packData, IntPtr packAssets, List<ChartInfo> charts)
        {
            line("--- after ---");
            line($"sizes           {Sizes(songData, packData, packAssets)}");

            IntPtr songs = ArrayAt(songData, "SongData", "allSongInfo");
            int count = Length(songs);
            line($"allSongInfo     {count} entries");

            for (int i = 0; i < charts.Count; i++)
            {
                int index = count - charts.Count + i;
                if (index < 0) break;
                DumpSong(songs, index, charts[i]);
            }

            DumpPack(packData);
            DumpPackVisuals(packAssets);
        }

        internal static string Status() =>
            $"chart={Hooks.ChartLoadCalls}/{Hooks.ChartLoadServed} " +
            $"audName={Hooks.AudioNameCalls}/{Hooks.AudioNameHits} " +
            $"audRead={Hooks.AudioReadCalls}/{Hooks.AudioReadServed} " +
            $"songJkt={Hooks.SongJacketCalls}/{Hooks.SongJacketMatched} " +
            $"askedNoPicture={Hooks.SongJacketAsked} " +
            $"rel={Hooks.ReleaserCalls}/{Hooks.ReleaserClaimed} " +
            $"chartJkt={Hooks.ChartJacketCalls}/{Hooks.ChartJacketMatched} " +
            $"blk={Hooks.BlockingCalls}/{Hooks.BlockingClaimed} " +
            $"bg={Hooks.BackgroundCalls}/{Hooks.BackgroundMatched} " +
            $"gate={Hooks.PlayGateCalls}/{Hooks.PlayGateYes} " +
            $"state={Hooks.DifficultyAsked}/{Hooks.DifficultyOurs} " +
            $"unlock={Hooks.UnlockFills}/{Hooks.UnlockHidden} " +
            $"apply={Hooks.ApplyCalls}/{Hooks.ApplyReloaded} " +
            $"diff={Selection.AppliedDifficulty} song={Selection.AppliedSong} " +
            $"pack={Hooks.PackDifficultyCalls}/{Hooks.PackCardsRebuilt} " +
            $"packs={SongCatalog.CustomPackCount} " +
            $"switch={Hooks.SceneSwitchCalls}@{Hooks.SceneSwitchLastState}" +
            (Hooks.WaitProgress() is string waiting ? $" wait={waiting}" : "") + " " +
            $"jackets={JacketCatalog.Asked}/{JacketCatalog.Claimed} " +
            $"backgrounds={BackgroundCatalog.Count} cs={Hooks.ChartStarts} " +
            $"vid={VideoBackground.State} vidN={VideoBackground.Starts} " +
            $"vidskew={VideoBackground.Skew:F3} " +
            $"hold={VideoBackground.Holds}/{VideoBackground.Resumes} " +
            $"reads={AudioCatalog.Served}/{AudioCatalog.ServedBytes} " +
            $"ifcl={CustomResults.Reads}/{CustomResults.Served} " +
            $"upd={CustomResults.Updates}/{CustomResults.Merged} saved={CustomResults.Saves} " +
            $"late={CustomResults.Late} " +
            $"enc={CustomResults.EncounterWrites}/{CustomResults.EncounterDropped} " +
            $"keyfix={ResultKeys.Refiled}";

        private static string Sizes(IntPtr songData, IntPtr packData, IntPtr packAssets)
        {
            int filtered = GameSchema.SongDataFilteredSongsOffset >= 0 && Memory.LooksLikeObject(songData)
                ? Length(Memory.Ptr(songData + GameSchema.SongDataFilteredSongsOffset)) : -1;
            int nameIdx = GameSchema.SongDataNameIndexOffset >= 0 && Memory.LooksLikeObject(songData)
                ? RuntimeOffsets.CollectionCount(Memory.Ptr(songData + GameSchema.SongDataNameIndexOffset)) : -1;

            return $"allSongInfo={Length(ArrayAt(songData, "SongData", "allSongInfo"))} " +
                   $"filtered={filtered} nameIndex={nameIdx} " +
                   $"packInfo={Length(ArrayAt(packData, "PackData", "PackInfo"))} " +
                   $"packToAssets={Length(ArrayAt(packAssets, "PackSelectSceneAssets", "packToAssets"))}";
        }

        private static void DumpSong(IntPtr songs, int index, ChartInfo expected)
        {
            int dataOffset = RuntimeOffsets.ArrayDataOffset;
            IntPtr song = songs + dataOffset + index * SongInfoSize;

            int id = Memory.I32(song + SongInfoId) & 0xFFFF;
            string baseName = Memory.Text(Memory.Ptr(song + SongInfoBaseName), 128);
            IntPtr chartArray = Memory.Ptr(song + SongInfoCharts);
            IntPtr title = Memory.Ptr(song + SongInfoTitleReading);
            IntPtr artist = Memory.Ptr(song + SongInfoArtistReading);

            line($"song[{index}]       id={id} base='{baseName}' charts={Length(chartArray)} " +
                 $"readings={(title == IntPtr.Zero ? "null" : "set")} " +
                 $"artist(ptr)={(artist == IntPtr.Zero ? "null" : "set")} " +
                 $"preview={Memory.F32(song + Offsets.Song.PreviewStart)}.." +
                 $"{Memory.F32(song + Offsets.Song.PreviewEnd)}s " +
                 $"reward={Memory.I32(song + Offsets.Song.RewardStyle)}");

            if (baseName != expected.BaseName)
                line($"  !! base name is '{baseName}', expected '{expected.BaseName}'");

            if (chartArray != IntPtr.Zero && Length(chartArray) > 0)
            {
                IntPtr chart = chartArray + dataOffset;
                IntPtr designerPtr = Memory.Ptr(chart + Offsets.Chart.Designer);
                string designer = Memory.LooksLikeObject(designerPtr) && Length(designerPtr) > 0
                    ? Memory.Text(Memory.Ptr(designerPtr + dataOffset), 128)
                    : string.Empty;

                line($"  chart[0]      id='{Memory.Text(Memory.Ptr(chart + Offsets.Chart.Id), 128)}' " +
                     $"available={Memory.U8(chart + Offsets.Chart.Available)} " +
                     $"difficulty={Memory.U8(chart + Offsets.Chart.Difficulty)} " +
                     $"designer='{designer}' " +
                     $"rating={Memory.I32(chart + Offsets.Chart.Rating)} " +
                     $"section='{Memory.Text(Memory.Ptr(chart + Offsets.Chart.Section), 16)}'");
            }
        }

        private static void DumpPack(IntPtr packData)
        {
            IntPtr packs = ArrayAt(packData, "PackData", "PackInfo");
            int count = Length(packs);
            int stride = Stride(packs, count);
            int dataOffset = RuntimeOffsets.ArrayDataOffset;

            for (int i = 0; i < count && i < 12; i++)
            {
                IntPtr pack = packs + dataOffset + i * stride;
                line($"pack[{i}]         id={Memory.U16(pack + Offsets.Pack.Id)} " +
                     $"slug='{Memory.Text(Memory.Ptr(pack + Offsets.Pack.Slug), 64)}' " +
                     $"songs={Length(Memory.Ptr(pack + Offsets.Pack.Songs))}");
            }
        }

        private static void DumpPackVisuals(IntPtr packAssets)
        {
            if (!Memory.LooksLikeObject(packAssets)) { line("pack visuals    NOT REACHED"); return; }

            IntPtr table = ArrayAt(packAssets, "PackSelectSceneAssets", "packToAssets");
            int count = Length(table);
            int stride = Stride(table, count);
            int dataOffset = RuntimeOffsets.ArrayDataOffset;

            line($"pack visuals    assets=0x{packAssets.ToInt64():X} table=0x{table.ToInt64():X} " +
                 $"{count} rows of {stride} bytes");

            int backing = FieldResolver.Lookup("SongSelectPackAssets", "BackingImageNonCompleted");
            for (int i = 0; i < count; i++)
            {
                IntPtr row = table + dataOffset + i * stride;
                line($"  row[{i}]        at=0x{row.ToInt64():X} first=0x{Memory.Ptr(row).ToInt64():X} " +
                     $"backing={(backing < 0 ? "(no field)" : $"0x{Memory.Ptr(row + backing).ToInt64():X}")}");
            }
        }

        private static int Stride(IntPtr array, int count)
        {
            if (!Memory.LooksLikeObject(array) || count <= 0) return 0;
            try { return (int)(IL2CPP.il2cpp_array_get_byte_length(array) / (ulong)count); }
            catch (Exception) { return 0; }
        }

        private static IntPtr ArrayAt(IntPtr obj, string type, string field)
        {
            if (!Memory.LooksLikeObject(obj)) return IntPtr.Zero;
            int offset = FieldResolver.Lookup(type, field);
            return offset >= 0 ? Memory.Ptr(obj + offset) : IntPtr.Zero;
        }

        private static int Length(IntPtr array) =>
            Memory.LooksLikeObject(array) ? RuntimeOffsets.ArrayLength(array) : -1;

        private static string Path(ChartInfo info) => System.IO.Path.GetFileName(info.Folder);

        private static void line(string text) => Diagnostics.Info("probe: " + text);
    }
}
#endif
