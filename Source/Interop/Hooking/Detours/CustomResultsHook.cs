using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InFalsusChartLoader
{
    internal static unsafe partial class Hooks
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte ReadResultFn(IntPtr results, IntPtr songInfo, byte difficulty,
                                           IntPtr result, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte ReadResultFullFn(IntPtr results, IntPtr songInfo, byte difficulty,
                                               IntPtr score, IntPtr shiny, IntPtr perfect, IntPtr far,
                                               IntPtr miss, IntPtr lamp, IntPtr rank, IntPtr clear,
                                               IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte HasAnyResultFn(IntPtr results, IntPtr songInfo, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int UpdateResultFn(IntPtr results, IntPtr songInfo, IntPtr newResult,
                                            IntPtr existingScore, IntPtr methodInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte UpdateEncounterFn(IntPtr results, IntPtr newResult, IntPtr methodInfo);

        private static NativeHook<ReadResultFn> _readResult;
        private static ReadResultFn _readResultTramp;
        private static NativeHook<ReadResultFullFn> _readResultFull;
        private static ReadResultFullFn _readResultFullTramp;
        private static NativeHook<HasAnyResultFn> _hasAnyResult;
        private static HasAnyResultFn _hasAnyResultTramp;
        private static NativeHook<UpdateResultFn> _updateResult;
        private static UpdateResultFn _updateResultTramp;
        private static NativeHook<UpdateEncounterFn> _updateEncounter;
        private static UpdateEncounterFn _updateEncounterTramp;

        private static int _noChange;

        private static bool InstallCustomResults()
        {
            try
            {
                GameSchema.EnsureInitialized();
                IntPtr klass = GameSchema.GameResultsClass;
                _noChange = GameSchema.UpdateResultNoChange;
                if (klass == IntPtr.Zero || _noChange < 0) return false;

                IntPtr readCode = GameSchema.CodeOf(CustomResults.MethodOn(klass, "TryGetResult", 3));
                IntPtr readFullCode = GameSchema.CodeOf(CustomResults.MethodOn(klass, "TryGetResult", 10));
                IntPtr updateCode = GameSchema.CodeOf(CustomResults.MethodOn(klass, "TryUpdate", 3));
                if (readCode == IntPtr.Zero || readFullCode == IntPtr.Zero || updateCode == IntPtr.Zero)
                    return false;

                bool ok = Attach(Hook.ResultRead, readCode,
                                 (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr, byte>)&ReadResultDetour,
                                 out _readResult, out _readResultTramp)
                        & Attach(Hook.ResultReadFull, readFullCode,
                                 (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, IntPtr, IntPtr, IntPtr,
                                     IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, byte>)&ReadResultFullDetour,
                                 out _readResultFull, out _readResultFullTramp)
                        & Attach(Hook.ResultUpdate, updateCode,
                                 (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, int>)&UpdateResultDetour,
                                 out _updateResult, out _updateResultTramp);

                IntPtr hasAnyCode = GameSchema.CodeOf(CustomResults.MethodOn(klass, "HasAnyResult", 1));
                if (hasAnyCode != IntPtr.Zero)
                    ok &= Attach(Hook.ResultHasAny, hasAnyCode,
                                 (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte>)&HasAnyResultDetour,
                                 out _hasAnyResult, out _hasAnyResultTramp);

                IntPtr encounterClass = FieldResolver.ClassPointer("EncounterResults");
                IntPtr encounterCode = GameSchema.CodeOf(CustomResults.MethodOn(encounterClass, "UpdateEncounterResult", 1));
                if (encounterCode == IntPtr.Zero) return false;

                return ok & Attach(Hook.EncounterResult, encounterCode,
                                   (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, byte>)&UpdateEncounterDetour,
                                   out _updateEncounter, out _updateEncounterTramp);
            }
            catch (Exception e)
            {
                Diagnostics.Warn("the custom result hooks could not be installed: " + Diagnostics.Describe(e));
                return false;
            }
        }

        private static void DetachCustomResults()
        {
            Detach(ref _updateEncounter, ref _updateEncounterTramp);
            Detach(ref _hasAnyResult, ref _hasAnyResultTramp);
            Detach(ref _updateResult, ref _updateResultTramp);
            Detach(ref _readResultFull, ref _readResultFullTramp);
            Detach(ref _readResult, ref _readResultTramp);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte ReadResultDetour(IntPtr results, IntPtr songInfo, byte difficulty,
                                             IntPtr result, IntPtr methodInfo)
        {
#if DEBUG
            CustomResults.Reads++;
#endif
            IntPtr table = results;
            if (!Faulted)
            {
                try
                {
                    if (CustomResults.IsOurs(songInfo))
                    {
                        if (!CustomResults.Ready) return 0;
#if DEBUG
                        CustomResults.Served++;
#endif
                        table = CustomResults.Table;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.ResultRead, e);
                }
            }

            return _readResultTramp(table, songInfo, difficulty, result, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte ReadResultFullDetour(IntPtr results, IntPtr songInfo, byte difficulty,
                                                 IntPtr score, IntPtr shiny, IntPtr perfect, IntPtr far,
                                                 IntPtr miss, IntPtr lamp, IntPtr rank, IntPtr clear,
                                                 IntPtr methodInfo)
        {
#if DEBUG
            CustomResults.Reads++;
#endif
            IntPtr table = results;
            if (!Faulted)
            {
                try
                {
                    if (CustomResults.IsOurs(songInfo))
                    {
                        if (!CustomResults.Ready) return 0;
#if DEBUG
                        CustomResults.Served++;
#endif
                        table = CustomResults.Table;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.ResultReadFull, e);
                }
            }

            return _readResultFullTramp(table, songInfo, difficulty, score, shiny, perfect, far, miss,
                                        lamp, rank, clear, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte HasAnyResultDetour(IntPtr results, IntPtr songInfo, IntPtr methodInfo)
        {
            IntPtr table = results;
            if (!Faulted)
            {
                try
                {
                    if (CustomResults.IsOurs(songInfo))
                    {
                        if (!CustomResults.Ready) return 0;
                        table = CustomResults.Table;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.ResultHasAny, e);
                }
            }

            return _hasAnyResultTramp(table, songInfo, methodInfo);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static int UpdateResultDetour(IntPtr results, IntPtr songInfo, IntPtr newResult,
                                              IntPtr existingScore, IntPtr methodInfo)
        {
#if DEBUG
            CustomResults.Updates++;
#endif
            bool ours = false;
            IntPtr table = results;
            if (!Faulted)
            {
                try
                {
                    if (CustomResults.IsOurs(songInfo))
                    {
                        if (!CustomResults.Ready) return _noChange;
                        ours = true;
                        table = CustomResults.Table;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.ResultUpdate, e);
                }
            }

            int outcome = _updateResultTramp(table, songInfo, newResult, existingScore, methodInfo);

            if (ours)
            {
#if DEBUG
                CustomResults.Merged++;
#endif
                CustomResults.Save();
            }

            return outcome;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static byte UpdateEncounterDetour(IntPtr results, IntPtr newResult, IntPtr methodInfo)
        {
#if DEBUG
            CustomResults.EncounterWrites++;
#endif
            if (!Faulted)
            {
                try
                {
                    if (Selection.TryReadSong(out IntPtr playing) && CustomResults.IsOurs(playing))
                    {
#if DEBUG
                        CustomResults.EncounterDropped++;
#endif
                        return 0;
                    }
                }
                catch (Exception e)
                {
                    Fault(Hook.EncounterResult, e);
                }
            }

            return _updateEncounterTramp(results, newResult, methodInfo);
        }
    }
}
