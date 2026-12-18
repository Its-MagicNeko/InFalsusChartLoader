using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PackDifficultyFn(IntPtr self, byte difficulty, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte PackOwnedFn(IntPtr self, ushort packId, IntPtr methodInfo);

        private static NativeHook<PackDifficultyFn> _packDifficulty;
        private static PackDifficultyFn _packDifficultyTramp;
        private static NativeHook<PackOwnedFn> _packOwned;
        private static PackOwnedFn _packOwnedTramp;

        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void> _buildCard;
        private static IntPtr _buildCardInfo;
        private static int _packDataAccess = Offsets.Unresolved;

#if DEBUG
        internal static long PackDifficultyCalls, PackCardsRebuilt;
#endif

        private static bool InstallPackVisual()
        {
            GameSchema.EnsureInitialized();

            _packDataAccess = FieldResolver.Field("PackVisualMemberLarge", "dataAccess");

            IntPtr cardMethod = GameSchema.PackCardBind;
            if (cardMethod != IntPtr.Zero)
            {
                _buildCardInfo = cardMethod;
                _buildCard = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)GameSchema.CodeOf(cardMethod);
            }

            IntPtr target = GameSchema.CodeOf(GameSchema.PackLargeApplyDifficulty);
            if (target == IntPtr.Zero) return false;

            return Attach(Hook.PackVisual, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte, IntPtr, void>)&PackDifficultyDetour,
                          out _packDifficulty, out _packDifficultyTramp);
        }

        private static void DetachPackVisual()
        {
            Detach(ref _packDifficulty, ref _packDifficultyTramp);
            _buildCard = null;
            _buildCardInfo = IntPtr.Zero;
        }

        private static bool InstallPackOwned()
        {
            GameSchema.EnsureInitialized();
            IntPtr target = GameSchema.CodeOf(GameSchema.SavePackOwned);
            if (target == IntPtr.Zero) return false;

            return Attach(Hook.PackOwned, target,
                          (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ushort, IntPtr, byte>)&PackOwnedDetour,
                          out _packOwned, out _packOwnedTramp);
        }

        private static void DetachPackOwned() => Detach(ref _packOwned, ref _packOwnedTramp);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void PackDifficultyDetour(IntPtr self, byte difficulty, IntPtr methodInfo)
        {
#if DEBUG
            PackDifficultyCalls++;
#endif
            bool rebuild = false;
            if (!Faulted)
            {
                try
                {
                    Selection.ApplyingDifficulty(difficulty);
                    rebuild = CardsForAnotherDifficulty(self, difficulty);
                }
                catch (Exception e)
                {
                    Fault(Hook.PackVisual, e);
                }
            }

            _packDifficultyTramp(self, difficulty, methodInfo);

            if (rebuild && !Faulted)
            {
                try
                {
                    RebuildCards(self);
                }
                catch (Exception e)
                {
                    Fault(Hook.PackVisual, e);
                }
            }
        }

        private static bool CardsForAnotherDifficulty(IntPtr packVisual, byte difficulty)
        {
            int cardsField = GameSchema.PackLargeCardsOffset;
            int diffField = GameSchema.SongEntryDiffOffset;
            if (cardsField < 0 || diffField < 0) return false;

            if (!Memory.TryList(Memory.Ptr(packVisual + cardsField), out IntPtr items, out int count))
                return false;

            for (int i = 0; i < count; i++)
            {
                if (!Ours(items, i, out _, out IntPtr entry)) continue;
                if (Memory.U8(entry + diffField) != difficulty) return true;
            }
            return false;
        }

        private static void RebuildCards(IntPtr packVisual)
        {
            if (_buildCard == null || _packDataAccess < 0 || GameSchema.PackLargeCardsOffset < 0) return;

            IntPtr dataAccess = Memory.Ptr(packVisual + _packDataAccess);
            if (!Memory.LooksLikeObject(dataAccess)) return;

            if (!Memory.TryList(Memory.Ptr(packVisual + GameSchema.PackLargeCardsOffset), out IntPtr items, out int count))
                return;

            for (int i = 0; i < count; i++)
            {
                if (!Ours(items, i, out IntPtr card, out IntPtr entry)) continue;
                _buildCard(card, dataAccess, entry, _buildCardInfo);
#if DEBUG
                PackCardsRebuilt++;
#endif
            }
        }

        private static bool Ours(IntPtr items, int index, out IntPtr card, out IntPtr entry)
        {
            card = IntPtr.Zero;
            entry = IntPtr.Zero;

            int entryField = GameSchema.PackCardEntryOffset;
            int songField = GameSchema.SongEntrySongInfoOffset;
            if (entryField < 0 || songField < 0) return false;

            card = Memory.Ptr(items + index * IntPtr.Size);
            if (!Memory.LooksLikeObject(card)) return false;

            entry = Memory.Ptr(card + entryField);
            if (!Memory.LooksLikeObject(entry)) return false;

            return JacketCatalog.IsOurs(entry + songField);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte PackOwnedDetour(IntPtr self, ushort packId, IntPtr methodInfo)
        {
            if (!Faulted)
            {
                try
                {
                    if (SongCatalog.IsCustomPack(packId)) return 1;
                }
                catch (Exception e)
                {
                    Fault(Hook.PackOwned, e);
                }
            }

            return _packOwnedTramp(self, packId, methodInfo);
        }
    }
}
