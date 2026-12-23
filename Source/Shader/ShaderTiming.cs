using System;
using System.Collections.Generic;

namespace InFalsusChartLoader
{
    /// <summary>Parses ICP1 timing sections and evaluates keyframed shader curves.</summary>
    internal static class ShaderTiming
    {
        private const uint Icp1Magic = 0x31504349;
        private const int HeaderSize = 28;
        private const int NoteRecordSize = 80;
        private const int EventRecordSize = 32;
        internal const double MaxChartSec = 3600.0;

        internal readonly struct TimingEvent
        {
            internal readonly double TimeSec;
            internal readonly int Kind;
            internal readonly double Bpm;
            internal readonly double Beats;

            internal TimingEvent(double timeSec, int kind, double bpm, double beats)
            {
                TimeSec = timeSec;
                Kind = kind;
                Bpm = bpm;
                Beats = beats;
            }
        }

        internal sealed class ChartTimeline
        {
            private readonly TimingEvent[] _events;
            private readonly List<Bar> _bars = new();

            private int _evIndex;
            private double _curTime;
            private double _curBpm;
            private double _curBeats;

            private readonly struct Segment
            {
                internal readonly double StartSec;
                internal readonly double Bpm;
                internal readonly double BeatsSpan;

                internal Segment(double startSec, double bpm, double beatsSpan)
                {
                    StartSec = startSec;
                    Bpm = bpm;
                    BeatsSpan = beatsSpan;
                }
            }

            private readonly struct Bar
            {
                internal readonly double StartSec;
                internal readonly double EndSec;
                internal readonly double Beats;
                internal readonly Segment[] Segments;

                internal Bar(double startSec, double endSec, double beats, Segment[] segments)
                {
                    StartSec = startSec;
                    EndSec = endSec;
                    Beats = beats;
                    Segments = segments;
                }
            }

            internal ChartTimeline(double initialBpm, double initialBeats, TimingEvent[] events)
            {
                _events = events;
                _curTime = 0.0;
                _curBpm = initialBpm;
                _curBeats = initialBeats;

                while (_evIndex < _events.Length && _events[_evIndex].TimeSec <= 0.0)
                {
                    TimingEvent ev = _events[_evIndex++];
                    _curBpm = ev.Bpm;
                    if (ev.Kind == 1) _curBeats = ev.Beats;
                }
            }

            /// <summary>Converts a 0-based [measure, numerator, denominator] timestamp to chart seconds.</summary>
            internal double ResolveSeconds(int measure, int num, int den)
            {
                while (_bars.Count <= measure)
                {
                    if (_curTime > MaxChartSec) return double.NaN;
                    AdvanceOneBar();
                }

                Bar bar = _bars[measure];
                if (num == 0) return bar.StartSec;
                if (num == den) return bar.EndSec;

                double targetBeats = bar.Beats * num / den;
                double accBeats = 0.0;
                for (int i = 0; i < bar.Segments.Length; i++)
                {
                    Segment seg = bar.Segments[i];
                    if (targetBeats <= accBeats + seg.BeatsSpan || i == bar.Segments.Length - 1)
                    {
                        double rem = targetBeats - accBeats;
                        double t = seg.StartSec + rem * (60.0 / seg.Bpm);
                        return t > bar.EndSec ? bar.EndSec : t;
                    }
                    accBeats += seg.BeatsSpan;
                }

                return bar.EndSec;
            }

            private void AdvanceOneBar()
            {
                double barStart = _curTime;
                double barBeats = _curBeats;
                double elapsedBeats = 0.0;
                double segStart = barStart;
                var segs = new List<Segment>(2);

                while (true)
                {
                    double remBeats = barBeats - elapsedBeats;
                    double barEnd = segStart + remBeats * (60.0 / _curBpm);

                    if (_evIndex < _events.Length && _events[_evIndex].TimeSec < barEnd - 1e-9)
                    {
                        TimingEvent ev = _events[_evIndex++];
                        double dt = Math.Max(0.0, ev.TimeSec - segStart);
                        double db = dt / (60.0 / _curBpm);
                        segs.Add(new Segment(segStart, _curBpm, db));
                        elapsedBeats += db;
                        segStart = ev.TimeSec;

                        if (ev.Kind == 1)
                        {
                            _bars.Add(new Bar(barStart, ev.TimeSec, barBeats, segs.ToArray()));
                            _curTime = ev.TimeSec;
                            _curBpm = ev.Bpm;
                            _curBeats = ev.Beats;
                            while (_evIndex < _events.Length && _events[_evIndex].TimeSec <= _curTime)
                            {
                                TimingEvent same = _events[_evIndex++];
                                _curBpm = same.Bpm;
                                if (same.Kind == 1) _curBeats = same.Beats;
                            }
                            return;
                        }

                        _curBpm = ev.Bpm;
                        continue;
                    }

                    segs.Add(new Segment(segStart, _curBpm, remBeats));
                    _bars.Add(new Bar(barStart, barEnd, barBeats, segs.ToArray()));
                    _curTime = barEnd;

                    while (_evIndex < _events.Length && _events[_evIndex].TimeSec <= _curTime + 1e-9)
                    {
                        TimingEvent atEdge = _events[_evIndex++];
                        _curBpm = atEdge.Bpm;
                        if (atEdge.Kind == 1) _curBeats = atEdge.Beats;
                    }
                    return;
                }
            }
        }

        internal readonly struct EaseCurve
        {
            private readonly byte _kind;
            private readonly float _x1, _y1, _x2, _y2;

            private EaseCurve(byte kind, float x1 = 0, float y1 = 0, float x2 = 0, float y2 = 0)
            {
                _kind = kind;
                _x1 = x1; _y1 = y1; _x2 = x2; _y2 = y2;
            }

            internal static bool TryParseName(string name, out EaseCurve curve)
            {
                curve = default;
                if (string.IsNullOrWhiteSpace(name)) return false;

                switch (name.Trim().ToLowerInvariant())
                {
                    case "linear": curve = new EaseCurve(0); return true;
                    case "step": curve = new EaseCurve(1); return true;
                    case "inquad": curve = new EaseCurve(2); return true;
                    case "outquad": curve = new EaseCurve(3); return true;
                    case "inoutquad": curve = new EaseCurve(4); return true;
                    case "incubic": curve = new EaseCurve(5); return true;
                    case "outcubic": curve = new EaseCurve(6); return true;
                    case "inoutcubic": curve = new EaseCurve(7); return true;
                    case "inquart": curve = new EaseCurve(8); return true;
                    case "outquart": curve = new EaseCurve(9); return true;
                    case "inoutquart": curve = new EaseCurve(10); return true;
                    case "insine": curve = new EaseCurve(11); return true;
                    case "outsine": curve = new EaseCurve(12); return true;
                    case "inoutsine": curve = new EaseCurve(13); return true;
                    case "inexpo": curve = new EaseCurve(14); return true;
                    case "outexpo": curve = new EaseCurve(15); return true;
                    case "inoutexpo": curve = new EaseCurve(16); return true;
                    case "incirc": curve = new EaseCurve(17); return true;
                    case "outcirc": curve = new EaseCurve(18); return true;
                    case "inoutcirc": curve = new EaseCurve(19); return true;
                    default: return false;
                }
            }

            internal static bool TryCreateBezier(float x1, float y1, float x2, float y2, out EaseCurve curve)
            {
                curve = default;
                if (!float.IsFinite(x1) || !float.IsFinite(y1) || !float.IsFinite(x2) || !float.IsFinite(y2))
                    return false;
                if (x1 < 0f || x1 > 1f || x2 < 0f || x2 > 1f)
                    return false;

                curve = new EaseCurve(255, x1, y1, x2, y2);
                return true;
            }

            internal float Eval(float t)
            {
                if (t <= 0f) return 0f;
                if (t >= 1f) return 1f;

                switch (_kind)
                {
                    case 0: return t;
                    case 1: return 0f;
                    case 2: return t * t;
                    case 3: return 1f - (1f - t) * (1f - t);
                    case 4: return t < 0.5f ? 2f * t * t : 1f - MathF.Pow(-2f * t + 2f, 2f) * 0.5f;
                    case 5: return t * t * t;
                    case 6: return 1f - MathF.Pow(1f - t, 3f);
                    case 7: return t < 0.5f ? 4f * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 3f) * 0.5f;
                    case 8: return t * t * t * t;
                    case 9: return 1f - MathF.Pow(1f - t, 4f);
                    case 10: return t < 0.5f ? 8f * t * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 4f) * 0.5f;
                    case 11: return 1f - MathF.Cos(t * MathF.PI * 0.5f);
                    case 12: return MathF.Sin(t * MathF.PI * 0.5f);
                    case 13: return -(MathF.Cos(MathF.PI * t) - 1f) * 0.5f;
                    case 14: return MathF.Pow(2f, 10f * t - 10f);
                    case 15: return 1f - MathF.Pow(2f, -10f * t);
                    case 16: return t < 0.5f ? MathF.Pow(2f, 20f * t - 10f) * 0.5f : (2f - MathF.Pow(2f, -20f * t + 10f)) * 0.5f;
                    case 17: return 1f - MathF.Sqrt(1f - t * t);
                    case 18: return MathF.Sqrt(1f - (t - 1f) * (t - 1f));
                    case 19:
                        return t < 0.5f
                            ? (1f - MathF.Sqrt(1f - MathF.Pow(2f * t, 2f))) * 0.5f
                            : (MathF.Sqrt(1f - MathF.Pow(-2f * t + 2f, 2f)) + 1f) * 0.5f;
                    case 255: return EvalBezier(t);
                    default: return t;
                }
            }

            private float EvalBezier(float x)
            {
                float lo = 0f, hi = 1f, u = x;
                for (int i = 0; i < 12; i++)
                {
                    float bx = Sample(_x1, _x2, u);
                    float diff = bx - x;
                    if (MathF.Abs(diff) < 1e-5f) break;
                    if (diff < 0f) lo = u; else hi = u;

                    float d = Derivative(_x1, _x2, u);
                    if (d > 1e-5f)
                    {
                        float next = u - diff / d;
                        u = next > lo && next < hi ? next : 0.5f * (lo + hi);
                    }
                    else
                    {
                        u = 0.5f * (lo + hi);
                    }
                }
                return Sample(_y1, _y2, u);
            }

            private static float Sample(float p1, float p2, float u)
            {
                float inv = 1f - u;
                return 3f * inv * inv * u * p1 + 3f * inv * u * u * p2 + u * u * u;
            }

            private static float Derivative(float p1, float p2, float u)
            {
                float inv = 1f - u;
                return 3f * inv * inv * p1 + 6f * inv * u * (p2 - p1) + 3f * u * u * (1f - p2);
            }
        }

        internal readonly struct KeyframeTrack
        {
            internal readonly double[] Times;
            internal readonly float[] Values;
            internal readonly EaseCurve[] Eases;

            internal double StartSec => Times[0];
            internal double EndSec => Times[Times.Length - 1];

            internal KeyframeTrack(double[] times, float[] values, EaseCurve[] eases)
            {
                Times = times;
                Values = values;
                Eases = eases;
            }

            internal bool Evaluate(double timeSec, out float value, out float progress, out float duration, out float localTime)
            {
                double start = StartSec;
                double end = EndSec;
                if (timeSec < start || timeSec >= end)
                {
                    value = progress = duration = localTime = 0f;
                    return false;
                }

                double span = end - start;
                duration = (float)span;
                localTime = (float)(timeSec - start);
                progress = span > 0.0 ? (float)((timeSec - start) / span) : 0f;

                int seg = 0;
                int lastSeg = Times.Length - 2;
                while (seg < lastSeg && timeSec >= Times[seg + 1]) seg++;

                double segSpan = Times[seg + 1] - Times[seg];
                float localT = segSpan > 0.0 ? (float)((timeSec - Times[seg]) / segSpan) : 0f;
                float k = Eases[seg].Eval(localT);
                value = Values[seg] + (Values[seg + 1] - Values[seg]) * k;
                return true;
            }
        }

        /// <summary>Parses header BPM/beats and timing events directly from an ICP1 chart buffer.</summary>
        internal static bool TryParseIcp1(byte[] bytes, out ChartTimeline timeline, out string error)
        {
            timeline = null;
            error = null;

            if (bytes == null || bytes.Length < HeaderSize)
            {
                error = "chart data is shorter than the ICP1 header";
                return false;
            }

            uint magic = BitConverter.ToUInt32(bytes, 0);
            ushort version = BitConverter.ToUInt16(bytes, 4);
            ushort headerSize = BitConverter.ToUInt16(bytes, 6);
            ushort noteSize = BitConverter.ToUInt16(bytes, 8);
            ushort eventSize = BitConverter.ToUInt16(bytes, 10);
            int noteCount = BitConverter.ToInt32(bytes, 12);
            int eventCount = BitConverter.ToInt32(bytes, 16);

            if (magic != Icp1Magic || version != 1 || headerSize != HeaderSize ||
                noteSize != NoteRecordSize || eventSize != EventRecordSize ||
                noteCount < 0 || eventCount < 0)
            {
                error = "chart header is not a supported ICP1 container";
                return false;
            }

            long expectedLen = (long)HeaderSize + (long)noteCount * NoteRecordSize + (long)eventCount * EventRecordSize;
            if (expectedLen != bytes.Length)
            {
                error = "chart length does not match its ICP1 header";
                return false;
            }

            float bpm = BitConverter.ToSingle(bytes, 20);
            float beats = BitConverter.ToSingle(bytes, 24);
            if (!float.IsFinite(bpm) || bpm <= 0f || !float.IsFinite(beats) || beats <= 0f)
            {
                error = "chart header has non-positive BPM or beats";
                return false;
            }

            var events = new List<TimingEvent>();
            int evOffset = HeaderSize + noteCount * NoteRecordSize;
            for (int i = 0; i < eventCount; i++)
            {
                int pos = evOffset + i * EventRecordSize;
                int timeMs = BitConverter.ToInt32(bytes, pos + 8);
                int kind = BitConverter.ToInt32(bytes, pos + 12);
                if (kind != 1 && kind != 2) continue;

                double evBpm = BitConverter.ToDouble(bytes, pos + 16);
                float evBeats = BitConverter.ToSingle(bytes, pos + 24);
                if (!double.IsFinite(evBpm) || evBpm <= 0.0) continue;
                if (kind == 1 && (!float.IsFinite(evBeats) || evBeats <= 0f)) continue;

                events.Add(new TimingEvent(timeMs * 0.001, kind, evBpm, evBeats));
            }

            timeline = new ChartTimeline(bpm, beats, events.ToArray());
            return true;
        }
    }
}
