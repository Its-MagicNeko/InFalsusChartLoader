using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace InFalsusChartLoader
{
    /// <summary>The mod: imports chart folders, installs hooks, and registers the songs.</summary>
    internal static class ModCore
    {
        /// <summary>The mod's version, shared by both loader entries.</summary>
        internal const string Version = "0.4.0";

        /// <summary>Concurrency options for asset loading.</summary>
        internal static readonly ParallelOptions ParallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1,
                (int)Math.Round(Environment.ProcessorCount - 8.0 * Environment.ProcessorCount / (Environment.ProcessorCount + 24.0))),
        };

        /// <summary>What was imported, waiting for the game's data to exist so it can be registered.</summary>
        private static List<ChartInfo> _imported = new List<ChartInfo>();

        /// <summary>The pack roots the last import found.</summary>
        private static List<PackManifest> _importedPacks = new List<PackManifest>();

        private static bool _registered;

        /// <summary>Whether the first registration has been attempted.</summary>
        internal static bool Registered => _registered;

        /// <summary>Whether the first import found anything to register.</summary>
        internal static bool HasImported => _imported.Count > 0;

        /// <summary>Marks the tables as ready after a reload registered them.</summary>
        internal static void MarkRegistered() => _registered = true;

        /// <summary>Keeps the current model in step with what the reloader applied.</summary>
        internal static void Adopt(List<ChartInfo> charts, List<PackManifest> packs)
        {
            _imported = charts;
            _importedPacks = packs;
        }

#if DEBUG
        /// <summary>Frames seen, for the probe's timer.</summary>
        private static int _frames;
#endif

        /// <summary>Reports that the mod loaded.</summary>
        internal static void Loaded()
        {
            Diagnostics.Load("InFalsusChartLoader loading...");
        }

        /// <summary>Imports the chart folders and installs the hooks.</summary>
        internal static void Initialize()
        {
            try
            {
                bool codecReady = ChartCodec.Resolve();
                if (!codecReady)
                {
                    Diagnostics.Error("the game's chart decoder could not be reached; no charts will load");
                    return;
                }

                bool assetsReady = StreamingAssets.Resolve();

                string root = ChartLibrary.Locate();
                Diagnostics.Info($"charts folder: {root}");

                ChartLibrary.ImportResult imported = ChartLibrary.Import(root, Validate);
                _imported = imported.Songs;
                _importedPacks = imported.Packs;
                BuildPictures(_imported, _importedPacks);
                Diagnostics.Load($"charts: {_imported.Count} imported, {_importedPacks.Count} pack(s)");

                Reload.Start(root, _imported, _importedPacks);

                Hooks.Install();

#if DEBUG
                SelectionRestoreProbe.Install();
                PackButtonProbe.Install();
                Probe.Startup(root, codecReady, assetsReady, Hooks.Installed, Hooks.Attempted);
#endif
            }
            catch (Exception e)
            {
                Diagnostics.Error($"chart loading failed: {Diagnostics.Describe(e)}");
            }
        }

        /// <summary>Registers the songs once the game's tables exist.</summary>
        internal static void Update()
        {
            VideoBackground.Follow();
            Reload.Poll();

#if DEBUG
            if (++_frames % 600 == 0) Diagnostics.Info("probe: counters       " + Probe.Status());
#endif

            if (_registered) return;

            try
            {
                if (!SongCatalog.TryGetAssets(out IntPtr songData, out IntPtr packData))
                {
                    if (SongCatalog.Unusable) _registered = true;
                    return;
                }

                if (_imported.Count == 0)
                {
                    _registered = true;
                    CustomResults.Prepare();
                    return;
                }

#if DEBUG
                SelectionRestoreProbe.Snapshot("registration before");
                PackSetup.TryGetVisuals(out IntPtr packAssetsForProbe);
                Probe.Before(songData, packData, packAssetsForProbe);
#endif

                Diagnostics.Load(FieldResolver.Stats());

                List<ChartInfo> named = SongCatalog.SettleNames(_imported, songData);
                if (named.Count == 0)
                {
                    _registered = true;
                    Diagnostics.Error("no custom song could be registered");
                    return;
                }

                List<ChartInfo> ready = RegisterAudio(named);
                if (ready.Count == 0)
                {
                    _registered = true;
                    Diagnostics.Error("no custom song could have its audio registered");
                    return;
                }

                int added = SongCatalog.ReplaceCustoms(songData, packData, ready, _importedPacks);
#if DEBUG
                SelectionRestoreProbe.Snapshot($"registration after added={added}");
#endif
                _registered = true;

                if (added == 0)
                {
                    Diagnostics.Error("the custom songs could not be added to the game's song list");
                    return;
                }

                CustomResults.Prepare();

#if DEBUG
                PackSetup.TryGetVisuals(out IntPtr packAssetsAfter);
                Probe.After(songData, packData, packAssetsAfter, ready);
#endif

                Diagnostics.Load($"charts: {added} registered");
            }
            catch (Exception e)
            {
                _registered = true;
                Diagnostics.Error($"registering the custom songs failed: {Diagnostics.Describe(e)}");
            }
            finally
            {
                if (_registered) JacketFactory.ClearDecoded();
            }
        }

        /// <summary>Stops every detour. The loader calls this once, on the way out.</summary>
        internal static void Shutdown()
        {
#if DEBUG
            SelectionRestoreProbe.Uninstall();
            PackButtonProbe.Uninstall();
#endif
            Reload.Stop();
            PackVisuals.ReleaseAll();
            Hooks.Uninstall();
        }

        /// <summary>Registers audio for the songs and returns the ones that got it.</summary>
        private static List<ChartInfo> RegisterAudio(List<ChartInfo> charts)
        {
            if (!StreamingAssets.Resolve())
            {
                Diagnostics.Error("the game's asset manager could not be reached; no custom audio can " +
                                  "be registered, so no custom song can be played");
                return new List<ChartInfo>();
            }

            var prepared = new AudioCodec.Prepared[charts.Count];
            var reasons = new string[charts.Count];

            Parallel.For(0, charts.Count, ParallelOptions,
                i => AudioCatalog.Prepare(charts[i].SongPath, out prepared[i], out reasons[i]));

            int validCount = 0;
            for (int i = 0; i < prepared.Length; i++)
                if (prepared[i] != null) validCount++;
            StreamingAssets.EnsureCapacity(validCount);

            var ready = new List<ChartInfo>(validCount);
            for (int i = 0; i < charts.Count; i++)
            {
                ChartInfo info = charts[i];
                if (prepared[i] == null)
                {
                    Diagnostics.Error($"'{info.Name}' was left out: {reasons[i]}");
                    continue;
                }

                if (AudioCatalog.Adopt(info.BaseName, prepared[i], out string reason)) ready.Add(info);
                else Diagnostics.Error($"'{info.Name}' was left out: {reason}");
            }

            Diagnostics.Info($"audio registered for {ready.Count} of {charts.Count} songs");
            return ready;
        }

        /// <summary>Checks the charts a folder imports.</summary>
        internal static string Validate(ChartInfo info)
        {
            byte[] scratch = new byte[32];
            for (int d = 0; d < ChartInfo.Difficulties; d++)
            {
                if (info.NoChart[d]) continue;

                string path = info.ChartPaths[d];

                string seed = info.ChartNames[d];

                byte[] bytes;
                try
                {
                    bytes = System.IO.File.ReadAllBytes(path);
                }
                catch (Exception e)
                {
                    return $"difficulty {d} could not be read: {Diagnostics.Describe(e)}";
                }

                unsafe
                {
                    fixed (byte* tuple = scratch)
                    {
                        if (!ChartCodec.TryDecode(bytes, seed, (IntPtr)tuple, out string reason))
                            return $"difficulty {d}: {reason}";
                    }
                }
            }

            return null;
        }

        /// <summary>Builds pictures for the imported songs and packs.</summary>
        internal static void BuildPictures(List<ChartInfo> songs, List<PackManifest> packs)
        {
            var pngs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Collect(string[] paths, string kind)
            {
                if (paths == null) return;
                foreach (string path in paths)
                {
                    if (string.IsNullOrEmpty(path)) continue;
                    if (kind == "background" && string.Equals(System.IO.Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase)) continue;
                    if (kind != null && JacketFactory.HasBuilt(path, kind)) continue;
                    pngs.Add(path);
                }
            }

            foreach (ChartInfo info in songs)
            {
                Collect(info.JacketPaths, "jacket");
                Collect(info.BackgroundPaths, "background");
            }

            foreach (PackManifest pack in packs)
                if (!pack.UseGamePictures) Collect(pack.JacketPaths, null);

            JacketFactory.Predecode(pngs);

            foreach (ChartInfo info in songs)
            {
                if (!JacketCatalog.Add(info, out string jacketReason))
                    Diagnostics.Warn($"'{info.Name}' has no jacket of its own: {jacketReason}");

                if (!BackgroundCatalog.Add(info, out string backgroundReason))
                    Diagnostics.Warn($"'{info.Name}' has no background of its own: {backgroundReason}");

#if DEBUG
                Probe.Imported(info, AudioCatalog.IndexOf(info.BaseName), AudioCatalog.BytesOf(info.BaseName),
                               JacketCatalog.Count);
#endif
            }
        }
    }
}
