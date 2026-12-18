using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace InFalsusChartLoader
{
    /// <summary>Watches <c>Charts/</c> and rebuilds the custom songs when its files change.</summary>
    internal static class Reload
    {
        private const long IntervalMs = 250;

        private static string _root;
        private static FileSystemWatcher _watcher;
        private static volatile bool _dirty;
        private static long _readyAt;
        private static Dictionary<string, (long Ticks, long Length)> _mediaStamps =
            new Dictionary<string, (long Ticks, long Length)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Starts watching the folder the initial import used.</summary>
        internal static void Start(string root, List<ChartInfo> songs, List<PackManifest> packs)
        {
            Stop();
            _root = root;
            _mediaStamps = StampMedia(songs, packs);
            _dirty = false;

            if (string.IsNullOrEmpty(_root) || !Directory.Exists(_root)) return;

            try
            {
                var watcher = new FileSystemWatcher(_root)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                                   NotifyFilters.LastWrite | NotifyFilters.Size,
                };
                watcher.Changed += (s, e) => MarkDirty();
                watcher.Created += (s, e) => MarkDirty();
                watcher.Deleted += (s, e) => MarkDirty();
                watcher.Renamed += (s, e) => MarkDirty();
                watcher.Error += (s, e) => MarkDirty();
                watcher.EnableRaisingEvents = true;
                _watcher = watcher;
            }
            catch (Exception e)
            {
                Diagnostics.Warn($"the charts watcher could not be started: {Diagnostics.Describe(e)}");
            }
        }

        /// <summary>Stops watching the charts folder.</summary>
        internal static void Stop()
        {
            FileSystemWatcher watcher = _watcher;
            _watcher = null;
            if (watcher == null) return;

            watcher.EnableRaisingEvents = false;
            watcher.Dispose();
        }

        private static void MarkDirty()
        {
            Interlocked.Exchange(ref _readyAt, Environment.TickCount64 + IntervalMs);
            _dirty = true;
        }

        /// <summary>Applies pending chart folder changes.</summary>
        internal static void Poll()
        {
            if (Hooks.Playing && !Hooks.GameSceneAlive()) Hooks.Playing = false;
            if (!_dirty || _root == null) return;
            if (Environment.TickCount64 < Volatile.Read(ref _readyAt)) return;
            if (Hooks.Playing) return;

            if (!ModCore.Registered && ModCore.HasImported) return;
            if (!SongCatalog.TryGetAssets(out IntPtr songData, out IntPtr packData)) return;

            _dirty = false;
            Apply(songData, packData);
        }

        /// <summary>Rebuilds the model from disk and puts it into the live tables.</summary>
        private static void Apply(IntPtr songData, IntPtr packData)
        {
            try
            {
#if DEBUG
                PackButtonProbe.Snapshot("reload begin");
#endif
                if (!StreamingAssets.Resolve())
                {
                    Diagnostics.Error("the game's asset manager is not ready; the charts were not reloaded");
                    return;
                }

                List<IntPtr> retired = ForgetChangedPictures();

                var skipped = new List<string>();
                ChartLibrary.ImportResult imported = ChartLibrary.Import(_root, ModCore.Validate, skipped);
                ModCore.BuildPictures(imported.Songs, imported.Packs);
                List<ChartInfo> songs = imported.Songs;
                foreach (string folder in skipped)
                    Diagnostics.Error($"'{folder}' was not loaded");

                var seen = new HashSet<string>(StringComparer.Ordinal);
                HashSet<string> shippedNames = SongCatalog.ShippedNames();
                var candidates = new List<ChartInfo>(songs.Count);

                foreach (ChartInfo info in songs)
                {
                    if (shippedNames.Contains(info.BaseName) || !seen.Add(info.BaseName))
                    {
                        Diagnostics.WarnRelease($"'{info.BaseName}' is already the name of a song this game " +
                                                $"has, so '{info.FolderName}' was not loaded. Change the id " +
                                                "in its if file.");
                        continue;
                    }

                    candidates.Add(info);
                }

                var preparedAudio = new AudioCodec.Prepared[candidates.Count];
                Parallel.For(0, candidates.Count, ModCore.ParallelOptions,
                    i => AudioCatalog.Prepare(candidates[i].SongPath, out preparedAudio[i], out _));

                var oldSlots = new List<KeyValuePair<ushort, ChartInfo>>(SongCatalog.ById);
                oldSlots.Sort((left, right) => left.Key.CompareTo(right.Key));

                int validCount = 0;
                for (int i = 0; i < preparedAudio.Length; i++)
                    if (preparedAudio[i] != null) validCount++;
                StreamingAssets.EnsureCapacity(validCount);

                var final = new List<ChartInfo>(validCount);
                for (int i = 0; i < candidates.Count; i++)
                {
                    ChartInfo info = candidates[i];
                    if (preparedAudio[i] == null)
                        Diagnostics.Error($"'{info.Name}' was left out: the audio file could not be read");
                    else if (!AudioCatalog.Adopt(info.BaseName, preparedAudio[i], out _))
                        Diagnostics.Error($"'{info.Name}' was left out: its audio could not be registered");
                    else
                        final.Add(info);
                }

                int added = 0;
                int removed = 0;
                int updated = 0;

                var oldNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (KeyValuePair<ushort, ChartInfo> slot in oldSlots)
                    oldNames.Add(slot.Value.BaseName);

                var newNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (ChartInfo info in final)
                    newNames.Add(info.BaseName);

                foreach (ChartInfo info in final)
                {
                    if (oldNames.Contains(info.BaseName)) updated++;
                    else added++;
                }

                foreach (KeyValuePair<ushort, ChartInfo> slot in oldSlots)
                    if (!newNames.Contains(slot.Value.BaseName)) removed++;

                SongSelectRefresh.CaptureSelection(out _, out string selectedName);
                int rebuilt = SongCatalog.ReplaceCustoms(songData, packData, final, imported.Packs);
                if (final.Count > 0 && rebuilt != final.Count)
                {
                    Diagnostics.Error("the custom songs could not be added to the game's song list");
                    return;
                }

                SongSelectRefresh.RestoreSelection(selectedName);

                var keep = new HashSet<string>(StringComparer.Ordinal);
                foreach (ChartInfo info in final) keep.Add(info.BaseName);

                retired.AddRange(JacketCatalog.Prune(keep));
                retired.AddRange(BackgroundCatalog.Prune(keep));
                retired.AddRange(JacketCatalog.DrainRetired());
                retired.AddRange(BackgroundCatalog.DrainRetired());
                AudioCatalog.Prune(keep);

                CustomResults.Prepare();
                CustomResults.MigrateAndSave();

#if DEBUG
                PackButtonProbe.Snapshot("tables replaced");
#endif
                SongSelectRefresh.Structure();
#if DEBUG
                PackButtonProbe.Snapshot("structure returned");
#endif
                Hooks.RefreshHub();

                HashSet<IntPtr> livePictures = JacketCatalog.LiveMaterials();
                livePictures.UnionWith(BackgroundCatalog.LiveMaterials());
                foreach (IntPtr material in new HashSet<IntPtr>(retired))
                {
                    if (livePictures.Contains(material)) continue;
                    JacketFactory.Release(material);
                }

                ModCore.Adopt(final, imported.Packs);
                ModCore.MarkRegistered();

                Diagnostics.Load($"charts reloaded: +{added} ~{updated} -{removed}");

                _mediaStamps = StampMedia(final, imported.Packs);
            }
            catch (Exception e)
            {
                Diagnostics.Error($"the chart reload failed: {Diagnostics.Describe(e)}");
            }
            finally
            {
                JacketFactory.ClearDecoded();
            }
        }

        /// <summary>Media file stamps for loaded songs and packs.</summary>
        private static Dictionary<string, (long Ticks, long Length)> StampMedia(
            List<ChartInfo> songs, List<PackManifest> packs)
        {
            var stamps = new Dictionary<string, (long Ticks, long Length)>(StringComparer.OrdinalIgnoreCase);

            void Add(string[] paths)
            {
                if (paths == null) return;
                foreach (string path in paths)
                    if (!string.IsNullOrEmpty(path) && !stamps.ContainsKey(path))
                        stamps[path] = FileStamp(path);
            }

            foreach (ChartInfo info in songs)
            {
                Add(info.JacketPaths);
                Add(info.BackgroundPaths);
            }
            foreach (PackManifest pack in packs)
                Add(pack.JacketPaths);

            return stamps;
        }

        private static (long Ticks, long Length) FileStamp(string path)
        {
            try
            {
                var info = new FileInfo(path);
                return info.Exists ? (info.LastWriteTimeUtc.Ticks, info.Length) : (-1, -1);
            }
            catch (Exception)
            {
                return (-1, -1);
            }
        }

        /// <summary>Drops cached pictures whose files changed, and answers what to release.</summary>
        private static List<IntPtr> ForgetChangedPictures()
        {
            var retired = new List<IntPtr>();

            foreach (KeyValuePair<string, (long Ticks, long Length)> pair in _mediaStamps)
            {
                if (FileStamp(pair.Key) == pair.Value) continue;

                string extension = Path.GetExtension(pair.Key).ToLowerInvariant();
                if (extension == ".png")
                {
                    PackVisuals.Forget(pair.Key);

                    IntPtr jacket = JacketFactory.Forget(pair.Key, "jacket");
                    if (jacket != IntPtr.Zero) retired.Add(jacket);

                    IntPtr background = JacketFactory.Forget(pair.Key, "background");
                    if (background != IntPtr.Zero) retired.Add(background);
                }
                else if (extension == ".mp4")
                {
                    VideoBackground.Forget(pair.Key);
                }
            }

            return retired;
        }
    }
}
