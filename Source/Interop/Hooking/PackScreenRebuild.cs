extern alias UnityEngineCore;

using System;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Rebuilds PackSelectScene from the live pack table using PackSelectScene.Awake.</summary>
    internal static unsafe class PackScreenRebuild
    {
        private static bool _resolved;
        private static bool _missing;

        private static int _sceneLayerField = Offsets.Unresolved;
        private static int _topScrollField = Offsets.Unresolved;
        private static int _bottomScrollField = Offsets.Unresolved;
        private static int _scrollViewField = Offsets.Unresolved;
        private static int _scrollContentField = Offsets.Unresolved;
        private static bool _scrollResolved;
        private static bool _scrollMissing;
        private static bool _snapWarned;

        internal const string RebuildFailed =
            "the category screen could not be rebuilt in this build; it will keep the packs it was built with";

        internal static void Prepare() => ResolveScroll();

        internal static bool Rebuild(IntPtr scene)
        {
            if (!Resolve() || !Memory.LooksLikeObject(scene)) return false;

            IntPtr layer = Memory.Ptr(scene + _sceneLayerField);
            if (!Memory.LooksLikeObject(layer))
            {
                Diagnostics.Error(RebuildFailed);
                return false;
            }

            int shown = Memory.I32(layer + GameSchema.PackSelectIndexOffset);
            ushort shownPack = PackIdAt(layer, shown);
            byte difficulty = Memory.U8(layer + GameSchema.PackSelectDiffOffset);

            ushort heldPack = 0;
            bool held = false;

            try
            {
                if (SongSelectRefresh.SelectedPack(out heldPack) &&
                    heldPack != shownPack &&
                    SongCatalog.LivePackExists(shownPack))
                    held = SongSelectRefresh.SetSelectedPack(shownPack);

                ClearOutlines(layer);
                SongSelectRefresh.ClearList(Memory.Ptr(layer + GameSchema.PackSelectViewsOffset));
                Memory.WriteI32(layer + GameSchema.PackSelectLastIndexOffset, 0);

                if (!Invoke(layer, GameSchema.PackSelectAwake, "the category screen could not be initialised"))
                    return false;

                if (held) held = !SongSelectRefresh.SetSelectedPack(heldPack);

                int target = PackIndex(layer, shownPack);
                if (target >= 0 && Memory.I32(layer + GameSchema.PackSelectIndexOffset) != target)
                    Invoke(layer, GameSchema.PackSelectSelectIndex, target);

                Invoke(layer, GameSchema.PackSelectApplyDifficulty, difficulty);
                return true;
            }
            catch (Exception e)
            {
                Diagnostics.Error(RebuildFailed + " " + Diagnostics.Describe(e));
                return false;
            }
            finally
            {
                if (held) SongSelectRefresh.SetSelectedPack(heldPack);
            }
        }

        private static void ClearOutlines(IntPtr layer)
        {
            IntPtr list = Memory.Ptr(layer + GameSchema.PackSelectOutlinesOffset);
            if (!Memory.LooksLikeObject(list)) return;

            if (Memory.TryList(list, out IntPtr items, out int count))
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr outline = Memory.Ptr(items + i * IntPtr.Size);
                    if (!Memory.LooksLikeObject(outline)) continue;

                    IntPtr go = InvokeNoArg(outline, "get_gameObject");
                    if (Memory.LooksLikeObject(go))
                        UnityEngineCore::UnityEngine.Object.Destroy(new UnityEngineCore::UnityEngine.Object(go));
                }
            }

            SongSelectRefresh.ClearList(list);
        }

        private static ushort PackIdAt(IntPtr layer, int index)
        {
            IntPtr view = ViewAt(layer, index);
            return Memory.LooksLikeObject(view) ? Memory.U16(view + GameSchema.PackViewPackInfoOffset) : GameSchema.InvalidPackId;
        }

        private static int PackIndex(IntPtr layer, ushort id)
        {
            IntPtr list = Memory.Ptr(layer + GameSchema.PackSelectViewsOffset);
            if (!Memory.TryList(list, out IntPtr items, out int count)) return -1;

            int packOff = GameSchema.PackViewPackInfoOffset;
            for (int i = 0; i < count; i++)
            {
                IntPtr view = Memory.Ptr(items + i * IntPtr.Size);
                if (Memory.LooksLikeObject(view) && Memory.U16(view + packOff) == id) return i;
            }
            return -1;
        }

        private static IntPtr ViewAt(IntPtr layer, int index)
        {
            if (index < 0) return IntPtr.Zero;
            IntPtr list = Memory.Ptr(layer + GameSchema.PackSelectViewsOffset);
            if (!Memory.TryList(list, out IntPtr items, out int count) || index >= count) return IntPtr.Zero;
            return Memory.Ptr(items + index * IntPtr.Size);
        }

        /// <summary>Snaps both pack scroll windows directly to their target offsets.</summary>
        internal static void SnapScrolls(IntPtr layer)
        {
            if (!ResolveScroll()) return;
            SnapScroll(Memory.Ptr(layer + _topScrollField));
            SnapScroll(Memory.Ptr(layer + _bottomScrollField));
        }

        private static void SnapScroll(IntPtr container)
        {
            if (!Memory.LooksLikeObject(container)) return;

            float target = Memory.F32(container + GameSchema.PackScrollTargetOffset);
            IntPtr view = Memory.Ptr(container + _scrollViewField);
            if (!Memory.LooksLikeObject(view)) return;

            IntPtr content = Memory.Ptr(view + _scrollContentField);
            if (!Memory.LooksLikeObject(content)) return;

            IntPtr raised = IntPtr.Zero;
            IntPtr boxed = IL2CPP.il2cpp_runtime_invoke(GameSchema.Constrained2DGetPosition, content, null, ref raised);
            if (raised != IntPtr.Zero || !Memory.LooksLikeObject(boxed))
            {
                SnapFailed("read");
                return;
            }

            float* position = stackalloc float[2];
            position[0] = Memory.F32(boxed + RuntimeOffsets.BoxedData);
            position[1] = target;

            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)position;

            raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(GameSchema.Constrained2DSetPosition, content, (void**)args, ref raised);
            if (raised != IntPtr.Zero)
            {
                SnapFailed("write");
                return;
            }

            Memory.WriteU8(container + GameSchema.PackScrollSettledOffset, 0);
        }

        private static void SnapFailed(string why)
        {
            if (_snapWarned) return;
            _snapWarned = true;
            SongSelectRefresh.HoldFailed(why);
        }

        private static bool Invoke(IntPtr instance, IntPtr method, string failure)
        {
            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            if (raised == IntPtr.Zero) return true;
            Diagnostics.Error(failure + ": " + Raised.Text(raised));
            return false;
        }

        private static void Invoke(IntPtr instance, IntPtr method, int value)
        {
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&value);
            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised != IntPtr.Zero) Diagnostics.Error(RebuildFailed + " " + Raised.Text(raised));
        }

        private static void Invoke(IntPtr instance, IntPtr method, byte value)
        {
            IntPtr* args = stackalloc IntPtr[1];
            args[0] = (IntPtr)(&value);
            IntPtr raised = IntPtr.Zero;
            IL2CPP.il2cpp_runtime_invoke(method, instance, (void**)args, ref raised);
            if (raised != IntPtr.Zero) Diagnostics.Error(RebuildFailed + " " + Raised.Text(raised));
        }

        private static IntPtr InvokeNoArg(IntPtr instance, string name)
        {
            IntPtr klass = IL2CPP.il2cpp_object_get_class(instance);
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr method = IL2CPP.il2cpp_class_get_method_from_name(klass, name, 0);
            if (method == IntPtr.Zero) return IntPtr.Zero;

            IntPtr raised = IntPtr.Zero;
            IntPtr result = IL2CPP.il2cpp_runtime_invoke(method, instance, null, ref raised);
            return raised == IntPtr.Zero ? result : IntPtr.Zero;
        }

        private static bool ResolveScroll()
        {
            if (_scrollResolved) return true;
            if (_scrollMissing) return false;

            GameSchema.EnsureInitialized();
            _topScrollField = FieldResolver.Field("PackSelectScene", "topScrollContainer");
            _bottomScrollField = FieldResolver.Field("PackSelectScene", "bottomScrollContainer");
            _scrollViewField = FieldResolver.Field("PackSelectScrollContainer", "scrollView");
            _scrollContentField = FieldResolver.Field("UIScrollListView", "contentContainer");

            if (_topScrollField < 0 || _bottomScrollField < 0 || _scrollViewField < 0 || _scrollContentField < 0 ||
                GameSchema.PackScrollTargetOffset < 0 || GameSchema.PackScrollSettledOffset < 0 ||
                GameSchema.Constrained2DGetPosition == IntPtr.Zero || GameSchema.Constrained2DSetPosition == IntPtr.Zero)
            {
                _scrollMissing = true;
                SnapFailed("scroll");
                return false;
            }

            _scrollResolved = true;
            return true;
        }

        private static bool Resolve()
        {
            if (_resolved) return true;
            if (_missing) return false;

            GameSchema.EnsureInitialized();
            _sceneLayerField = FieldResolver.Field("SongSelectScene", "packSelectLayer");

            if (_sceneLayerField < 0 || GameSchema.PackSelectAwake == IntPtr.Zero ||
                GameSchema.PackSelectIndexOffset < 0 || GameSchema.PackSelectLastIndexOffset < 0 ||
                GameSchema.PackSelectDiffOffset < 0 || GameSchema.PackSelectViewsOffset < 0 ||
                GameSchema.PackSelectOutlinesOffset < 0 || GameSchema.PackViewPackInfoOffset < 0 ||
                GameSchema.PackSelectSelectIndex == IntPtr.Zero || GameSchema.PackSelectApplyDifficulty == IntPtr.Zero)
            {
                _missing = true;
                Diagnostics.Error(RebuildFailed);
                return false;
            }

            _resolved = true;
            return true;
        }
    }
}
