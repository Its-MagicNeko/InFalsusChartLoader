using System;
using System.Collections.Generic;
using System.IO;

namespace InFalsusChartLoader
{
    /// <summary>Custom charts keyed by the base name the game requests.</summary>
    internal static unsafe class ChartCatalog
    {
        private const string Extension = ".spc";

        private static readonly Dictionary<string, ChartInfo> ByBase = new(StringComparer.Ordinal);

        internal static void Adopt(ChartInfo info) => ByBase[info.BaseName] = info;

        internal static void Reset() => ByBase.Clear();

        /// <summary>Answers a chart load request; returns false when the chart is not custom.</summary>
        internal static bool TryServe(IntPtr namePtr, IntPtr result)
        {
            string name = Memory.Text(namePtr, 128);
            if (name == null) return false;
            if (!Split(name, out string baseName, out int difficulty)) return false;

            if (!ByBase.TryGetValue(baseName, out ChartInfo info))
            {
                Diagnostics.Info($"chart '{name}' is not ours; passing through");
                return false;
            }

            IntPtr tuple = result + GameSchema.ChartResultTupleOffset;
            bool decoded = false;
            if (!info.NoChart[difficulty] && !string.IsNullOrEmpty(info.ChartPaths[difficulty]))
            {
                string path = info.ChartPaths[difficulty];
                string seed = info.ChartNames[difficulty];

                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    decoded = ChartCodec.TryDecode(bytes, seed, tuple, out string reason);
                    if (!decoded) Diagnostics.Error($"'{info.Name}' difficulty {difficulty}: {reason}");
                }
                catch (Exception e)
                {
                    Diagnostics.Error($"'{info.Name}' difficulty {difficulty} could not be read: " +
                                      Diagnostics.Describe(e));
                }
            }

            if (!decoded && !ChartCodec.Empty(tuple)) return false;

            if (decoded) ShaderRuntime.Arm(info.BaseName, difficulty);
            else ShaderRuntime.ClearPending();

            if (GameSchema.ChartResultSourceTextOffset >= 0)
                *(IntPtr*)(result + GameSchema.ChartResultSourceTextOffset) = IntPtr.Zero;
            return true;
        }

        private static bool Split(string name, out string baseName, out int difficulty)
        {
            baseName = null;
            difficulty = 0;

            if (!name.EndsWith(Extension, StringComparison.Ordinal)) return false;

            int end = name.Length - Extension.Length;
            if (end < 2) return false;

            char last = name[end - 1];
            if (last < '0' || last > '3') return false;

            difficulty = last - '0';
            baseName = name.Substring(0, end - 1);
            return true;
        }
    }
}
