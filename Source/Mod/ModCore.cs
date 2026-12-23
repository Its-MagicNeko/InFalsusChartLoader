using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace InFalsusChartLoader
{
    /// <summary>Coordinates chart import, hook installation, song/pack registration, and shutdown.</summary>
    internal static class ModCore
    {
        internal const string Version = "0.6.0";

        internal static readonly ParallelOptions ParallelOptions = new()
        {
            MaxDegreeOfParallelism = Math.Max(1,
                (int)Math.Round(Environment.ProcessorCount - 8.0 * Environment.ProcessorCount / (Environment.ProcessorCount + 24.0))),
        };

        private static List<ChartInfo> _imported = new();
        private static List<PackManifest> _importedPacks = new();
        private static bool _registered;

        internal static bool Registered => _registered;
        internal static bool HasImported => _imported.Count > 0;
        internal static void MarkRegistered() => _registered = true;

        internal static void Adopt(List<ChartInfo> charts, List<PackManifest> packs)
        {
            _imported = charts;
            _importedPacks = packs;
        }

#if DEBUG
        private static int _frames;
#endif

        internal static void Loaded() => Diagnostics.Load("InFalsusChartLoader loading...");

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

                string root = ChartLibrary.Locate();
                Diagnostics.Info($"charts folder: {root}");

                ShaderCompiler.Preload();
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
                Probe.Startup(root, codecReady, Hooks.Installed, Hooks.Attempted);
#endif
            }
            catch (Exception e)
            {
                Diagnostics.Error($"chart loading failed: {Diagnostics.Describe(e)}");
            }
        }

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

        internal static void Shutdown()
        {
#if DEBUG
            SelectionRestoreProbe.Uninstall();
            PackButtonProbe.Uninstall();
#endif
            Reload.Stop();
            VideoBackground.Shutdown();
            PackVisuals.ReleaseAll();
            Hooks.Uninstall();
            Selection.Shutdown();
        }

        private static List<ChartInfo> RegisterAudio(List<ChartInfo> charts)
        {
            var prepared = new byte[charts.Count][];
            var reasons = new string[charts.Count];

            Parallel.For(0, charts.Count, ParallelOptions,
                i => AudioCatalog.Prepare(charts[i].SongPath, out prepared[i], out reasons[i]));

            var ready = new List<ChartInfo>(charts.Count);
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

        internal static string Validate(ChartInfo info)
        {
            int tupleSize = ChartCodec.TupleSize;
            if (tupleSize <= 0) return "the chart tuple size could not be read";

            byte[] scratch = new byte[tupleSize];
            bool hasShader = ShaderCatalog.HasFile(info.Folder);
            ShaderTiming.ChartTimeline[] timelines = hasShader ? new ShaderTiming.ChartTimeline[ChartInfo.Difficulties] : null;
            for (int d = 0; d < ChartInfo.Difficulties; d++)
            {
                if (info.NoChart[d]) continue;

                byte[] bytes;
                try
                {
                    bytes = System.IO.File.ReadAllBytes(info.ChartPaths[d]);
                }
                catch (Exception e)
                {
                    return $"difficulty {d} could not be read: {Diagnostics.Describe(e)}";
                }

                unsafe
                {
                    fixed (byte* tuple = scratch)
                    {
                        if (!ChartCodec.TryDecode(bytes, info.ChartNames[d], (IntPtr)tuple, out string reason))
                            return $"difficulty {d}: {reason}";

                        if (hasShader && !ShaderTiming.TryFromTuple((IntPtr)tuple, out timelines[d], out string timeErr))
                        {
                            string msg = $"{ShaderCatalog.FileName} difficulty {d}: {timeErr}";
                            Diagnostics.Error($"'{info.FolderName}': {msg}");
                            return msg;
                        }
                    }
                }
            }

            if (hasShader)
            {
                if (!ShaderCatalog.TryPrepare(info, timelines, out ShaderSong shaders, out string shaderErr))
                {
                    Diagnostics.Error($"'{info.FolderName}': {shaderErr}");
                    return shaderErr;
                }
                info.Shaders = shaders;
            }

            return null;
        }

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
