using System;

namespace InFalsusChartLoader
{
    /// <summary>Resolved field offsets inside the game's song, chart, and pack records.</summary>
    internal static class Offsets
    {
        internal const int Unresolved = -1;

        internal static class Note
        {
            internal static int Side = Unresolved;
            internal static int Type = Unresolved;
            internal static int StartMs = Unresolved;
            internal static int EndMs = Unresolved;
        }

        internal static class SongData
        {
            internal static int AllSongs = Unresolved;
            internal static int NameIndex = Unresolved;
            internal static int Availability = Unresolved;
        }

        internal static class PackData
        {
            internal static int Packs = Unresolved;
        }

        internal static class Song
        {
            internal static int Size = Unresolved;
            internal static int Id = Unresolved;
            internal static int BaseName = Unresolved;
            internal static int Charts = Unresolved;
            internal static int PreviewStart = Unresolved;
            internal static int PreviewEnd = Unresolved;
            internal static int TitleReading = Unresolved;
            internal static int ArtistReading = Unresolved;
            internal static int RewardStyle = Unresolved;
            internal static int Copyright = Unresolved;
            internal static int IsDiveRecord = Unresolved;
            internal static int DiveRecordIndex = Unresolved;
        }

        internal static class Chart
        {
            internal static int Size = Unresolved;
            internal static int Id = Unresolved;
            internal static int Available = Unresolved;
            internal static int Difficulty = Unresolved;
            internal static int Designer = Unresolved;
            internal static int JacketDesigner = Unresolved;
            internal static int Rating = Unresolved;
            internal static int Section = Unresolved;
        }

        internal static class Pack
        {
            internal static int Size = Unresolved;
            internal static int Id = Unresolved;
            internal static int Slug = Unresolved;
            internal static int Songs = Unresolved;
            internal static int ExternalURL = Unresolved;
        }

        private static bool _resolved;
        private static bool _failed;

        internal static bool Ready => _resolved;

        internal static bool Resolve(IntPtr songData, IntPtr packData)
        {
            if (_failed) return false;
            if (_resolved) return true;

            bool ok = true;

            ok &= (SongData.AllSongs = FieldResolver.Field("SongData", "allSongInfo")) >= 0;
            ok &= (SongData.NameIndex = GameSchema.SongDataNameIndexOffset) >= 0;
            ok &= (SongData.Availability = GameSchema.SongDataAvailabilityOffset) >= 0;
            ok &= (PackData.Packs = FieldResolver.Field("PackData", "PackInfo")) >= 0;

            ok &= (Song.Id = FieldResolver.Field("SongInfo", "Id")) >= 0;
            ok &= (Song.BaseName = FieldResolver.Field("SongInfo", "BaseName")) >= 0;
            ok &= (Song.Charts = FieldResolver.Field("SongInfo", "ChartInfos")) >= 0;
            ok &= (Song.PreviewStart = FieldResolver.Field("SongInfo", "PreviewStartSeconds")) >= 0;
            ok &= (Song.PreviewEnd = FieldResolver.Field("SongInfo", "PreviewEndSeconds")) >= 0;
            ok &= (Song.TitleReading = FieldResolver.Field("SongInfo", "LocalizationToTitleReadingOverride")) >= 0;
            ok &= (Song.ArtistReading = FieldResolver.Field("SongInfo", "ArtistReadingOverride")) >= 0;
            ok &= (Song.RewardStyle = FieldResolver.Field("SongInfo", "RewardStyle")) >= 0;
            Song.Copyright = FieldResolver.Lookup("SongInfo", "Copyright");
            Song.IsDiveRecord = FieldResolver.Lookup("SongInfo", "IsDiveRecord");
            Song.DiveRecordIndex = FieldResolver.Lookup("SongInfo", "DiveRecordIndex");

            ok &= (Chart.Id = FieldResolver.Field("SongChartInfo", "Id")) >= 0;
            ok &= (Chart.Available = FieldResolver.Field("SongChartInfo", "Available")) >= 0;
            ok &= (Chart.Difficulty = FieldResolver.Field("SongChartInfo", "Difficulty")) >= 0;
            ok &= (Chart.Designer = FieldResolver.Field("SongChartInfo", "DisplayChartDesigners")) >= 0;
            ok &= (Chart.JacketDesigner = FieldResolver.Field("SongChartInfo", "DisplayJacketDesigner")) >= 0;
            ok &= (Chart.Rating = FieldResolver.Field("SongChartInfo", "Rating")) >= 0;
            ok &= (Chart.Section = FieldResolver.Field("SongChartInfo", "LevelSectionIndicator")) >= 0;

            ok &= (Pack.Id = FieldResolver.Field("PackInfo", "Id")) >= 0;
            ok &= (Pack.Slug = FieldResolver.Field("PackInfo", "Slug")) >= 0;
            ok &= (Pack.Songs = FieldResolver.Field("PackInfo", "SongIds")) >= 0;
            Pack.ExternalURL = FieldResolver.Lookup("PackInfo", "ExternalURL");

            if (ok)
            {
                IntPtr songs = Memory.Ptr(songData + SongData.AllSongs);

                Song.Size = FieldResolver.ElementSize(songs, "SongInfo.Size");
                ok &= Song.Size > 0;

                Chart.Size = FieldResolver.ElementSize(ChartTemplate(songs), "SongChartInfo.Size");
                ok &= Chart.Size > 0;

                Pack.Size = FieldResolver.ElementSize(Memory.Ptr(packData + PackData.Packs), "PackInfo.Size");
                ok &= Pack.Size > 0;
            }

            if (!ok)
            {
                _failed = true;
                Diagnostics.Error("the game's song and pack tables could not be read in this build; " +
                                  "no custom song will be registered");
                return false;
            }

            _resolved = true;
            return true;
        }

        private static IntPtr ChartTemplate(IntPtr songs)
        {
            if (!Memory.LooksLikeObject(songs)) return IntPtr.Zero;

            int count = RuntimeOffsets.ArrayLength(songs);
            long bytes = Memory.ArrayBytes(songs);
            int stride = Song.Size;

            for (int i = 0; i < count && stride > 0 && (long)(i + 1) * stride <= bytes; i++)
            {
                IntPtr charts = Memory.Ptr(songs + RuntimeOffsets.ArrayDataOffset + i * stride + Song.Charts);
                if (Memory.LooksLikeObject(charts) && RuntimeOffsets.ArrayLength(charts) > 0)
                    return charts;
            }

            return IntPtr.Zero;
        }
    }
}
