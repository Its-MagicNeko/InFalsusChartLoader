using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace InFalsusChartLoader
{
    /// <summary>One compiled pixel shader shared across timeline entries.</summary>
    internal sealed class CompiledShader
    {
        internal readonly byte[] Dxbc;
        internal readonly bool UvFirst;

        internal CompiledShader(byte[] dxbc, bool uvFirst)
        {
            Dxbc = dxbc;
            UvFirst = uvFirst;
        }
    }

    /// <summary>One scheduled full-screen shader overlay pass on a chart timeline.</summary>
    internal sealed class ShaderPass
    {
        internal readonly CompiledShader Shader;
        internal readonly ShaderTiming.KeyframeTrack Track;

        internal ShaderPass(CompiledShader shader, ShaderTiming.KeyframeTrack track)
        {
            Shader = shader;
            Track = track;
        }
    }

    /// <summary>Compiled shader passes for every difficulty of one custom song.</summary>
    internal sealed class ShaderSong
    {
        internal readonly ShaderPass[][] ByDifficulty;

        internal ShaderSong(ShaderPass[][] byDifficulty)
        {
            ByDifficulty = byDifficulty;
        }
    }

    /// <summary>Parses, validates, compiles, and indexes optional per-song shader.json overlays.</summary>
    internal static class ShaderCatalog
    {
        internal const string FileName = "shader.json";

        private static readonly Dictionary<string, ShaderSong> ByBase = new(StringComparer.Ordinal);

        internal static void Adopt(ChartInfo info)
        {
            if (info.Shaders != null) ByBase[info.BaseName] = info.Shaders;
            else ByBase.Remove(info.BaseName);
        }

        internal static void Prune(HashSet<string> keep)
        {
            var remove = new List<string>();
            foreach (string key in ByBase.Keys)
                if (!keep.Contains(key)) remove.Add(key);
            foreach (string key in remove)
                ByBase.Remove(key);
        }

        internal static void Reset() => ByBase.Clear();

        internal static List<CompiledShader> AllShaders()
        {
            var seen = new HashSet<CompiledShader>();
            var list = new List<CompiledShader>();
            foreach (ShaderSong song in ByBase.Values)
                foreach (ShaderPass[] passes in song.ByDifficulty)
                    if (passes != null)
                        foreach (ShaderPass pass in passes)
                            if (pass.Shader != null && seen.Add(pass.Shader))
                                list.Add(pass.Shader);
            return list;
        }

        internal static bool TryGet(string baseName, int difficulty, out ShaderPass[] passes)
        {
            passes = null;
            if (difficulty < 0 || difficulty >= ChartInfo.Difficulties) return false;
            if (!ByBase.TryGetValue(baseName, out ShaderSong song)) return false;
            passes = song.ByDifficulty[difficulty];
            return passes != null && passes.Length > 0;
        }

        internal static bool HasFile(string folder) => File.Exists(Path.Combine(folder, FileName));

        /// <summary>Reads, validates, and compiles shader.json when present; returns false on any error.</summary>
        internal static bool TryPrepare(ChartInfo info, ShaderTiming.ChartTimeline[] timelines,
                                        out ShaderSong song, out string error)
        {
            song = null;
            error = null;

            string jsonPath = Path.Combine(info.Folder, FileName);

            string text;
            try
            {
                text = File.ReadAllText(jsonPath);
            }
            catch (Exception e)
            {
                error = $"{FileName} could not be read: {Diagnostics.Describe(e)}";
                return false;
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(text, ChartInfoReader.JsonOptions);
            }
            catch (Exception e)
            {
                error = $"{FileName} is not valid JSON: {Diagnostics.Describe(e)}";
                return false;
            }

            using JsonDocument owned = document;
            JsonElement root = owned.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = $"{FileName} root must be a JSON object";
                return false;
            }

            if (!ParseShaders(root, info.Folder, out Dictionary<string, CompiledShader> shaders, out error))
                return false;

            if (!ParseTimeline(root, info, shaders, timelines, out ShaderPass[][] byDiff, out error))
                return false;

            song = new ShaderSong(byDiff);
            return true;
        }

        private static bool ParseShaders(JsonElement root, string folder,
                                         out Dictionary<string, CompiledShader> shaders, out string error)
        {
            shaders = null;
            error = null;

            if (!root.TryGetProperty("shaders", out JsonElement obj) || obj.ValueKind != JsonValueKind.Object)
            {
                error = $"{FileName} requires a \"shaders\" object";
                return false;
            }

            string folderFull = Path.GetFullPath(folder);
            if (!folderFull.EndsWith(Path.DirectorySeparatorChar))
                folderFull += Path.DirectorySeparatorChar;

            var defs = new List<(string Name, string Source, bool IsHlsl)>();
            var seenNames = new HashSet<string>(StringComparer.Ordinal);

            foreach (JsonProperty prop in obj.EnumerateObject())
            {
                string name = prop.Name;
                if (string.IsNullOrWhiteSpace(name))
                {
                    error = $"{FileName} \"shaders\" contains an empty name";
                    return false;
                }
                if (!seenNames.Add(name))
                {
                    error = $"{FileName} repeats shader '{name}'";
                    return false;
                }

                JsonElement def = prop.Value;
                if (def.ValueKind != JsonValueKind.Object)
                {
                    error = $"{FileName} shader '{name}' must be an object";
                    return false;
                }

                bool isHlsl = false;
                if (def.TryGetProperty("lang", out JsonElement langEl) && langEl.ValueKind != JsonValueKind.Null)
                {
                    if (langEl.ValueKind != JsonValueKind.String)
                    {
                        error = $"{FileName} shader '{name}' \"lang\" must be a string";
                        return false;
                    }
                    string lang = langEl.GetString().Trim().ToLowerInvariant();
                    if (lang == "hlsl") isHlsl = true;
                    else if (lang != "glsl")
                    {
                        error = $"{FileName} shader '{name}' has unsupported lang '{lang}'";
                        return false;
                    }
                }

                bool hasCode = def.TryGetProperty("code", out JsonElement codeEl) && codeEl.ValueKind != JsonValueKind.Null;
                bool hasFile = def.TryGetProperty("file", out JsonElement fileEl) && fileEl.ValueKind != JsonValueKind.Null;
                if (hasCode == hasFile)
                {
                    error = $"{FileName} shader '{name}' must set exactly one of \"code\" or \"file\"";
                    return false;
                }

                string source;
                if (hasCode)
                {
                    if (codeEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(codeEl.GetString()))
                    {
                        error = $"{FileName} shader '{name}' \"code\" must be a non-empty string";
                        return false;
                    }
                    source = codeEl.GetString();
                }
                else
                {
                    if (fileEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(fileEl.GetString()))
                    {
                        error = $"{FileName} shader '{name}' \"file\" must be a non-empty string";
                        return false;
                    }
                    string rel = fileEl.GetString();
                    if (Path.IsPathRooted(rel))
                    {
                        error = $"{FileName} shader '{name}' \"file\" must stay inside the song folder";
                        return false;
                    }
                    string full = Path.GetFullPath(Path.Combine(folder, rel));
                    if (!full.StartsWith(folderFull, StringComparison.OrdinalIgnoreCase))
                    {
                        error = $"{FileName} shader '{name}' \"file\" escapes the song folder";
                        return false;
                    }
                    if (!File.Exists(full))
                    {
                        error = $"{FileName} shader '{name}' file '{rel}' does not exist";
                        return false;
                    }
                    try
                    {
                        source = File.ReadAllText(full);
                    }
                    catch (Exception e)
                    {
                        error = $"{FileName} shader '{name}' file '{rel}' could not be read: {Diagnostics.Describe(e)}";
                        return false;
                    }
                }

                defs.Add((name, source, isHlsl));
            }

            var compiled = new CompiledShader[defs.Count];
            var errors = new string[defs.Count];
            Parallel.For(0, defs.Count, ModCore.ParallelOptions,
                i => ShaderCompiler.CompilePixelShader(defs[i].Source, defs[i].IsHlsl, out compiled[i], out errors[i]));

            var map = new Dictionary<string, CompiledShader>(defs.Count, StringComparer.Ordinal);
            for (int i = 0; i < defs.Count; i++)
            {
                if (compiled[i] == null)
                {
                    error = $"{FileName} shader '{defs[i].Name}': {errors[i]}";
                    return false;
                }
                map[defs[i].Name] = compiled[i];
            }

            shaders = map;
            return true;
        }

        private static bool ParseTimeline(JsonElement root, ChartInfo info,
                                          Dictionary<string, CompiledShader> shaders,
                                          ShaderTiming.ChartTimeline[] timelines,
                                          out ShaderPass[][] byDiff, out string error)
        {
            byDiff = null;
            error = null;

            if (!root.TryGetProperty("timeline", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
            {
                error = $"{FileName} requires a \"timeline\" array";
                return false;
            }

            var perDiff = new List<ShaderPass>[ChartInfo.Difficulties];
            for (int d = 0; d < ChartInfo.Difficulties; d++)
                perDiff[d] = new List<ShaderPass>();

            int entryIndex = 0;
            foreach (JsonElement item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    error = $"{FileName} timeline[{entryIndex}] must be an object";
                    return false;
                }

                if (!item.TryGetProperty("shader", out JsonElement shEl) || shEl.ValueKind != JsonValueKind.String)
                {
                    error = $"{FileName} timeline[{entryIndex}] requires a \"shader\" name";
                    return false;
                }
                string shName = shEl.GetString();
                if (!shaders.TryGetValue(shName, out CompiledShader compiled))
                {
                    error = $"{FileName} timeline[{entryIndex}] references unknown shader '{shName}'";
                    return false;
                }

                if (!ParseDifficulties(item, info, entryIndex, out List<int> diffs, out error))
                    return false;

                if (!ParseRawKeyframes(item, entryIndex, out int[] bars, out int[] nums, out int[] dens,
                                       out float[] values, out ShaderTiming.EaseCurve[] eases, out error))
                    return false;

                for (int di = 0; di < diffs.Count; di++)
                {
                    int d = diffs[di];
                    ShaderTiming.ChartTimeline timeline = timelines[d];
                    var times = new double[bars.Length];
                    for (int k = 0; k < bars.Length; k++)
                    {
                        times[k] = timeline.ResolveSeconds(bars[k], nums[k], dens[k]);
                        if (double.IsNaN(times[k]) || times[k] > ShaderTiming.MaxChartSec)
                        {
                            error = $"{FileName} timeline[{entryIndex}] keyframe[{k}] has an invalid [bar, num, den] timestamp";
                            return false;
                        }
                        if (k > 0 && times[k] <= times[k - 1])
                        {
                            error = $"{FileName} timeline[{entryIndex}] difficulty {d} keyframe[{k}] must be later than keyframe[{k - 1}]";
                            return false;
                        }
                    }

                    perDiff[d].Add(new ShaderPass(compiled, new ShaderTiming.KeyframeTrack(times, values, eases)));
                }

                entryIndex++;
            }

            byDiff = new ShaderPass[ChartInfo.Difficulties][];
            for (int d = 0; d < ChartInfo.Difficulties; d++)
                byDiff[d] = perDiff[d].Count > 0 ? perDiff[d].ToArray() : null;
            return true;
        }

        private static bool ParseDifficulties(JsonElement item, ChartInfo info, int entryIndex,
                                              out List<int> diffs, out string error)
        {
            diffs = new List<int>(ChartInfo.Difficulties);
            error = null;

            if (!item.TryGetProperty("difficulties", out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            {
                for (int d = 0; d < ChartInfo.Difficulties; d++)
                    if (!info.NoChart[d]) diffs.Add(d);
                return true;
            }

            if (el.ValueKind == JsonValueKind.Number)
            {
                if (!Whole(el, out int d) || d < 0 || d >= ChartInfo.Difficulties)
                {
                    error = $"{FileName} timeline[{entryIndex}] \"difficulties\" must be 0..{ChartInfo.Difficulties - 1}";
                    return false;
                }
                if (info.NoChart[d])
                {
                    error = $"{FileName} timeline[{entryIndex}] targets absent difficulty {d}";
                    return false;
                }
                diffs.Add(d);
                return true;
            }

            if (el.ValueKind != JsonValueKind.Array || el.GetArrayLength() == 0)
            {
                error = $"{FileName} timeline[{entryIndex}] \"difficulties\" must be an int or non-empty int array";
                return false;
            }

            var seen = new HashSet<int>();
            foreach (JsonElement sub in el.EnumerateArray())
            {
                if (!Whole(sub, out int d) || d < 0 || d >= ChartInfo.Difficulties)
                {
                    error = $"{FileName} timeline[{entryIndex}] \"difficulties\" entries must be 0..{ChartInfo.Difficulties - 1}";
                    return false;
                }
                if (!seen.Add(d))
                {
                    error = $"{FileName} timeline[{entryIndex}] repeats difficulty {d}";
                    return false;
                }
                if (info.NoChart[d])
                {
                    error = $"{FileName} timeline[{entryIndex}] targets absent difficulty {d}";
                    return false;
                }
                diffs.Add(d);
            }

            return true;
        }

        private static bool ParseRawKeyframes(JsonElement item, int entryIndex,
                                              out int[] bars, out int[] nums, out int[] dens,
                                              out float[] values, out ShaderTiming.EaseCurve[] eases,
                                              out string error)
        {
            bars = nums = dens = null;
            values = null;
            eases = null;
            error = null;

            if (!item.TryGetProperty("keyframes", out JsonElement kfArr) || kfArr.ValueKind != JsonValueKind.Array)
            {
                error = $"{FileName} timeline[{entryIndex}] requires a \"keyframes\" array";
                return false;
            }

            int count = kfArr.GetArrayLength();
            if (count < 2)
            {
                error = $"{FileName} timeline[{entryIndex}] \"keyframes\" needs at least 2 nodes";
                return false;
            }

            bars = new int[count];
            nums = new int[count];
            dens = new int[count];
            values = new float[count];
            eases = new ShaderTiming.EaseCurve[count - 1];

            for (int k = 0; k < count; k++)
            {
                JsonElement node = kfArr[k];
                bool isLast = k == count - 1;
                int expectedLen = isLast ? 2 : 3;

                if (node.ValueKind != JsonValueKind.Array || node.GetArrayLength() != expectedLen)
                {
                    error = $"{FileName} timeline[{entryIndex}] keyframe[{k}] must have {expectedLen} elements";
                    return false;
                }

                JsonElement ts = node[0];
                if (ts.ValueKind != JsonValueKind.Array || ts.GetArrayLength() != 3 ||
                    !Whole(ts[0], out bars[k]) || !Whole(ts[1], out nums[k]) || !Whole(ts[2], out dens[k]) ||
                    bars[k] < 0 || nums[k] < 0 || dens[k] <= 0 || nums[k] > dens[k])
                {
                    error = $"{FileName} timeline[{entryIndex}] keyframe[{k}] has an invalid [bar, num, den] timestamp";
                    return false;
                }

                if (!Float(node[1], out values[k]))
                {
                    error = $"{FileName} timeline[{entryIndex}] keyframe[{k}] value must be a finite number";
                    return false;
                }

                if (!isLast)
                {
                    JsonElement easeEl = node[2];
                    if (easeEl.ValueKind == JsonValueKind.String)
                    {
                        if (!ShaderTiming.EaseCurve.TryParseName(easeEl.GetString(), out eases[k]))
                        {
                            error = $"{FileName} timeline[{entryIndex}] keyframe[{k}] has unknown ease '{easeEl.GetString()}'";
                            return false;
                        }
                    }
                    else if (easeEl.ValueKind == JsonValueKind.Array && easeEl.GetArrayLength() == 4 &&
                             Float(easeEl[0], out float x1) && Float(easeEl[1], out float y1) &&
                             Float(easeEl[2], out float x2) && Float(easeEl[3], out float y2) &&
                             ShaderTiming.EaseCurve.TryCreateBezier(x1, y1, x2, y2, out eases[k]))
                    {
                    }
                    else
                    {
                        error = $"{FileName} timeline[{entryIndex}] keyframe[{k}] has an invalid ease";
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool Whole(JsonElement el, out int value)
        {
            value = 0;
            if (el.ValueKind != JsonValueKind.Number) return false;
            string raw = el.GetRawText();
            if (raw.IndexOf('.') >= 0 || raw.IndexOf('e') >= 0 || raw.IndexOf('E') >= 0) return false;
            return el.TryGetInt32(out value);
        }

        private static bool Float(JsonElement el, out float value)
        {
            value = 0f;
            if (el.ValueKind != JsonValueKind.Number || !el.TryGetDouble(out double d)) return false;
            value = (float)d;
            return float.IsFinite(value);
        }
    }
}
