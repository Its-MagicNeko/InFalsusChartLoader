using System;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Refreshes SongSelectScene and PackSelectScene after a live reload via the game's own methods.</summary>
    internal static unsafe class SongSelectRefresh
    {
        internal const string PackListUnavailable =
            "the pack list is not in this build; an empty custom pack will keep its category entry";

        private const string PackSwitchFailed =
            "the category switch could not be completed; the song list was not rebuilt";

        private static IntPtr _sceneClass;
        private static int _packLayerField = Offsets.Unresolved;
        private static int _packButtonField = Offsets.Unresolved;
        private static int _onPackSelectedField = Offsets.Unresolved;
        private static bool _resolved;
        private static bool _missing;

        internal static void Structure()
        {
            IntPtr scene = Scene();
            if (scene == IntPtr.Zero || !Resolve()) return;

            ushort invalidPack = GameSchema.InvalidPackId;
            ushort packId = invalidPack;
            bool fromLast = Positions.Ready && Positions.LastPack(out packId);
            if (!fromLast && !CurrentPackId(out packId))
            {
                Diagnostics.Error("the current pack could not be read; the song list was not rebuilt");
                return;
            }

            if (packId != invalidPack && !SongCatalog.LivePackExists(packId))
            {
                packId = invalidPack;
                SetSelectedPack(invalidPack);
            }

            PackScreenRebuild.Rebuild(scene);

            IntPtr layer = Memory.Ptr(scene + _packLayerField);
            RefreshSongs(scene);

            if (fromLast && packId == invalidPack && !CategoryOpen(layer))
            {
                SwitchToAllSongs(scene, layer);
                return;
            }

            IntPtr packView = packId == invalidPack ? IntPtr.Zero : PackFor(layer, packId);
            ApplyInline(scene, packView);
        }

        private static void SwitchToAllSongs(IntPtr scene, IntPtr layer)
        {
            if (!Memory.LooksLikeObject(layer) || _onPackSelectedField < 0 || _packButtonField < 0 ||
                GameSchema.PackButtonFinishTransition == IntPtr.Zero)
            {
                Diagnostics.Error(PackSwitchFailed);
                return;
            }

            IntPtr del = Memory.Ptr(layer + _onPackSelectedField);
            if (Memory.LooksLikeObject(del))
            {
                IntPtr invoke = MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(del), "Invoke", 1);
                if (invoke != IntPtr.Zero)
                {
                    IntPtr* delArgs = stackalloc IntPtr[1];
                    delArgs[0] = IntPtr.Zero;
                    Invoke(invoke, del, delArgs, PackSwitchFailed);
                }
            }

            IntPtr button = Memory.Ptr(scene + _packButtonField);
            if (!Memory.LooksLikeObject(button)) return;

            IntPtr* complete = stackalloc IntPtr[1];
            complete[0] = IntPtr.Zero;
            Invoke(GameSchema.PackButtonFinishTransition, button, complete, PackSwitchFailed);
        }

        private static void ApplyInline(IntPtr scene, IntPtr packView)
        {
            IntPtr* args = stackalloc IntPtr[1];

            args[0] = packView;
            Invoke(GameSchema.SongSelectOnPackChanged, scene, args, "the song list could not be rebuilt");

            int sort = Memory.I32(scene + GameSchema.SongSelectSortOffset);
            args[0] = (IntPtr)(&sort);
            Invoke(GameSchema.SongSelectApplySort, scene, args, "the song list could not be sorted");

            ushort selected = Memory.U16(scene + GameSchema.SongSelectSongIdOffset);
            bool shadowed = Selection.ForcePictureReload(scene, selected);
#if DEBUG
            if (shadowed) Hooks.ApplyReloaded++;
#endif
            args[0] = (IntPtr)(&selected);
            Invoke(GameSchema.SongSelectSelectSong, scene, args, "the song could not be selected");
            if (shadowed) Selection.Unshadow(scene, selected);
        }

        private static void RefreshSongs(IntPtr scene)
        {
            if (GameSchema.SongSelectAllSongsOffset < 0 || GameSchema.SaveFillAllSongs == IntPtr.Zero) return;

            IntPtr list = Memory.Ptr(scene + GameSchema.SongSelectAllSongsOffset);
            if (!Memory.LooksLikeObject(list)) return;

            ClearList(list);

            IntPtr save = Selection.Save();
            if (!Memory.LooksLikeObject(save)) return;

            byte difficulty = (byte)FieldResolver.EnumValue("ChartDifficultyFlag", "Minimal");
            IntPtr* args = stackalloc IntPtr[2];
            args[0] = list;
            args[1] = (IntPtr)(&difficulty);
            Invoke(GameSchema.SaveFillAllSongs, save, args, "the song list could not be refilled");
        }

        internal static void ClearList(IntPtr list)
        {
            if (!Memory.LooksLikeObject(list)) return;
            IntPtr clear = MethodResolver.MethodOn(IL2CPP.il2cpp_object_get_class(list), "Clear", 0);
            if (clear == IntPtr.Zero) return;

            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(clear, list, null, ref raised);
            if (raised != IntPtr.Zero)
                Diagnostics.Error($"the list could not be cleared: {Raised.Text(raised)}");
        }

        internal static bool SelectedPack(out ushort packId)
        {
            packId = GameSchema.InvalidPackId;
            return Resolve() && CurrentPackId(out packId);
        }

        internal static bool SetSelectedPack(ushort packId)
        {
            if (!Resolve() || GameSchema.SaveWriteLastPack == IntPtr.Zero) return false;
            IntPtr save = Selection.Save();
            if (!Memory.LooksLikeObject(save)) return false;

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&packId);
            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(GameSchema.SaveWriteLastPack, save, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                HoldFailed(Raised.Text(raised));
                return false;
            }
            return true;
        }

        internal static void HoldFailed(string why) =>
            Diagnostics.Error("the category screen's position could not be held across its rebuild: " + why);

        private static bool CategoryOpen(IntPtr layer)
        {
            if (!Memory.LooksLikeObject(layer) ||
                GameSchema.InputManagerInstanceField == IntPtr.Zero ||
                GameSchema.InputManagerIsTop == IntPtr.Zero)
                return false;

            IntPtr manager = RuntimeOffsets.ReadStaticPtr(GameSchema.InputManagerInstanceField);
            if (!Memory.LooksLikeObject(manager)) return false;

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = layer;
            IntPtr raised = IntPtr.Zero;
            IntPtr result = IL2CPP.il2cpp_runtime_invoke(GameSchema.InputManagerIsTop, manager, (void**)args, ref raised);
            return raised == IntPtr.Zero && result != IntPtr.Zero && Memory.U8(result + RuntimeOffsets.BoxedData) != 0;
        }

        private static bool CurrentPackId(out ushort packId)
        {
            packId = GameSchema.InvalidPackId;
            IntPtr save = Selection.Save();
            if (save == IntPtr.Zero || GameSchema.SaveReadLastPack == IntPtr.Zero) return false;

            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = IL2CPP.il2cpp_runtime_invoke(GameSchema.SaveReadLastPack, save, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed)) return false;

            packId = Memory.U16(boxed + RuntimeOffsets.BoxedData);
            return true;
        }

        private static IntPtr PackFor(IntPtr layer, ushort packId)
        {
            if (!Memory.LooksLikeObject(layer) || GameSchema.PackSelectGetView == IntPtr.Zero) return IntPtr.Zero;

            ushort id = packId;
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&id);
            IntPtr raised = IntPtr.Zero;
            IntPtr pack = IL2CPP.il2cpp_runtime_invoke(GameSchema.PackSelectGetView, layer, (void**)args, ref raised);
            return raised == IntPtr.Zero ? pack : IntPtr.Zero;
        }

        private static void Invoke(IntPtr method, IntPtr instance, IntPtr* args, string what)
        {
            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised != IntPtr.Zero) Diagnostics.Error($"{what}: {Raised.Text(raised)}");
        }

        internal static void CaptureSelection(out ushort id, out string name)
        {
            id = 0;
            name = null;
            IntPtr scene = Scene();
            if (scene == IntPtr.Zero || !Resolve()) return;

            id = Memory.U16(scene + GameSchema.SongSelectSongIdOffset);
            if (SongCatalog.ById.TryGetValue(id, out ChartInfo info)) name = info.BaseName;
        }

        internal static void RestoreSelection(string name)
        {
            if (name == null) return;
            IntPtr scene = Scene();
            if (scene == IntPtr.Zero || !Resolve()) return;

            Memory.WriteU16(scene + GameSchema.SongSelectSongIdOffset,
                            SongCatalog.TryIdOf(name, out ushort id) ? id : GameSchema.InvalidSongId);
        }

        internal static IntPtr Scene()
        {
            IntPtr scene = Hooks.SongSelect;
            if (!JacketFactory.IsAlive(scene)) return IntPtr.Zero;

            if (_sceneClass == IntPtr.Zero) _sceneClass = FieldResolver.ClassPointer("SongSelectScene");
            return _sceneClass != IntPtr.Zero && Memory.Ptr(scene) == _sceneClass ? scene : IntPtr.Zero;
        }

        private static bool Resolve()
        {
            if (_resolved) return true;
            if (_missing) return false;

            GameSchema.EnsureInitialized();
            _packLayerField = FieldResolver.Field("SongSelectScene", "packSelectLayer");
            _packButtonField = FieldResolver.Field("SongSelectScene", "packSelectButtonContainer");
            _onPackSelectedField = FieldResolver.Field("PackSelectScene", "OnPackSelected");

            if (_packLayerField < 0 || GameSchema.SongSelectSongIdOffset < 0 ||
                GameSchema.SongSelectSortOffset < 0 ||
                GameSchema.SongSelectOnPackChanged == IntPtr.Zero ||
                GameSchema.SongSelectApplySort == IntPtr.Zero ||
                GameSchema.SongSelectSelectSong == IntPtr.Zero ||
                GameSchema.SaveReadLastPack == IntPtr.Zero)
            {
                _missing = true;
                Diagnostics.Error("the song select's refresh methods are not in this build; " +
                                  "a reloaded chart will not be redrawn until the scene is entered again");
                return false;
            }

            _resolved = true;
            return true;
        }
    }
}
