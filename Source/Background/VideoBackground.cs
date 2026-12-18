using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Drives a Unity VideoPlayer onto a RenderTexture synchronized with the game's chart clock.</summary>
    internal static unsafe class VideoBackground
    {
        private const int TextureWidth = 1920;
        private const int TextureHeight = 1080;

        private const double ClockSlack = 0.3;
        private const double Chase = 6.0;
        private const long PlaceCooldownMs = 250;
        private const string PlaceFailed =
            "the background video could not be placed on the chart clock; it will run out of step with the chart";
        private const string StartFailed =
            "the background video could not be started with the song; the background will not move with it";

        private static IntPtr _object;
        private static IntPtr _player;
        private static IntPtr _texture;
        private static IntPtr _material;
        private static string _playing;
        private static IntPtr _objectHandle, _playerHandle, _textureHandle, _materialHandle;

        private static bool _armed;
        private static bool _running;
        private static bool _held;
        private static bool _ended;
        private static bool _firstFramePending;
        private static bool _rewound;
        private static bool _unavailable;
        private static bool _placeWarned;

        private static double _heldClock = double.NaN;
        private static double _lastClock = double.NaN;
        private static long _lastPlace = long.MinValue;
        private static double _length = -1.0;

        private static IntPtr _getIsPlayingInfo, _getIsPreparedInfo, _getTimeInfo, _getLengthInfo;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte> _getIsPlayingFn, _getIsPreparedFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double> _getTimeFn, _getLengthFn;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double> _engineClockFn;
        private static IntPtr _engineClockInfo;

        private static int _videoSourceUrl = int.MinValue;
        private static int _videoRenderModeRt = int.MinValue;
        private static int _videoAudioNone = int.MinValue;

        private static readonly Dictionary<(IntPtr, string, int), IntPtr> Methods = new();
        private static IntPtr _lastResult;

        internal static IntPtr Material(string path, out string reason)
        {
            reason = null;
            if (_unavailable) return IntPtr.Zero;

            if (_playing == path && _material != IntPtr.Zero)
            {
                _firstFramePending = true;
                Park(out _);
                if (!Show(_texture, out reason)) return IntPtr.Zero;

                _armed = _running = _held = _ended = false;
                return _material;
            }

            try
            {
                if (!Ensure(out reason)) { _unavailable = true; return IntPtr.Zero; }
                if (_playing != null) Stop();

                EnsureVideoEnums();
                if (_videoSourceUrl < 0 || _videoRenderModeRt < 0 || _videoAudioNone < 0)
                {
                    reason = "VideoPlayer enum values could not be read";
                    return IntPtr.Zero;
                }

                if (!Set("set_source", _videoSourceUrl, out reason)) return IntPtr.Zero;
                if (!Set("set_url", FileUrl(path), out reason)) return IntPtr.Zero;
                if (!Set("set_renderMode", _videoRenderModeRt, out reason)) return IntPtr.Zero;
                if (!Set("set_targetTexture", _texture, out reason)) return IntPtr.Zero;
                if (!Set("set_isLooping", false, out reason)) return IntPtr.Zero;
                if (!Set("set_playOnAwake", false, out reason)) return IntPtr.Zero;
                if (!Set("set_audioOutputMode", _videoAudioNone, out reason)) return IntPtr.Zero;

                _firstFramePending = true;
                if (!Call("Prepare", _player, out reason)) return IntPtr.Zero;
                if (!Show(_texture, out reason)) return IntPtr.Zero;

                _playing = path;
                _length = -1.0;
                _armed = _running = _held = _ended = false;
                Diagnostics.Info($"background video '{System.IO.Path.GetFileName(path)}' ready; it starts with the song");
                return _material;
            }
            catch (Exception e)
            {
#if DEBUG
                reason = $"the background video could not be prepared: {Diagnostics.Describe(e)}";
#else
                _ = e;
#endif
                return IntPtr.Zero;
            }
        }

        internal static bool Owns(IntPtr material) => material != IntPtr.Zero && material == _material;

        internal static void Forget(string path)
        {
            if (_playing != path) return;
            Stop();
            _playing = null;
            _length = -1.0;
        }

        /// <summary>Moves the video texture onto a clone of the game's background material and releases the previous material.</summary>
        internal static IntPtr Rebase(IntPtr gameMaterial, out string reason)
        {
            reason = null;
            if (_material == IntPtr.Zero)
            {
                reason = "no clip material is loaded";
                return IntPtr.Zero;
            }

            IntPtr clone = JacketFactory.CloneFrom(gameMaterial, out reason);
            if (clone == IntPtr.Zero) return IntPtr.Zero;

            if (!Show(clone, _texture, out reason))
            {
                JacketFactory.ReleaseMaterial(clone);
                return IntPtr.Zero;
            }

            IntPtr old = _material;
            FreeHandle(ref _materialHandle);
            _material = clone;
            Root(ref _materialHandle, clone);
            if (old != IntPtr.Zero)
            {
                JacketCatalog.ForgetMaterial(old);
                JacketFactory.ReleaseMaterial(old);
            }
            return clone;
        }

        internal static void Restart()
        {
            if (_player == IntPtr.Zero || _playing == null) return;

            _firstFramePending = true;
            Park(out _);

            _armed = true;
            _running = _held = _ended = false;
            Diagnostics.Info($"background video '{System.IO.Path.GetFileName(_playing)}' waits for the song");
        }

        internal static void Follow()
        {
            if (_player == IntPtr.Zero || _playing == null) return;

            if (_firstFramePending)
            {
                Park(out _);
                if (_firstFramePending) return;
            }

            double clock = ChartClock();
            if (double.IsNaN(clock))
            {
                if (_held) _heldClock = double.NaN;
                return;
            }

            bool moved = clock != _lastClock;
            _lastClock = clock;

            if (!_running && !_held && clock < 0.0 && IsPlaying())
            {
                Park(out _);
                return;
            }

            if (!_armed) return;

            if (_held)
            {
                if (double.IsNaN(_heldClock)) return;
                if (!_rewound)
                {
                    if (clock < _heldClock - ClockSlack) _rewound = true;
                    return;
                }

                double held = Time();
                if (held < 0.0 || clock < held) return;
                Resume();
                return;
            }

            if (_ended) return;

            if (!_running)
            {
                if (clock >= 0.0) Start(clock);
                return;
            }

            if (FilmOver()) return;
            Place(clock, moved);
        }

        internal static void Hold()
        {
            if (_player == IntPtr.Zero || !_running || _held) return;

            if (!Call("Pause", _player, out string reason))
            {
                Diagnostics.Warn($"the background video could not be held for the pause: {reason}");
                return;
            }

            _held = true;
            _heldClock = ChartClock();
            _rewound = false;
#if DEBUG
            Holds++;
            double held = Time();
            Diagnostics.Info(held < 0.0
                ? $"the clip would not say where it was; the song was held at {_heldClock:F3} s"
                : $"the clip is at {held:F3} s while the song was held at {_heldClock:F3} s");
#endif
        }

        internal static void Resume(bool atMusicReturn = false)
        {
            if (_player == IntPtr.Zero || !_running || !_held || _ended) return;
            if (atMusicReturn && !double.IsNaN(_heldClock)) return;

            _held = false;
            double clock = ChartClock();
            if (!double.IsNaN(clock)) Place(clock);

            if (!Call("Play", _player, out string reason))
            {
                Diagnostics.Warn($"the background video could not be resumed: {reason}");
                return;
            }

#if DEBUG
            Resumes++;
#endif
        }

        internal static void Stop()
        {
            if (_player == IntPtr.Zero) return;

            if (JacketFactory.IsAlive(_player))
            {
                if (!Call("Stop", _player, out string reason))
                    Diagnostics.Warn($"the background video could not be stopped: {reason}");

                if (!Set("set_url", string.Empty, out reason))
                    Diagnostics.Warn($"the background video's source could not be cleared: {reason}");
            }

            _playing = null;
            _firstFramePending = _armed = _running = _held = _ended = false;
        }

        /// <summary>Stops playback and frees all Unity objects and GC handles on mod shutdown.</summary>
        internal static void Shutdown()
        {
            Stop();

            if (_material != IntPtr.Zero)
            {
                JacketCatalog.ForgetMaterial(_material);
                JacketFactory.ReleaseMaterial(_material);
                _material = IntPtr.Zero;
            }
            if (_texture != IntPtr.Zero) { JacketFactory.ReleaseTexture(_texture); _texture = IntPtr.Zero; }
            if (_object != IntPtr.Zero) { JacketFactory.ReleaseObject(_object); _object = IntPtr.Zero; }
            _player = IntPtr.Zero;

            FreeHandle(ref _materialHandle);
            FreeHandle(ref _textureHandle);
            FreeHandle(ref _playerHandle);
            FreeHandle(ref _objectHandle);
        }

#if DEBUG
        internal static long Starts, Holds, Resumes;

        internal static double Skew
        {
            get
            {
                if (_player == IntPtr.Zero || _playing == null) return double.NaN;
                double clock = ChartClock();
                double at = Time();
                return double.IsNaN(clock) || at < 0.0 ? double.NaN : at - clock;
            }
        }

        internal static string State
        {
            get
            {
                if (_unavailable) return "fail";
                if (_player == IntPtr.Zero) return "none";
                if (_ended) return "end";
                if (IsPlaying()) return "play";
                if (IsPrepared()) return "ready";
                return "load";
            }
        }
#endif

        private static void Park(out string reason)
        {
            reason = null;
            if (!IsPrepared()) return;

            if (!Call("Pause", _player, out reason)) return;
            if (!Set("set_time", 0.0, out reason)) return;
            _firstFramePending = false;
        }

        private static bool FilmOver()
        {
            if (_ended) return true;
            if (_running && !IsPlaying())
            {
                double length = Length();
                double clock = ChartClock();
                if (length > 0.0 && !double.IsNaN(clock) && clock >= length)
                {
                    _ended = true;
                    _running = false;
                    Diagnostics.Info("background video played out; its last frame stays for the song");
                    return true;
                }
            }
            return false;
        }

        private static void Place(double clock, bool moved = true)
        {
            double at = Time();
            if (at < 0.0) return;

            double off = at - clock;
            if (off <= ClockSlack && off >= -ClockSlack) return;
            if (off > Chase || off < -Chase || !moved) return;

            long now = Environment.TickCount64;
            if (now - _lastPlace < PlaceCooldownMs) return;

            if (!Set("set_time", clock, out _))
            {
                _lastPlace = now;
                if (!_placeWarned)
                {
                    _placeWarned = true;
                    Diagnostics.WarnRelease(PlaceFailed);
                }
                return;
            }

            _lastPlace = now;
        }

        private static bool Start(double clock)
        {
            Park(out _);
            if (!Show(_texture, out string reason) || !Call("Play", _player, out reason))
            {
                Diagnostics.Warn($"the background video could not be started with the song: {reason}");
                Diagnostics.WarnRelease(StartFailed);
                _armed = false;
                return false;
            }

            _running = true;
#if DEBUG
            Starts++;
#endif
            Diagnostics.Info($"background video started with the song ({clock:F3} s on the chart clock)");
            return true;
        }

        private static double ChartClock()
        {
            GameSchema.EnsureInitialized();
            if (GameSchema.GameSceneEngineField == IntPtr.Zero) return double.NaN;

            if (_engineClockFn == null)
            {
                _engineClockInfo = GameSchema.EngineClockMethod;
                IntPtr code = GameSchema.CodeOf(_engineClockInfo);
                if (code == IntPtr.Zero) return double.NaN;
                _engineClockFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double>)code;
            }

            IntPtr engine = RuntimeOffsets.ReadStaticPtr(GameSchema.GameSceneEngineField);
            if (!Memory.LooksLikeObject(engine)) return double.NaN;
            return _engineClockFn(engine, _engineClockInfo);
        }

        private static bool IsPlaying() =>
            _getIsPlayingFn != null && _player != IntPtr.Zero && _getIsPlayingFn(_player, _getIsPlayingInfo) != 0;

        private static bool IsPrepared() =>
            _getIsPreparedFn != null && _player != IntPtr.Zero && _getIsPreparedFn(_player, _getIsPreparedInfo) != 0;

        private static double Time() =>
            _getTimeFn != null && _player != IntPtr.Zero ? _getTimeFn(_player, _getTimeInfo) : -1.0;

        private static double Length()
        {
            if (_length >= 0.0) return _length;
            if (_getLengthFn == null || _player == IntPtr.Zero) return 0.0;
            return _length = _getLengthFn(_player, _getLengthInfo);
        }

        private static void EnsureVideoEnums()
        {
            if (_videoSourceUrl != int.MinValue) return;
            _videoSourceUrl = FieldResolver.EnumValue("UnityEngine.Video.VideoSource", "Url");
            _videoRenderModeRt = FieldResolver.EnumValue("UnityEngine.Video.VideoRenderMode", "RenderTexture");
            _videoAudioNone = FieldResolver.EnumValue("UnityEngine.Video.VideoAudioOutputMode", "None");
        }

        private static bool Ensure(out string reason)
        {
            reason = null;
            if (_player != IntPtr.Zero) return true;

            IntPtr gameObjectClass = Require("UnityEngine.GameObject", out reason);
            IntPtr videoClass = Require("UnityEngine.Video.VideoPlayer", out reason);
            IntPtr textureClass = Require("UnityEngine.RenderTexture", out reason);
            IntPtr objectClass = Require("UnityEngine.Object", out reason);
            if (gameObjectClass == IntPtr.Zero || videoClass == IntPtr.Zero ||
                textureClass == IntPtr.Zero || objectClass == IntPtr.Zero)
                return false;

            IntPtr go = IL2CPP.il2cpp_object_new(gameObjectClass);
            if (go == IntPtr.Zero) return false;

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = IL2CPP.ManagedStringToIl2Cpp("InFalsusChartLoader background video");
            if (!Invoke(Entry(go, ".ctor", 1), go, args, 1, out reason)) return false;

            args[0] = go;
            if (!Invoke(EntryOn(objectClass, "DontDestroyOnLoad", 1), IntPtr.Zero, args, 1, out reason)) return false;

            IntPtr type = IL2CPP.il2cpp_class_get_type(videoClass);
            if (type == IntPtr.Zero) return false;

            args[0] = IL2CPP.il2cpp_type_get_object(type);
            if (!Invoke(Entry(go, "AddComponent", 1), go, args, 1, out reason)) return false;
            IntPtr player = _lastResult;
            if (!Memory.LooksLikeObject(player) || !IsVideoPlayer(IL2CPP.il2cpp_object_get_class(player), videoClass))
                return false;

            IntPtr texture = IL2CPP.il2cpp_object_new(textureClass);
            if (texture == IntPtr.Zero) return false;

            IntPtr rtCtor = FindRenderTextureCtor(textureClass);
            int rtFormat = JacketFactory.RenderTextureDefaultFormat();
            if (rtCtor == IntPtr.Zero || rtFormat < 0)
            {
                reason = "RenderTexture(int, int, int, RenderTextureFormat) could not be found";
                return false;
            }

            int width = TextureWidth, height = TextureHeight, depth = 0;
            IntPtr* textureArgs = stackalloc IntPtr[4];
            textureArgs[0] = (IntPtr)(&width);
            textureArgs[1] = (IntPtr)(&height);
            textureArgs[2] = (IntPtr)(&depth);
            textureArgs[3] = (IntPtr)(&rtFormat);
            if (!Invoke(rtCtor, texture, textureArgs, 4, out reason)) return false;

            if (!Call("Create", texture, out reason)) return false;
            if (WidthOf(texture) != TextureWidth) return false;

            IntPtr material = JacketFactory.BuildFromTexture(texture, "background", out reason);
            if (material == IntPtr.Zero) return false;

            _object = go;
            _player = player;
            _texture = texture;
            _material = material;
            Root(ref _objectHandle, go);
            Root(ref _playerHandle, player);
            Root(ref _textureHandle, texture);
            Root(ref _materialHandle, material);

            _getIsPlayingInfo = Entry(player, "get_isPlaying", 0);
            _getIsPreparedInfo = Entry(player, "get_isPrepared", 0);
            _getTimeInfo = Entry(player, "get_time", 0);
            _getLengthInfo = Entry(player, "get_length", 0);
            _getIsPlayingFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)GameSchema.CodeOf(_getIsPlayingInfo);
            _getIsPreparedFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)GameSchema.CodeOf(_getIsPreparedInfo);
            _getTimeFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double>)GameSchema.CodeOf(_getTimeInfo);
            _getLengthFn = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, double>)GameSchema.CodeOf(_getLengthInfo);

            Diagnostics.Info("the background video player is ready");
            return true;
        }

        private static IntPtr FindRenderTextureCtor(IntPtr rtClass)
        {
            IntPtr rtFmt = InteropTypeIndex.ResolveOptional("UnityEngine.RenderTextureFormat");
            foreach (IntPtr m in GameSchema.MethodsOf(rtClass))
            {
                if (IL2CPP.il2cpp_method_get_name_(m) != ".ctor") continue;
                if (IL2CPP.il2cpp_method_get_param_count(m) != 4) continue;
                IntPtr p3 = IL2CPP.il2cpp_class_from_type(IL2CPP.il2cpp_method_get_param(m, 3));
                if (p3 == rtFmt) return m;
            }
            return IntPtr.Zero;
        }

        private static int WidthOf(IntPtr texture)
        {
            IntPtr getter = Entry(texture, "get_width", 0);
            if (getter == IntPtr.Zero) return -1;
            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = IL2CPP.il2cpp_runtime_invoke(getter, texture, null, ref raised);
            return raised == IntPtr.Zero && boxed != IntPtr.Zero ? *(int*)(boxed + RuntimeOffsets.BoxedData) : -1;
        }

        private static bool IsVideoPlayer(IntPtr klass, IntPtr wanted)
        {
            for (IntPtr at = klass; at != IntPtr.Zero; at = IL2CPP.il2cpp_class_get_parent(at))
                if (at == wanted) return true;
            return false;
        }

        private static void Root(ref IntPtr handle, IntPtr obj)
        {
            if (handle == IntPtr.Zero && obj != IntPtr.Zero)
                handle = IL2CPP.il2cpp_gchandle_new(obj, false);
        }

        private static void FreeHandle(ref IntPtr handle)
        {
            if (handle == IntPtr.Zero) return;
            IL2CPP.il2cpp_gchandle_free(handle);
            handle = IntPtr.Zero;
        }

        private static bool Call(string name, IntPtr instance, out string reason)
        {
            reason = null;
            IntPtr method = Entry(instance, name, 0);
            if (method == IntPtr.Zero) return false;

            IntPtr raised = IntPtr.Zero;
            _lastResult = IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            if (raised == IntPtr.Zero) return true;
#if DEBUG
            reason = $"VideoPlayer.{name} raised: {Raised.Text(raised)}";
#endif
            return false;
        }

        private static bool Set(string name, int value, out string reason) => SetArgument(name, (IntPtr)(&value), out reason);
        private static bool Set(string name, double value, out string reason) => SetArgument(name, (IntPtr)(&value), out reason);
        private static bool Set(string name, bool value, out string reason) { byte b = value ? (byte)1 : (byte)0; return SetArgument(name, (IntPtr)(&b), out reason); }
        private static bool Set(string name, IntPtr value, out string reason) => SetArgument(name, value, out reason);
        private static bool Set(string name, string value, out string reason) => SetArgument(name, IL2CPP.ManagedStringToIl2Cpp(value), out reason);

        private static bool SetArgument(string name, IntPtr argument, out string reason)
        {
            reason = null;
            if (_player == IntPtr.Zero) return false;

            IntPtr method = Entry(_player, name, 1);
            if (method == IntPtr.Zero) return false;

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = argument;
            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, _player, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
#if DEBUG
            reason = $"VideoPlayer.{name} raised: {Raised.Text(raised)}";
#endif
            return false;
        }

        private static bool Show(IntPtr material, IntPtr texture, out string reason) =>
            JacketFactory.SetMainTexture(material, texture, out reason);

        private static bool Show(IntPtr texture, out string reason) => Show(_material, texture, out reason);

        private static string FileUrl(string path) => "file:///" + path.Replace('\\', '/');

        private static IntPtr Entry(IntPtr instance, string name, int parameters) =>
            Memory.LooksLikeObject(instance) ? EntryOn(IL2CPP.il2cpp_object_get_class(instance), name, parameters) : IntPtr.Zero;

        private static IntPtr EntryOn(IntPtr klass, string name, int parameters)
        {
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            var key = (klass, name, parameters);
            if (Methods.TryGetValue(key, out IntPtr cached)) return cached;

            IntPtr method = IL2CPP.il2cpp_class_get_method_from_name(klass, name, parameters);
            if (method != IntPtr.Zero) Methods[key] = method;
            return method;
        }

        private static IntPtr Require(string fullName, out string reason)
        {
            reason = null;
            IntPtr klass = InteropTypeIndex.ResolveOptional(fullName);
            if (klass != IntPtr.Zero)
            {
                IL2CPP.il2cpp_runtime_class_init(klass);
                return klass;
            }
#if DEBUG
            reason = $"{fullName} could not be found";
#endif
            return IntPtr.Zero;
        }

        private static bool Invoke(IntPtr method, IntPtr instance, IntPtr* args, int count, out string reason)
        {
            reason = null;
            if (method == IntPtr.Zero) return false;
            IntPtr raised = IntPtr.Zero;
            _lastResult = IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised == IntPtr.Zero) return true;
#if DEBUG
            reason = Raised.Text(raised);
#endif
            return false;
        }
    }
}
