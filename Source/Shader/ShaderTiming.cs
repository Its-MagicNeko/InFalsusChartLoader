using System;
using System.Collections.Generic;

namespace InFalsusChartLoader
{
    /// <summary>Builds chart timelines from decoded chart tuples and evaluates keyframed shader curves.</summary>
    internal static unsafe class ShaderTiming
    {
        internal const double MaxChartSec = ChartCodec.MaxChartMs * 0.001;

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
                    if (ev.Kind == GameSchema.ChartEventMeasureKind) _curBeats = ev.Beats;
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
                int last = bar.Segments.Length - 1;
                for (int i = 0; i < last; i++)
                {
                    Segment seg = bar.Segments[i];
                    if (targetBeats <= accBeats + seg.BeatsSpan)
                    {
                        double t = seg.StartSec + (targetBeats - accBeats) * (60.0 / seg.Bpm);
                        return t > bar.EndSec ? bar.EndSec : t;
                    }
                    accBeats += seg.BeatsSpan;
                }

                Segment tail = bar.Segments[last];
                double tailT = tail.StartSec + (targetBeats - accBeats) * (60.0 / tail.Bpm);
                return tailT > bar.EndSec ? bar.EndSec : tailT;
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

                        if (ev.Kind == GameSchema.ChartEventMeasureKind)
                        {
                            _bars.Add(new Bar(barStart, ev.TimeSec, barBeats, segs.ToArray()));
                            _curTime = ev.TimeSec;
                            _curBpm = ev.Bpm;
                            _curBeats = ev.Beats;
                            while (_evIndex < _events.Length && _events[_evIndex].TimeSec <= _curTime)
                            {
                                TimingEvent same = _events[_evIndex++];
                                _curBpm = same.Bpm;
                                if (same.Kind == GameSchema.ChartEventMeasureKind) _curBeats = same.Beats;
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
                        if (atEdge.Kind == GameSchema.ChartEventMeasureKind) _curBeats = atEdge.Beats;
                    }
                    return;
                }
            }
        }

        internal readonly struct EaseCurve
        {
            private enum Kind : byte
            {
                Linear, Step,
                InQuad, OutQuad, InOutQuad,
                InCubic, OutCubic, InOutCubic,
                InQuart, OutQuart, InOutQuart,
                InSine, OutSine, InOutSine,
                InExpo, OutExpo, InOutExpo,
                InCirc, OutCirc, InOutCirc,
                Bezier,
            }

            private readonly Kind _kind;
            private readonly float _x1, _y1, _x2, _y2;

            private EaseCurve(Kind kind, float x1 = 0, float y1 = 0, float x2 = 0, float y2 = 0)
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
                    case "linear": curve = new EaseCurve(Kind.Linear); return true;
                    case "step": curve = new EaseCurve(Kind.Step); return true;
                    case "inquad": curve = new EaseCurve(Kind.InQuad); return true;
                    case "outquad": curve = new EaseCurve(Kind.OutQuad); return true;
                    case "inoutquad": curve = new EaseCurve(Kind.InOutQuad); return true;
                    case "incubic": curve = new EaseCurve(Kind.InCubic); return true;
                    case "outcubic": curve = new EaseCurve(Kind.OutCubic); return true;
                    case "inoutcubic": curve = new EaseCurve(Kind.InOutCubic); return true;
                    case "inquart": curve = new EaseCurve(Kind.InQuart); return true;
                    case "outquart": curve = new EaseCurve(Kind.OutQuart); return true;
                    case "inoutquart": curve = new EaseCurve(Kind.InOutQuart); return true;
                    case "insine": curve = new EaseCurve(Kind.InSine); return true;
                    case "outsine": curve = new EaseCurve(Kind.OutSine); return true;
                    case "inoutsine": curve = new EaseCurve(Kind.InOutSine); return true;
                    case "inexpo": curve = new EaseCurve(Kind.InExpo); return true;
                    case "outexpo": curve = new EaseCurve(Kind.OutExpo); return true;
                    case "inoutexpo": curve = new EaseCurve(Kind.InOutExpo); return true;
                    case "incirc": curve = new EaseCurve(Kind.InCirc); return true;
                    case "outcirc": curve = new EaseCurve(Kind.OutCirc); return true;
                    case "inoutcirc": curve = new EaseCurve(Kind.InOutCirc); return true;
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

                curve = new EaseCurve(Kind.Bezier, x1, y1, x2, y2);
                return true;
            }

            internal float Eval(float t)
            {
                if (t <= 0f) return 0f;
                if (t >= 1f) return 1f;

                switch (_kind)
                {
                    case Kind.Linear: return t;
                    case Kind.Step: return 0f;
                    case Kind.InQuad: return t * t;
                    case Kind.OutQuad: return 1f - (1f - t) * (1f - t);
                    case Kind.InOutQuad: { float u = -2f * t + 2f; return t < 0.5f ? 2f * t * t : 1f - u * u * 0.5f; }
                    case Kind.InCubic: return t * t * t;
                    case Kind.OutCubic: { float u = 1f - t; return 1f - u * u * u; }
                    case Kind.InOutCubic: { float u = -2f * t + 2f; return t < 0.5f ? 4f * t * t * t : 1f - u * u * u * 0.5f; }
                    case Kind.InQuart: { float t2 = t * t; return t2 * t2; }
                    case Kind.OutQuart: { float u = 1f - t; float u2 = u * u; return 1f - u2 * u2; }
                    case Kind.InOutQuart: { float t2 = t * t; float u = -2f * t + 2f; float u2 = u * u; return t < 0.5f ? 8f * t2 * t2 : 1f - u2 * u2 * 0.5f; }
                    case Kind.InSine: return 1f - MathF.Cos(t * MathF.PI * 0.5f);
                    case Kind.OutSine: return MathF.Sin(t * MathF.PI * 0.5f);
                    case Kind.InOutSine: return -(MathF.Cos(MathF.PI * t) - 1f) * 0.5f;
                    case Kind.InExpo: return MathF.Pow(2f, 10f * t - 10f);
                    case Kind.OutExpo: return 1f - MathF.Pow(2f, -10f * t);
                    case Kind.InOutExpo: return t < 0.5f ? MathF.Pow(2f, 20f * t - 10f) * 0.5f : (2f - MathF.Pow(2f, -20f * t + 10f)) * 0.5f;
                    case Kind.InCirc: return 1f - MathF.Sqrt(1f - t * t);
                    case Kind.OutCirc: return MathF.Sqrt(1f - (t - 1f) * (t - 1f));
                    case Kind.InOutCirc:
                        if (t < 0.5f) { float u = 2f * t; return (1f - MathF.Sqrt(1f - u * u)) * 0.5f; }
                        else { float u = -2f * t + 2f; return (MathF.Sqrt(1f - u * u) + 1f) * 0.5f; }
                    case Kind.Bezier: return EvalBezier(t);
                    default: throw new InvalidOperationException();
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
                progress = (float)((timeSec - start) / span);

                int seg = 0;
                int lastSeg = Times.Length - 2;
                while (seg < lastSeg && timeSec >= Times[seg + 1]) seg++;

                float localT = (float)((timeSec - Times[seg]) / (Times[seg + 1] - Times[seg]));
                float k = Eases[seg].Eval(localT);
                value = Values[seg] + (Values[seg + 1] - Values[seg]) * k;
                return true;
            }
        }

        /// <summary>Extracts header BPM/beats and timing events from a decoded chart tuple.</summary>
        internal static bool TryFromTuple(IntPtr tuple, out ChartTimeline timeline, out string error)
        {
            timeline = null;
            error = null;

            if (GameSchema.ChartTupleHeaderOffset < 0 ||
                GameSchema.ChartHeaderBpmOffset < 0 ||
                GameSchema.ChartHeaderBeatsOffset < 0 ||
                GameSchema.ChartTupleEventsOffset < 0 ||
                GameSchema.ChartEventSize <= 0 ||
                GameSchema.ChartEventTimeMsOffset < 0 ||
                GameSchema.ChartEventKindOffset < 0 ||
                GameSchema.ChartEventMeasureKind < 0 ||
                GameSchema.ChartEventBpmKind < 0 ||
                GameSchema.ChartEventBpmOffset < 0 ||
                GameSchema.ChartEventBeatsOffset < 0)
            {
                error = "chart timing layout could not be read in this build";
                return false;
            }

            IntPtr header = tuple + GameSchema.ChartTupleHeaderOffset;
            float bpm = Memory.F32(header + GameSchema.ChartHeaderBpmOffset);
            float beats = Memory.F32(header + GameSchema.ChartHeaderBeatsOffset);
            if (!float.IsFinite(bpm) || bpm <= 0f || !float.IsFinite(beats) || beats <= 0f)
            {
                error = "chart header has non-positive BPM or beats";
                return false;
            }

            IntPtr list = Memory.Ptr(tuple + GameSchema.ChartTupleEventsOffset);
            if (!Memory.TryList(list, out IntPtr items, out int count))
            {
                error = "chart timing event list could not be read";
                return false;
            }

            int measureKind = GameSchema.ChartEventMeasureKind;
            int bpmKind = GameSchema.ChartEventBpmKind;
            var events = new List<TimingEvent>();
            for (int i = 0; i < count; i++)
            {
                IntPtr ev = items + i * GameSchema.ChartEventSize;
                int kind = Memory.I32(ev + GameSchema.ChartEventKindOffset);
                if (kind != measureKind && kind != bpmKind) continue;

                int timeMs = Memory.I32(ev + GameSchema.ChartEventTimeMsOffset);
                double evBpm = *(double*)(ev + GameSchema.ChartEventBpmOffset);
                float evBeats = Memory.F32(ev + GameSchema.ChartEventBeatsOffset);
                if (!double.IsFinite(evBpm) || evBpm <= 0.0 ||
                    (kind == measureKind && (!float.IsFinite(evBeats) || evBeats <= 0f)))
                {
                    error = "chart timing event has non-positive BPM or beats";
                    return false;
                }

                events.Add(new TimingEvent(timeMs * 0.001, kind, evBpm, evBeats));
            }

            for (int i = 1; i < events.Count; i++)
            {
                TimingEvent cur = events[i];
                int j = i - 1;
                while (j >= 0 && events[j].TimeSec > cur.TimeSec)
                {
                    events[j + 1] = events[j];
                    j--;
                }
                if (j + 1 != i) events[j + 1] = cur;
            }

            timeline = new ChartTimeline(bpm, beats, events.ToArray());
            return true;
        }
    }
}
