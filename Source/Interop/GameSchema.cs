using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime;

namespace InFalsusChartLoader
{
    /// <summary>Structural IL2CPP resolver for game classes, fields, methods, and enums.</summary>
    internal static unsafe class GameSchema
    {
        private static IntPtr _dataAccess;
        private static IntPtr _songData;
        private static IntPtr _packData;
        private static IntPtr _songInfo;
        private static IntPtr _songChartInfo;
        private static IntPtr _packInfo;
        private static IntPtr _packId;
        private static IntPtr _songId;
        private static IntPtr _diffFlag;
        private static IntPtr _material;
        private static IntPtr _string;
        private static IntPtr _int32;
        private static IntPtr _int64;
        private static IntPtr _intPtr;
        private static IntPtr _single;
        private static IntPtr _double;
        private static IntPtr _bool;
        private static IntPtr _void;
        private static IntPtr _inputReceiver;
        private static IntPtr _constrained2D;
        private static IntPtr _songSelectScene;
        private static IntPtr _packSelectScene;
        private static IntPtr _packSelectButtonContainer;
        private static IntPtr _packSelectScrollContainer;
        private static IntPtr _packVisualMemberLarge;
        private static IntPtr _packVisualMemberSmall;
        private static IntPtr _packSongCardMember;
        private static IntPtr _gameScene;
        private static IntPtr _hubScene;
        private static IntPtr _coreScene;
        private static IntPtr _difficultyUnlockContainer;
        private static IntPtr _gameplayBackgrounds;
        private static IntPtr _addressableReleaser;
        private static IntPtr _atlasManager;
        private static IntPtr _atlasHandle;
        private static IntPtr _tweenInstance;
        private static IntPtr _sortType;
        private static IntPtr _bitArray;

        internal static ushort InvalidPackId { get; private set; }
        internal static ushort InvalidSongId { get; private set; }
        internal static int SongIdSize { get; private set; } = -1;

        internal static IntPtr DataAccessSongDataField { get; private set; }
        internal static IntPtr DataAccessPackDataField { get; private set; }
        internal static IntPtr DataAccessPackAssetsField { get; private set; }
        internal static IntPtr DataAccessDynamicStringsField { get; private set; }
        internal static IntPtr DataAccessBackgroundsField { get; private set; }

        internal static int SongDataNameIndexOffset { get; private set; } = -1;
        internal static int SongDataAvailabilityOffset { get; private set; } = -1;
#if DEBUG
        internal static int SongDataFilteredSongsOffset { get; private set; } = -1;
#endif
        internal static IntPtr SongDataMatByChart { get; private set; }
        internal static IntPtr SongDataMatBySong { get; private set; }
        internal static IntPtr SongDataTexByChart { get; private set; }
        internal static IntPtr SongDataTexBySong { get; private set; }
        internal static IntPtr TextureAssetRefClass { get; private set; }
        internal static IntPtr PackDataTryGetBySlug { get; private set; }
        internal static IntPtr GameplayBackgroundGet { get; private set; }
        internal static IntPtr ReleaserClass => _addressableReleaser;
        internal static IntPtr ReleaserLoadBlocking { get; private set; }
        internal static IntPtr ReleaserLoadReleasing { get; private set; }
        internal static IntPtr ReleaserRelease { get; private set; }
        internal static IntPtr AtlasBeginLoad { get; private set; }
        internal static IntPtr AtlasTryResolve { get; private set; }
        internal static IntPtr AtlasGetTexture { get; private set; }
        internal static IntPtr AtlasHandleCtor { get; private set; }
        internal static IntPtr AtlasHandleGetIndex { get; private set; }

        internal static IntPtr StreamingManagerClass { get; private set; }
        internal static IntPtr StreamingInstanceField { get; private set; }
        internal static int StreamingFilesOffset { get; private set; } = -1;
        internal static IntPtr StreamingGetId { get; private set; }
        internal static IntPtr StreamingGetLength { get; private set; }
        internal static IntPtr StreamingGetFileName { get; private set; }
        internal static IntPtr StreamingGetLengthFast { get; private set; }
        internal static IntPtr AsyncReaderClass { get; private set; }
        internal static IntPtr AsyncRecordClass { get; private set; }
        internal static IntPtr AsyncExecute { get; private set; }
        internal static IntPtr AsyncSet0Field { get; private set; }
        internal static IntPtr AsyncSet1Field { get; private set; }
        internal static IntPtr AsyncRecordsDictField { get; private set; }
        internal static int AsyncRecInfoOffset { get; private set; } = -1;
        internal static int AsyncRecHandleOffset { get; private set; } = -1;
        internal static int AsyncRecDoneOffset { get; private set; } = -1;
        internal static int AsyncRecStartTicksOffset { get; private set; } = -1;
        internal static int AsyncInfoOffsetField { get; private set; } = -1;
        internal static int AsyncInfoSizeBytesField { get; private set; } = -1;
        internal static int AsyncInfoBufferField { get; private set; } = -1;
        internal static int AsyncInfoBytesReadField { get; private set; } = -1;

        internal static IntPtr ChartNoteClass { get; private set; }
        internal static HashSet<int> ChartNoteSides { get; private set; } = new();
        internal static HashSet<uint> ChartNoteTypes { get; private set; } = new();
        internal static IntPtr ChartDecoderClass { get; private set; }
        internal static IntPtr ChartDecodeMethod { get; private set; }
        internal static IntPtr ChartEmptyMethod { get; private set; }
        internal static IntPtr ReadOnlySpanByteClass { get; private set; }
        internal static IntPtr ChartTupleClass { get; private set; }
        internal static int ChartTupleHeaderOffset { get; private set; } = -1;
        internal static int ChartHeaderBpmOffset { get; private set; } = -1;
        internal static int ChartHeaderBeatsOffset { get; private set; } = -1;
        internal static int ChartTupleNotesOffset { get; private set; } = -1;
        internal static int ChartTupleEventsOffset { get; private set; } = -1;
        internal static int ChartEventSize { get; private set; } = -1;
        internal static int ChartEventTimeMsOffset { get; private set; } = -1;
        internal static int ChartEventKindOffset { get; private set; } = -1;
        internal static int ChartEventMeasureKind { get; private set; } = -1;
        internal static int ChartEventBpmKind { get; private set; } = -1;
        internal static int ChartEventBpmOffset { get; private set; } = -1;
        internal static int ChartEventBeatsOffset { get; private set; } = -1;
        internal static IntPtr ChartResultClass { get; private set; }
        internal static int ChartResultTupleOffset { get; private set; } = -1;
        internal static int ChartResultSourceTextOffset { get; private set; } = -1;
        internal static IntPtr ChartLoaderClass { get; private set; }
        internal static IntPtr ChartLoadMethod { get; private set; }
        internal static int NoteSideOffset { get; private set; } = -1;
        internal static int NoteTypeOffset { get; private set; } = -1;
        internal static int NoteStartMsOffset { get; private set; } = -1;
        internal static int NoteEndMsOffset { get; private set; } = -1;

        internal static IntPtr SaveManagerClass { get; private set; }
        internal static IntPtr SaveInstanceField { get; private set; }
        internal static IntPtr SaveSerializerOptionsField { get; private set; }
        internal static int SaveContainerOffset { get; private set; } = -1;
        internal static IntPtr SaveContainerClass { get; private set; }
        internal static IntPtr SaveContainerCtor { get; private set; }
        internal static int SaveContainerDataOffset { get; private set; } = -1;
        internal static int SaveContainerBytesOffset { get; private set; } = -1;
        internal static int SaveContainerLenOffset { get; private set; } = -1;
        internal static IntPtr SaveContainerSave { get; private set; }
        internal static IntPtr SaveDataClass { get; private set; }
        internal static (IntPtr SaveClass, IntPtr MigrateFrom)[] SaveMigrationChain { get; private set; } =
            Array.Empty<(IntPtr, IntPtr)>();
        internal static IntPtr GeneralSaveStateClass { get; private set; }
        internal static IntPtr GameResultsClass { get; private set; }
        internal static IntPtr GameResultValueClass { get; private set; }
        internal static int UpdateResultNoChange { get; private set; } = -1;
        internal static byte DiffStateUnavailable { get; private set; }
        internal static byte DiffStateUnlocked { get; private set; }
        internal static bool DiffStatesResolved { get; private set; }
        internal static IntPtr SaveReadLastPack { get; private set; }
        internal static IntPtr SaveWriteLastPack { get; private set; }
        internal static IntPtr SaveReadPackSong { get; private set; }
        internal static IntPtr SaveWritePackSong { get; private set; }
        internal static IntPtr SavePackOwned { get; private set; }
        internal static IntPtr SaveRequest { get; private set; }
        internal static IntPtr SaveFillAllSongs { get; private set; }
        internal static IntPtr SaveFillUnlockedIds { get; private set; }
        internal static IntPtr SaveFillUnlockedSongs { get; private set; }
        internal static IntPtr SaveDifficultyState { get; private set; }
        internal static IntPtr SaveDifficultyLockReason { get; private set; }
        internal static IntPtr SaveGetSelectedDifficulty { get; private set; }

        internal static IntPtr GameSceneInstanceField { get; private set; }
        internal static IntPtr GameSceneEngineField { get; private set; }
        internal static IntPtr GameSceneStartChart { get; private set; }
        internal static IntPtr GameSceneOnDestroy { get; private set; }
        internal static IntPtr EngineClockMethod { get; private set; }
        internal static IntPtr MusicPauseMethod { get; private set; }
        internal static IntPtr MusicResumeMethod { get; private set; }
        internal static IntPtr UnlockSetupMethod { get; private set; }

        internal static IntPtr PackViewClass { get; private set; }
        internal static int PackViewPackInfoOffset { get; private set; } = -1;
        internal static IntPtr SongEntryClass { get; private set; }
        internal static int SongEntrySongInfoOffset { get; private set; } = -1;
        internal static int SongEntryDiffOffset { get; private set; } = -1;
        internal static IntPtr PayloadClass { get; private set; }
        internal static IntPtr SongSelectPayloadField { get; private set; }
        internal static int PayloadSongInfoOffset { get; private set; } = -1;
        internal static int PayloadDiffOffset { get; private set; } = -1;
        internal static int SongSelectAllSongsOffset { get; private set; } = -1;
        internal static int SongSelectSongIdOffset { get; private set; } = -1;
        internal static int SongSelectDiffOffset { get; private set; } = -1;
        internal static int SongSelectSortOffset { get; private set; } = -1;
        internal static IntPtr SongSelectStart { get; private set; }
        internal static IntPtr SongSelectOnPackChanged { get; private set; }
        internal static IntPtr SongSelectApplySort { get; private set; }
        internal static IntPtr SongSelectSelectSong { get; private set; }
        internal static IntPtr SongSelectApplySelection { get; private set; }
        internal static IntPtr SongSelectPlayGate { get; private set; }
        internal static IntPtr SongSelectDiffStateProvider { get; private set; }

        internal static IntPtr PackSelectAwake { get; private set; }
        internal static IntPtr PackSelectGetView { get; private set; }
        internal static IntPtr PackSelectSelectIndex { get; private set; }
        internal static IntPtr PackSelectApplyDifficulty { get; private set; }
        internal static int PackSelectViewsOffset { get; private set; } = -1;
        internal static int PackSelectOutlinesOffset { get; private set; } = -1;
        internal static int PackSelectIndexOffset { get; private set; } = -1;
        internal static int PackSelectLastIndexOffset { get; private set; } = -1;
        internal static int PackSelectDiffOffset { get; private set; } = -1;
        internal static int PackScrollActiveSmallsOffset { get; private set; } = -1;
        internal static int PackScrollTargetOffset { get; private set; } = -1;
        internal static int PackScrollSettledOffset { get; private set; } = -1;
        internal static IntPtr PackButtonFinishTransition { get; private set; }
#if DEBUG
        internal static int PackButtonCurrentPackOffset { get; private set; } = -1;
        internal static int PackButtonTargetPackOffset { get; private set; } = -1;
        internal static int PackButtonTransitionPackOffset { get; private set; } = -1;
        internal static int PackButtonBusyOffset { get; private set; } = -1;
        internal static int PackButtonLastSongOffset { get; private set; } = -1;
        internal static int Constrained2DCalcMaterialOffset { get; private set; } = -1;
#endif
        internal static IntPtr PackLargeApplyDifficulty { get; private set; }
        internal static int PackLargeCardsOffset { get; private set; } = -1;
        internal static IntPtr PackCardBind { get; private set; }
        internal static int PackCardEntryOffset { get; private set; } = -1;
        internal static IntPtr Constrained2DGetPosition { get; private set; }
        internal static IntPtr Constrained2DSetPosition { get; private set; }
        internal static IntPtr HubEnterMethod { get; private set; }
        internal static IntPtr InputManagerInstanceField { get; private set; }
        internal static IntPtr InputManagerIsTop { get; private set; }
        internal static IntPtr CoreSceneLoadMoveNext { get; private set; }
#if DEBUG
        internal static int CoroutineStateOffset { get; private set; } = -1;
        internal static int CoroutineCurrentOffset { get; private set; } = -1;
        internal static int CoroutineWaitBoolOffset { get; private set; } = -1;
#endif

        internal static IntPtr RraInstanceField { get; private set; }
        internal static int RraAnalogGlitchFieldOffset { get; private set; } = -1;
        internal static int AnalogGlitchPassEventOffset { get; private set; } = -1;
        internal static int AnalogGlitchPassFieldOffset { get; private set; } = -1;
        internal static IntPtr AnalogGlitchRecordRg { get; private set; }
        internal static IntPtr CmdDrawProcedural7 { get; private set; }
        internal static IntPtr ContextGetCameraData { get; private set; }
        internal static IntPtr ContextGetResourceData { get; private set; }
        internal static IntPtr CamDataIsPreviewCamera { get; private set; }
        internal static int CamDataCameraOffset { get; private set; } = -1;
        internal static int CamDataDescriptorOffset { get; private set; } = -1;
        internal static IntPtr CameraGetMain { get; private set; }
        internal static IntPtr ResourceIsBackBuffer { get; private set; }
        internal static IntPtr ResourceGetActiveColor { get; private set; }
        internal static IntPtr ResourceSetCameraColor { get; private set; }
        internal static IntPtr RtdSetDepthBits { get; private set; }
        internal static IntPtr UrpCreateRgTexture { get; private set; }
        internal static IntPtr BlitParamsCtor { get; private set; }
        internal static IntPtr RgAddBlitPass { get; private set; }
        internal static IntPtr BlitterGetMaterial { get; private set; }
        internal static IntPtr BlitterPassIndicesField { get; private set; }
        internal static int BlitterBilinearPassEnum { get; private set; } = -1;
        internal static IntPtr ObjectSetHideFlags { get; private set; }
        internal static int HideFlagsHideAndDontSave { get; private set; } = -1;
        internal static int RtdSize { get; private set; } = -1;
        internal static int TextureHandleSize { get; private set; } = -1;
        internal static int BlitParamsSize { get; private set; } = -1;
        internal static int TexDimTex2D { get; private set; } = -1;
        internal static int FilterBilinear { get; private set; } = -1;
        internal static int WrapClamp { get; private set; } = -1;

        private static bool _initialized;

        internal static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            ResolveKnownClasses();
            ResolveDataAccess();
            ResolveSongAndPackData();
            ResolveBackgroundsAndAtlas();
            ResolvePackAndSongSelect();
            ResolveHub();
            ResolveSave();
            ResolveGameplayAndAudio();
            ResolveChartSystem();
            ResolveConstrained2D();
            ResolveCoreSceneAndInput();
            ResolveShaderPipeline();
        }

        private static void ResolveKnownClasses()
        {
            _dataAccess = InteropTypeIndex.ResolveOptional("DataAccess");
            _songData = InteropTypeIndex.ResolveOptional("SongData");
            _packData = InteropTypeIndex.ResolveOptional("PackData");
            _songInfo = InteropTypeIndex.ResolveOptional("SongInfo");
            _songChartInfo = InteropTypeIndex.ResolveOptional("SongChartInfo");
            _packInfo = InteropTypeIndex.ResolveOptional("PackInfo");
            _packId = InteropTypeIndex.ResolveOptional("PackId");
            _songId = InteropTypeIndex.ResolveOptional("SongId");
            _diffFlag = InteropTypeIndex.ResolveOptional("ChartDifficultyFlag");
            _material = InteropTypeIndex.ResolveOptional("UnityEngine.Material");
            _string = InteropTypeIndex.ResolveOptional("System.String");
            _int32 = InteropTypeIndex.ResolveOptional("System.Int32");
            _int64 = InteropTypeIndex.ResolveOptional("System.Int64");
            _intPtr = InteropTypeIndex.ResolveOptional("System.IntPtr");
            _single = InteropTypeIndex.ResolveOptional("System.Single");
            _double = InteropTypeIndex.ResolveOptional("System.Double");
            _bool = InteropTypeIndex.ResolveOptional("System.Boolean");
            _void = InteropTypeIndex.ResolveOptional("System.Void");
            _inputReceiver = InteropTypeIndex.ResolveOptional("InputReceiver");
            _constrained2D = InteropTypeIndex.ResolveOptional("Constrained2D");
            _songSelectScene = InteropTypeIndex.ResolveOptional("SongSelectScene");
            _packSelectScene = InteropTypeIndex.ResolveOptional("PackSelectScene");
            _packSelectButtonContainer = InteropTypeIndex.ResolveOptional("PackSelectButtonContainer");
            _packSelectScrollContainer = InteropTypeIndex.ResolveOptional("PackSelectScrollContainer");
            _packVisualMemberLarge = InteropTypeIndex.ResolveOptional("PackVisualMemberLarge");
            _packVisualMemberSmall = InteropTypeIndex.ResolveOptional("PackVisualMemberSmall");
            _packSongCardMember = InteropTypeIndex.ResolveOptional("PackSongCardMember");
            _gameScene = InteropTypeIndex.ResolveOptional("GameScene");
            _hubScene = InteropTypeIndex.ResolveOptional("HubScene");
            _coreScene = InteropTypeIndex.ResolveOptional("CoreScene");
            _difficultyUnlockContainer = InteropTypeIndex.ResolveOptional("DifficultyUnlockContainer");
            _gameplayBackgrounds = InteropTypeIndex.ResolveOptional("GameplayBackgrounds");
            _addressableReleaser = InteropTypeIndex.ResolveOptional("AddressableHandleAutoReleaser");
            _atlasManager = InteropTypeIndex.ResolveOptional("AtlasManager");
            _atlasHandle = InteropTypeIndex.ResolveOptional("AtlasHandle");
            _tweenInstance = InteropTypeIndex.ResolveOptional("TweenInstanceUnsafe");
            _sortType = InteropTypeIndex.ResolveOptional("SongSelectSortType");
            _bitArray = InteropTypeIndex.ResolveOptional("System.Collections.BitArray");

            InvalidPackId = ReadStaticU16Getter(_packId, "get_Invalid");
            InvalidSongId = ReadStaticU16Getter(_songId, "get_Invalid");
            SongIdSize = RuntimeOffsets.ValueSize(_songId);
        }

        private static ushort ReadStaticU16Getter(IntPtr klass, string getterName)
        {
            IntPtr method = MethodResolver.MethodOn(klass, getterName, 0);
            IntPtr code = CodeOf(method);
            if (code == IntPtr.Zero) return 0;
            var fn = (delegate* unmanaged[Cdecl]<IntPtr, ushort>)code;
            return fn(method);
        }

        private static void ResolveDataAccess()
        {
            if (_dataAccess == IntPtr.Zero) return;
            IntPtr packAssets = InteropTypeIndex.ResolveOptional("PackSelectSceneAssets");
            IntPtr dynStrings = InteropTypeIndex.ResolveOptional("DynamicStringMapping");

            foreach (IntPtr f in FieldsOf(_dataAccess))
            {
                if (!IsStaticRuntimeField(f)) continue;
                IntPtr fc = FieldClass(f);
                if (fc == _songData) DataAccessSongDataField = f;
                else if (fc == _packData) DataAccessPackDataField = f;
                else if (fc == packAssets) DataAccessPackAssetsField = f;
                else if (fc == dynStrings) DataAccessDynamicStringsField = f;
                else if (fc == _gameplayBackgrounds) DataAccessBackgroundsField = f;
            }
        }

        private static void ResolveSongAndPackData()
        {
            if (_songData != IntPtr.Zero)
            {
#if DEBUG
                int allSongsOff = FieldResolver.FieldOn(_songData, "allSongInfo");
#endif
                foreach (IntPtr f in FieldsOf(_songData))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    if (fc == _bitArray)
                        SongDataAvailabilityOffset = RuntimeOffsets.FieldOffset(_songData, f);
                    else if (IsGenericTypeNamed(fc, "Dictionary`2") &&
                             TypeNameContains(IL2CPP.il2cpp_field_get_type(f), "String") &&
                             TypeNameContains(IL2CPP.il2cpp_field_get_type(f), "SongId"))
                        SongDataNameIndexOffset = RuntimeOffsets.FieldOffset(_songData, f);
#if DEBUG
                    else if (IL2CPP.il2cpp_class_get_rank(fc) == 1 &&
                             IL2CPP.il2cpp_class_get_element_class(fc) == _songInfo)
                    {
                        int off = RuntimeOffsets.FieldOffset(_songData, f);
                        if (off != allSongsOff) SongDataFilteredSongsOffset = off;
                    }
#endif
                }

                foreach (IntPtr m in MethodsOf(_songData))
                {
                    if (!IsInstanceMethod(m) || ParamCount(m) != 2) continue;
                    if (!ParamIsByRef(m, 0) || ParamClass(m, 1) != _bool) continue;

                    IntPtr p0 = ParamClass(m, 0);
                    string retName = TypeName(IL2CPP.il2cpp_method_get_return_type(m));
                    bool isMat = retName.Contains("AssetReferenceT") && retName.Contains("Material");
                    bool isTex = retName.Contains("AssetReferenceT") && retName.Contains("Texture2D");

                    if (p0 == _songChartInfo && isMat) SongDataMatByChart = m;
                    else if (p0 == _songInfo && isMat) SongDataMatBySong = m;
                    else if (p0 == _songChartInfo && isTex)
                    {
                        SongDataTexByChart = m;
                        TextureAssetRefClass = ReturnClass(m);
                    }
                    else if (p0 == _songInfo && isTex) SongDataTexBySong = m;
                }
            }

            if (_packData != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(_packData))
                {
                    if (!IsInstanceMethod(m) || !IsPublicMethod(m) || ParamCount(m) != 2) continue;
                    if (ReturnClass(m) == _bool &&
                        ParamClass(m, 0) == _string && ParamIsByRef(m, 0) &&
                        ParamClass(m, 1) == _packId && ParamIsByRef(m, 1))
                    {
                        PackDataTryGetBySlug = m;
                        break;
                    }
                }
            }
        }

        private static void ResolveBackgroundsAndAtlas()
        {
            if (_gameplayBackgrounds != IntPtr.Zero)
            {
                IntPtr bgEnum = InteropTypeIndex.ResolveOptional("GameplayBackground");
                foreach (IntPtr m in MethodsOf(_gameplayBackgrounds))
                {
                    if (!IsInstanceMethod(m) || ParamCount(m) != 1) continue;
                    if (ParamClass(m, 0) == bgEnum &&
                        TypeName(IL2CPP.il2cpp_method_get_return_type(m)).Contains("AssetReferenceT"))
                    {
                        GameplayBackgroundGet = m;
                        break;
                    }
                }
            }

            if (_addressableReleaser != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(_addressableReleaser))
                {
                    if (!IsPublicMethod(m)) continue;
                    int pc = ParamCount(m);
                    bool generic = IL2CPP.il2cpp_method_is_generic(m);

                    if (!IsInstanceMethod(m) && generic && pc == 2 && ReturnClass(m) != _void)
                        ReleaserLoadBlocking = m;
                    else if (!IsInstanceMethod(m) && generic && pc == 4 && ReturnClass(m) != _void &&
                             ParamClass(m, 3) == _bool)
                        ReleaserLoadReleasing = m;
                    else if (IsInstanceMethod(m) && !generic && pc == 0 && ReturnClass(m) == _void &&
                             !MethodName(m).Equals(".ctor", StringComparison.Ordinal))
                        ReleaserRelease = m;
                }
            }

            if (_atlasManager != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(_atlasManager))
                {
                    string name = MethodName(m);
                    int pc = ParamCount(m);
                    if (name == "BeginLoad" && pc == 1 && TypeName(IL2CPP.il2cpp_method_get_param(m, 0)).Contains("AssetReferenceT"))
                        AtlasBeginLoad = m;
                    else if (name == "TryResolve" && pc == 4 && TypeName(IL2CPP.il2cpp_method_get_param(m, 0)).Contains("AssetReferenceT"))
                        AtlasTryResolve = m;
                    else if (name == "GetTextureForHandle" && pc == 1)
                        AtlasGetTexture = m;
                }
            }

            if (_atlasHandle != IntPtr.Zero)
            {
                AtlasHandleGetIndex = MethodResolver.MethodOn(_atlasHandle, "get_AtlasIndex", 0);
                IntPtr atlasType = InteropTypeIndex.ResolveOptional("AtlasType");
                foreach (IntPtr m in MethodsOf(_atlasHandle))
                {
                    if (MethodName(m) == ".ctor" && ParamCount(m) == 2 && ParamClass(m, 1) == atlasType)
                    {
                        AtlasHandleCtor = m;
                        break;
                    }
                }
            }
        }

        private static void ResolvePackAndSongSelect()
        {
            if (_packSelectScene != IntPtr.Zero)
            {
                PackSelectAwake = MethodResolver.MethodOn(_packSelectScene, "Awake", 0);
                foreach (IntPtr m in MethodsOf(_packSelectScene))
                {
                    if (!IsInstanceMethod(m) || ParamCount(m) != 1) continue;
                    IntPtr p0 = ParamClass(m, 0);
                    if (IsPublicMethod(m) && p0 == _packId && ReturnClass(m) != _void)
                    {
                        PackSelectGetView = m;
                        PackViewClass = ReturnClass(m);
                    }
                    else if (IsPublicMethod(m) && p0 == _diffFlag && ReturnClass(m) == _void)
                    {
                        PackSelectApplyDifficulty = m;
                    }
                    else if (!IsPublicMethod(m) && p0 == _int32 && ReturnClass(m) == _void && PackSelectSelectIndex == IntPtr.Zero)
                    {
                        PackSelectSelectIndex = m;
                    }
                }

                IntPtr outlineClass = InteropTypeIndex.ResolveOptional("PackOutlineMember");
                int intIdx = 0;
                foreach (IntPtr f in FieldsOf(_packSelectScene))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    int off = RuntimeOffsets.FieldOffset(_packSelectScene, f);
                    if (fc == _diffFlag)
                        PackSelectDiffOffset = off;
                    else if (fc == _int32)
                    {
                        if (intIdx == 0) PackSelectIndexOffset = off;
                        else if (intIdx == 1) PackSelectLastIndexOffset = off;
                        intIdx++;
                    }
                    else if (PackViewClass != IntPtr.Zero && IsListOf(fc, PackViewClass))
                        PackSelectViewsOffset = off;
                    else if (outlineClass != IntPtr.Zero && IsListOf(fc, outlineClass))
                        PackSelectOutlinesOffset = off;
                }
            }

            if (PackViewClass != IntPtr.Zero)
            {
                foreach (IntPtr f in FieldsOf(PackViewClass))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    if (fc == _packInfo)
                        PackViewPackInfoOffset = RuntimeOffsets.FieldOffset(PackViewClass, f);
                    else if (IL2CPP.il2cpp_class_get_rank(fc) == 1)
                        SongEntryClass = IL2CPP.il2cpp_class_get_element_class(fc);
                }

                foreach (IntPtr m in MethodsOf(PackViewClass))
                {
                    if (MethodName(m) == ".ctor" && ParamCount(m) == 5 &&
                        ParamClass(m, 0) == _packInfo && ParamClass(m, 1) == _dataAccess)
                    {
                        SaveManagerClass = ParamClass(m, 2);
                        break;
                    }
                }
            }

            if (SongEntryClass != IntPtr.Zero)
            {
                foreach (IntPtr f in FieldsOf(SongEntryClass))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    if (fc == _songInfo)
                        SongEntrySongInfoOffset = RuntimeOffsets.FieldOffset(SongEntryClass, f);
                    else if (fc == _diffFlag)
                        SongEntryDiffOffset = RuntimeOffsets.FieldOffset(SongEntryClass, f);
                }
            }

            if (_songSelectScene != IntPtr.Zero)
            {
                SongSelectStart = MethodResolver.MethodOn(_songSelectScene, "Start", 0);

                foreach (IntPtr f in FieldsOf(_songSelectScene))
                {
                    if (IsStaticRuntimeField(f))
                    {
                        IntPtr fc = FieldClass(f);
                        if (IL2CPP.il2cpp_class_is_valuetype(fc))
                        {
                            SongSelectPayloadField = f;
                            PayloadClass = fc;
                        }
                        continue;
                    }
                    if (IsStaticField(f)) continue;

                    IntPtr c = FieldClass(f);
                    if (IsListOf(c, _songInfo))
                        SongSelectAllSongsOffset = RuntimeOffsets.FieldOffset(_songSelectScene, f);
                    else if (c == _songId)
                        SongSelectSongIdOffset = RuntimeOffsets.FieldOffset(_songSelectScene, f);
                    else if (c == _diffFlag)
                        SongSelectDiffOffset = RuntimeOffsets.FieldOffset(_songSelectScene, f);
                    else if (c == _sortType && SongSelectSortOffset < 0)
                        SongSelectSortOffset = RuntimeOffsets.FieldOffset(_songSelectScene, f);
                }

                foreach (IntPtr m in MethodsOf(_songSelectScene))
                {
                    if (!IsInstanceMethod(m)) continue;
                    int pc = ParamCount(m);
                    if (pc == 0 && IsPrivateMethod(m) && ReturnClass(m) == _bool)
                    {
                        SongSelectPlayGate = m;
                    }
                    else if (pc == 1 && ReturnClass(m) == _void)
                    {
                        IntPtr p0 = ParamClass(m, 0);
                        if (PackViewClass != IntPtr.Zero && p0 == PackViewClass)
                            SongSelectOnPackChanged = m;
                        else if (_sortType != IntPtr.Zero && p0 == _sortType)
                            SongSelectApplySort = m;
                        else if (p0 == _songId)
                            SongSelectSelectSong = m;
                    }
                    else if (pc == 2 && ParamClass(m, 0) == _songInfo && ParamIsByRef(m, 0) &&
                             ParamClass(m, 1) == _diffFlag && ReturnClass(m) != _void)
                    {
                        SongSelectDiffStateProvider = m;
                    }
                    else if (pc == 3 && ReturnClass(m) == _bool &&
                             ParamClass(m, 0) == _songId && ParamClass(m, 1) == _diffFlag)
                    {
                        SongSelectApplySelection = m;
                    }
                }
            }

            if (PayloadClass != IntPtr.Zero)
            {
                foreach (IntPtr f in FieldsOf(PayloadClass))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    if (fc == _songInfo) PayloadSongInfoOffset = RuntimeOffsets.FieldOffset(PayloadClass, f);
                    else if (fc == _diffFlag) PayloadDiffOffset = RuntimeOffsets.FieldOffset(PayloadClass, f);
                }
            }

            if (_packSelectScrollContainer != IntPtr.Zero)
            {
                int initialOffset = FieldResolver.FieldOn(_packSelectScrollContainer, "initialPooledPacks");
                foreach (IntPtr f in FieldsOf(_packSelectScrollContainer))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    int off = RuntimeOffsets.FieldOffset(_packSelectScrollContainer, f);
                    if (fc == _single) PackScrollTargetOffset = off;
                    else if (fc == _bool) PackScrollSettledOffset = off;
                    else if (_packVisualMemberSmall != IntPtr.Zero && IsListOf(fc, _packVisualMemberSmall) && off != initialOffset)
                        PackScrollActiveSmallsOffset = off;
                }
            }

            if (_packSelectButtonContainer != IntPtr.Zero)
            {
#if DEBUG
                int packCount = 0;
                foreach (IntPtr f in FieldsOf(_packSelectButtonContainer))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    int off = RuntimeOffsets.FieldOffset(_packSelectButtonContainer, f);
                    if (fc == _packId)
                    {
                        if (packCount == 0) PackButtonCurrentPackOffset = off;
                        else if (packCount == 1) PackButtonTargetPackOffset = off;
                        else if (packCount == 2) PackButtonTransitionPackOffset = off;
                        packCount++;
                    }
                    else if (fc == _bool) PackButtonBusyOffset = off;
                    else if (fc == _songId) PackButtonLastSongOffset = off;
                }
#endif
                foreach (IntPtr m in MethodsOf(_packSelectButtonContainer))
                {
                    if (IsInstanceMethod(m) && ParamCount(m) == 1 &&
                        ParamClass(m, 0) == _tweenInstance && ReturnClass(m) == _void)
                    {
                        PackButtonFinishTransition = m;
                        break;
                    }
                }
            }

            if (_packVisualMemberLarge != IntPtr.Zero)
            {
                foreach (IntPtr f in FieldsOf(_packVisualMemberLarge))
                {
                    if (!IsStaticField(f) && IsListOf(FieldClass(f), _packSongCardMember))
                    {
                        PackLargeCardsOffset = RuntimeOffsets.FieldOffset(_packVisualMemberLarge, f);
                        break;
                    }
                }

                foreach (IntPtr m in MethodsOf(_packVisualMemberLarge))
                {
                    if (IsInstanceMethod(m) && IsPublicMethod(m) && ReturnClass(m) == _void &&
                        ParamCount(m) == 1 && ParamClass(m, 0) == _diffFlag)
                    {
                        PackLargeApplyDifficulty = m;
                        break;
                    }
                }
            }

            if (_packSongCardMember != IntPtr.Zero && SongEntryClass != IntPtr.Zero)
            {
                foreach (IntPtr f in FieldsOf(_packSongCardMember))
                {
                    if (!IsStaticField(f) && FieldClass(f) == SongEntryClass)
                    {
                        PackCardEntryOffset = RuntimeOffsets.FieldOffset(_packSongCardMember, f);
                        break;
                    }
                }

                IntPtr matBySongCode = CodeOf(SongDataMatBySong);
                foreach (IntPtr m in MethodsOf(_packSongCardMember))
                {
                    if (!IsInstanceMethod(m) || ParamCount(m) != 2) continue;
                    if (ParamClass(m, 0) != _dataAccess || ParamClass(m, 1) != SongEntryClass) continue;
                    if (PeCalls.Calls(CodeOf(m), matBySongCode))
                    {
                        PackCardBind = m;
                        break;
                    }
                }
            }
        }

        private static void ResolveHub()
        {
            if (_hubScene == IntPtr.Zero || SongDataMatBySong == IntPtr.Zero) return;
            IntPtr matBySongCode = CodeOf(SongDataMatBySong);

            foreach (IntPtr m in MethodsOf(_hubScene))
            {
                if (!IsInstanceMethod(m) || ParamCount(m) != 0 || ReturnClass(m) != _void) continue;
                if (PeCalls.Calls(CodeOf(m), matBySongCode))
                {
                    HubEnterMethod = m;
                    break;
                }
            }
        }

        private static void ResolveSave()
        {
            if (SaveManagerClass == IntPtr.Zero) return;

            IntPtr memPackOpts = InteropTypeIndex.ResolveOptional("MemoryPackSerializerOptions");
            foreach (IntPtr f in FieldsOf(SaveManagerClass))
            {
                IntPtr fc = FieldClass(f);
                if (IsStaticRuntimeField(f))
                {
                    if (fc == SaveManagerClass) SaveInstanceField = f;
                    else if (fc == memPackOpts) SaveSerializerOptionsField = f;
                    continue;
                }
                if (IsStaticField(f)) continue;

                IntPtr dataField = FirstInstanceField(fc);
                if (dataField == IntPtr.Zero) continue;
                IntPtr dataClass = FieldClass(dataField);
                if (dataClass == IntPtr.Zero) continue;
                if (FieldResolver.FieldOn(dataClass, "GameResults") >= 0 &&
                    FieldResolver.FieldOn(dataClass, "GeneralSaveState") >= 0)
                {
                    SaveContainerOffset = RuntimeOffsets.FieldOffset(SaveManagerClass, f);
                    SaveContainerClass = fc;
                    SaveContainerDataOffset = RuntimeOffsets.FieldOffset(fc, dataField);
                    SaveDataClass = dataClass;
                    break;
                }
            }

            if (SaveContainerClass != IntPtr.Zero)
            {
                IntPtr byteClass = InteropTypeIndex.ResolveOptional("System.Byte");
                foreach (IntPtr f in FieldsOf(SaveContainerClass))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    int off = RuntimeOffsets.FieldOffset(SaveContainerClass, f);
                    if (IL2CPP.il2cpp_class_get_rank(fc) == 1 &&
                        IL2CPP.il2cpp_class_get_element_class(fc) == byteClass)
                        SaveContainerBytesOffset = off;
                    else if (fc == _int32)
                        SaveContainerLenOffset = off;
                }

                foreach (IntPtr m in MethodsOf(SaveContainerClass))
                {
                    if (!IsInstanceMethod(m)) continue;
                    int pc = ParamCount(m);
                    string name = MethodName(m);
                    if (name == ".ctor" && pc == 7)
                        SaveContainerCtor = m;
                    else if (IsPublicMethod(m) && pc == 0 && ReturnClass(m) == _void && name != ".ctor")
                        SaveContainerSave = m;
                }
            }

            if (SaveDataClass != IntPtr.Zero)
            {
                IntPtr grField = IL2CPP.il2cpp_class_get_field_from_name(SaveDataClass, "GameResults");
                IntPtr gsField = IL2CPP.il2cpp_class_get_field_from_name(SaveDataClass, "GeneralSaveState");
                if (grField != IntPtr.Zero) GameResultsClass = FieldClass(grField);
                if (gsField != IntPtr.Zero) GeneralSaveStateClass = FieldClass(gsField);

                var chain = new List<(IntPtr, IntPtr)>();
                IntPtr cur = SaveDataClass;
                while (cur != IntPtr.Zero)
                {
                    IntPtr migrate = MethodResolver.MethodOn(cur, "MigrateFrom", 1);
                    chain.Add((cur, migrate));
                    cur = migrate != IntPtr.Zero ? ParamClass(migrate, 0) : IntPtr.Zero;
                }
                SaveMigrationChain = chain.ToArray();
            }

            if (GameResultsClass != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(GameResultsClass))
                {
                    if (MethodName(m) == "TryGetResult" && ParamCount(m) == 3 && ParamIsByRef(m, 2))
                    {
                        GameResultValueClass = ParamClass(m, 2);
                        break;
                    }
                }

                foreach (IntPtr nested in NestedTypesOf(GameResultsClass))
                {
                    if (!IL2CPP.il2cpp_class_is_enum(nested)) continue;
                    int v = RuntimeOffsets.EnumValue(nested, "NoChange");
                    if (v >= 0)
                    {
                        UpdateResultNoChange = v;
                        break;
                    }
                }
            }

            IntPtr diffStateClass = SongSelectDiffStateProvider != IntPtr.Zero
                ? ReturnClass(SongSelectDiffStateProvider)
                : IntPtr.Zero;
            if (diffStateClass != IntPtr.Zero && IL2CPP.il2cpp_class_is_enum(diffStateClass))
            {
                List<int> vals = ReadEnumIntValues(diffStateClass);
                if (vals.Count >= 2)
                {
                    vals.Sort();
                    DiffStateUnavailable = (byte)vals[0];
                    DiffStateUnlocked = (byte)vals[vals.Count - 1];
                    DiffStatesResolved = true;
                }
            }

            IntPtr hubCode = CodeOf(HubEnterMethod);
            foreach (IntPtr m in MethodsOf(SaveManagerClass))
            {
                if (!IsInstanceMethod(m) || !IsPublicMethod(m)) continue;
                int pc = ParamCount(m);
                IntPtr ret = ReturnClass(m);

                if (pc == 0)
                {
                    if (ret == _packId) SaveReadLastPack = m;
                    else if (ret == _diffFlag && hubCode != IntPtr.Zero && PeCalls.Calls(hubCode, CodeOf(m)))
                        SaveGetSelectedDifficulty = m;
                }
                else if (pc == 1)
                {
                    IntPtr p0 = ParamClass(m, 0);
                    if (ret == _void && p0 == _packId) SaveWriteLastPack = m;
                    else if (ret == _bool && p0 == _packId) SavePackOwned = m;
                    else if (ret == _songId && p0 == _packId) SaveReadPackSong = m;
                    else if (ret == _void && IsGenericTypeNamed(p0, "Action`1"))
                        SaveRequest = m;
                }
                else if (pc == 2)
                {
                    IntPtr p0 = ParamClass(m, 0);
                    IntPtr p1 = ParamClass(m, 1);
                    if (ret == _void && p0 == _packId && p1 == _songId && !ParamIsByRef(m, 1))
                        SaveWritePackSong = m;
                    else if (ret == _void && IsListOf(p0, _songInfo) && p1 == _diffFlag)
                        SaveFillAllSongs = m;
                }
                else if (pc == 4 && diffStateClass != IntPtr.Zero &&
                         ParamClass(m, 0) == _dataAccess && ParamClass(m, 1) == _songInfo &&
                         ParamClass(m, 2) == _diffFlag)
                {
                    if (ret == diffStateClass) SaveDifficultyState = m;
                    else if (ret != IntPtr.Zero && IL2CPP.il2cpp_class_is_enum(ret)) SaveDifficultyLockReason = m;
                }
            }

            IntPtr diffStateCode = CodeOf(SaveDifficultyState);
            if (diffStateCode != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(SaveManagerClass))
                {
                    if (!IsInstanceMethod(m) || !IsPublicMethod(m) || ReturnClass(m) != _void || ParamCount(m) != 1)
                        continue;
                    if (!PeCalls.Calls(CodeOf(m), diffStateCode)) continue;

                    IntPtr p0 = ParamClass(m, 0);
                    if (IsListOf(p0, _songInfo))
                        SaveFillUnlockedSongs = m;
                    else if (TypeNameContains(IL2CPP.il2cpp_method_get_param(m, 0), "SongId"))
                        SaveFillUnlockedIds = m;
                }
            }
        }

        private static void ResolveGameplayAndAudio()
        {
            if (_gameScene != IntPtr.Zero)
            {
                GameSceneOnDestroy = MethodResolver.MethodOn(_gameScene, "OnDestroy", 0);

                foreach (IntPtr f in FieldsOf(_gameScene))
                {
                    IntPtr fc = FieldClass(f);
                    if (IsStaticRuntimeField(f))
                    {
                        if (fc == _gameScene) GameSceneInstanceField = f;
                        else if (fc != PayloadClass && !IL2CPP.il2cpp_class_is_valuetype(fc))
                        {
                            IntPtr clock = FindUniqueMethod(fc, isPublic: true, paramCount: 0, returnClass: _double);
                            if (clock != IntPtr.Zero)
                            {
                                GameSceneEngineField = f;
                                EngineClockMethod = clock;
                            }
                        }
                        continue;
                    }
                    if (IsStaticField(f)) continue;

                    if (MusicResumeMethod == IntPtr.Zero && !IL2CPP.il2cpp_class_is_valuetype(fc))
                    {
                        IntPtr resume = FindMethod(fc, isPublic: true, returnClass: _void, _single, _double);
                        if (resume != IntPtr.Zero)
                        {
                            MusicResumeMethod = resume;
                            var timeGetters = new List<IntPtr>();
                            var doubleSetters = new List<IntPtr>();
                            foreach (IntPtr m in MethodsOf(fc))
                            {
                                if (!IsInstanceMethod(m) || !IsPublicMethod(m)) continue;
                                int pc = ParamCount(m);
                                if (pc == 0 && ReturnClass(m) == _double)
                                    timeGetters.Add(CodeOf(m));
                                else if (pc == 1 && ParamClass(m, 0) == _double && ReturnClass(m) == _void)
                                    doubleSetters.Add(m);
                            }

                            foreach (IntPtr gsm in MethodsOf(_gameScene))
                            {
                                if (!IsInstanceMethod(gsm) || ParamCount(gsm) != 0 || ReturnClass(gsm) != _void) continue;
                                IntPtr gsmCode = CodeOf(gsm);
                                if (gsmCode == IntPtr.Zero) continue;

                                bool callsGetter = false;
                                foreach (IntPtr g in timeGetters)
                                {
                                    if (PeCalls.Calls(gsmCode, g)) { callsGetter = true; break; }
                                }
                                if (!callsGetter) continue;

                                foreach (IntPtr cand in doubleSetters)
                                {
                                    if (PeCalls.Calls(gsmCode, CodeOf(cand)))
                                    {
                                        MusicPauseMethod = gsm;
                                        break;
                                    }
                                }
                                if (MusicPauseMethod != IntPtr.Zero) break;
                            }
                        }
                    }
                }

                IntPtr ienum = InteropTypeIndex.ResolveOptional("System.Collections.IEnumerator");
                foreach (IntPtr m in MethodsOf(_gameScene))
                {
                    if (IsInstanceMethod(m) && IsPrivateMethod(m) && ParamCount(m) == 0 && ReturnClass(m) == ienum)
                    {
                        GameSceneStartChart = m;
                        break;
                    }
                }
            }

            if (_difficultyUnlockContainer != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(_difficultyUnlockContainer))
                {
                    if (IsInstanceMethod(m) && ParamCount(m) == 2 &&
                        ParamIsByRef(m, 0) && ParamIsByRef(m, 1) &&
                        ParamClass(m, 0) == ParamClass(m, 1) && ReturnClass(m) == _void)
                    {
                        UnlockSetupMethod = m;
                        break;
                    }
                }
            }

            IntPtr asyncInfoClass = InteropTypeIndex.ResolveOptional("FMOD.ASYNCREADINFO");
            if (asyncInfoClass != IntPtr.Zero)
            {
                AsyncInfoOffsetField = FieldResolver.FieldOn(asyncInfoClass, "offset");
                AsyncInfoSizeBytesField = FieldResolver.FieldOn(asyncInfoClass, "sizebytes");
                AsyncInfoBufferField = FieldResolver.FieldOn(asyncInfoClass, "buffer");
                AsyncInfoBytesReadField = FieldResolver.FieldOn(asyncInfoClass, "bytesread");
            }

            IntPtr fileInfoClass = InteropTypeIndex.ResolveOptional("System.IO.FileInfo");
            foreach (IntPtr c in InteropTypeIndex.AllClasses)
            {
                if (StreamingManagerClass == IntPtr.Zero)
                {
                    IntPtr getId = IntPtr.Zero;
                    IntPtr getLen = IntPtr.Zero;
                    foreach (IntPtr m in MethodsOf(c))
                    {
                        if (!IsInstanceMethod(m) || !IsPublicMethod(m) || ParamCount(m) != 2) continue;
                        if (ReturnClass(m) != _bool || ParamClass(m, 1) != _int32 || !ParamIsByRef(m, 1)) continue;
                        IntPtr p0 = ParamClass(m, 0);
                        if (p0 == _string && !ParamIsByRef(m, 0)) getId = m;
                        else if (p0 == _int32 && !ParamIsByRef(m, 0)) getLen = m;
                    }

                    if (getId != IntPtr.Zero && getLen != IntPtr.Zero)
                    {
                        StreamingManagerClass = c;
                        StreamingGetId = getId;
                        StreamingGetLength = getLen;
                        foreach (IntPtr m in MethodsOf(c))
                        {
                            if (!IsInstanceMethod(m) || !IsPublicMethod(m) || ParamCount(m) != 1) continue;
                            if (ParamClass(m, 0) != _int32 || ParamIsByRef(m, 0)) continue;
                            IntPtr ret = ReturnClass(m);
                            if (ret == _string) StreamingGetFileName = m;
                            else if (ret == _int32) StreamingGetLengthFast = m;
                        }
                        foreach (IntPtr f in FieldsOf(c))
                        {
                            IntPtr fc = FieldClass(f);
                            if (IsStaticRuntimeField(f) && fc == c)
                                StreamingInstanceField = f;
                            else if (!IsStaticField(f) && fileInfoClass != IntPtr.Zero &&
                                     IL2CPP.il2cpp_class_get_rank(fc) == 1 &&
                                     IL2CPP.il2cpp_class_get_element_class(fc) == fileInfoClass)
                                StreamingFilesOffset = RuntimeOffsets.FieldOffset(c, f);
                        }
                    }
                }

                if (AsyncReaderClass == IntPtr.Zero)
                {
                    IntPtr set0 = IntPtr.Zero;
                    IntPtr set1 = IntPtr.Zero;
                    IntPtr dictField = IntPtr.Zero;
                    foreach (IntPtr f in FieldsOf(c))
                    {
                        if (!IsStaticRuntimeField(f)) continue;
                        IntPtr fc = FieldClass(f);
                        if (IsGenericTypeNamed(fc, "HashSet`1") &&
                            TypeNameContains(IL2CPP.il2cpp_field_get_type(f), "IntPtr"))
                        {
                            if (set0 == IntPtr.Zero) set0 = f;
                            else if (set1 == IntPtr.Zero) set1 = f;
                        }
                        else if (IsGenericTypeNamed(fc, "Dictionary`2") &&
                                 TypeNameContains(IL2CPP.il2cpp_field_get_type(f), "IntPtr"))
                        {
                            dictField = f;
                        }
                    }

                    if (set0 != IntPtr.Zero && set1 != IntPtr.Zero && dictField != IntPtr.Zero)
                    {
                        foreach (IntPtr m in MethodsOf(c))
                        {
                            if (IsInstanceMethod(m) || ParamCount(m) != 1 || ReturnClass(m) != _void) continue;
                            IntPtr rec = ParamClass(m, 0);
                            if (rec == IntPtr.Zero || !IL2CPP.il2cpp_class_is_valuetype(rec)) continue;
                            if (TryResolveAsyncRecord(rec))
                            {
                                AsyncReaderClass = c;
                                AsyncRecordClass = rec;
                                AsyncExecute = m;
                                AsyncSet0Field = set0;
                                AsyncSet1Field = set1;
                                AsyncRecordsDictField = dictField;
                                break;
                            }
                        }
                    }
                }

                if (StreamingManagerClass != IntPtr.Zero && AsyncReaderClass != IntPtr.Zero) break;
            }
        }

        private static bool TryResolveAsyncRecord(IntPtr recClass)
        {
            int ptrs = 0;
            int info = -1, handle = -1, done = -1, ticks = -1;
            foreach (IntPtr f in FieldsOf(recClass))
            {
                if (IsStaticField(f)) continue;
                IntPtr fc = FieldClass(f);
                int off = RuntimeOffsets.FieldOffset(recClass, f);
                if (fc == _intPtr)
                {
                    if (ptrs == 0) info = off;
                    else if (ptrs == 1) handle = off;
                    else if (ptrs == 2) done = off;
                    ptrs++;
                }
                else if (fc == _int64)
                {
                    ticks = off;
                }
            }

            if (ptrs != 3 || ticks < 0) return false;
            AsyncRecInfoOffset = info;
            AsyncRecHandleOffset = handle;
            AsyncRecDoneOffset = done;
            AsyncRecStartTicksOffset = ticks;
            return true;
        }

        private static void ResolveChartSystem()
        {
            foreach (IntPtr c in InteropTypeIndex.AllClasses)
            {
                if (!IL2CPP.il2cpp_class_is_valuetype(c)) continue;
                foreach (IntPtr m in MethodsOf(c))
                {
                    if (MethodName(m) != ".ctor" || ParamCount(m) != 10) continue;
                    if (IL2CPP.il2cpp_method_get_param_name_(m, 4) != "judgementTimestampStart") continue;

                    ChartNoteClass = c;
                    IntPtr sideClass = ParamClass(m, 2);
                    IntPtr typeClass = ParamClass(m, 3);
                    foreach (int v in ReadEnumIntValues(sideClass))
                        if (v != 0) ChartNoteSides.Add(v);
                    foreach (int v in ReadEnumIntValues(typeClass))
                        if (v != 0) ChartNoteTypes.Add((uint)v);

                    int intIdx = 0;
                    foreach (IntPtr f in FieldsOf(c))
                    {
                        if (IsStaticField(f)) continue;
                        IntPtr fc = FieldClass(f);
                        int off = RuntimeOffsets.FieldOffset(c, f);
                        if (fc == sideClass) NoteSideOffset = off;
                        else if (fc == typeClass) NoteTypeOffset = off;
                        else if (fc == _int32)
                        {
                            if (intIdx == 0) NoteStartMsOffset = off;
                            else if (intIdx == 1) NoteEndMsOffset = off;
                            intIdx++;
                        }
                    }
                    break;
                }
                if (ChartNoteClass != IntPtr.Zero) break;
            }

            if (ChartNoteClass == IntPtr.Zero) return;

            foreach (IntPtr c in InteropTypeIndex.AllClasses)
            {
                foreach (IntPtr m in MethodsOf(c))
                {
                    if (IsInstanceMethod(m) || ParamCount(m) != 2) continue;
                    IntPtr p0 = ParamClass(m, 0);
                    if (ParamClass(m, 1) != _string) continue;
                    if (!IsGenericTypeNamed(p0, "ReadOnlySpan`1") ||
                        !TypeNameContains(IL2CPP.il2cpp_method_get_param(m, 0), "Byte")) continue;

                    IntPtr ret = ReturnClass(m);
                    int notesOff = FindListFieldOffset(ret, ChartNoteClass);
                    if (notesOff < 0) continue;

                    ChartDecoderClass = c;
                    ChartDecodeMethod = m;
                    ReadOnlySpanByteClass = p0;
                    ChartTupleClass = ret;
                    ChartTupleNotesOffset = notesOff;

                    foreach (IntPtr m2 in MethodsOf(c))
                    {
                        if (!IsInstanceMethod(m2) && ParamCount(m2) == 0 && ReturnClass(m2) == ChartTupleClass)
                        {
                            ChartEmptyMethod = m2;
                            break;
                        }
                    }
                    break;
                }
                if (ChartDecoderClass != IntPtr.Zero) break;
            }

            if (ChartTupleClass == IntPtr.Zero) return;

            ResolveChartTimingFields();

            foreach (IntPtr c in InteropTypeIndex.AllClasses)
            {
                if (!IL2CPP.il2cpp_class_is_valuetype(c)) continue;
                int tupleOff = -1;
                int strOff = -1;
                foreach (IntPtr f in FieldsOf(c))
                {
                    if (IsStaticField(f)) continue;
                    IntPtr fc = FieldClass(f);
                    if (fc == ChartTupleClass) tupleOff = RuntimeOffsets.FieldOffset(c, f);
                    else if (fc == _string) strOff = RuntimeOffsets.FieldOffset(c, f);
                }
                if (tupleOff >= 0 && strOff >= 0)
                {
                    ChartResultClass = c;
                    ChartResultTupleOffset = tupleOff;
                    ChartResultSourceTextOffset = strOff;
                    break;
                }
            }

            if (ChartResultClass == IntPtr.Zero) return;

            foreach (IntPtr c in InteropTypeIndex.AllClasses)
            {
                foreach (IntPtr m in MethodsOf(c))
                {
                    if (!IsInstanceMethod(m) && ParamCount(m) == 1 &&
                        ParamClass(m, 0) == _string && ReturnClass(m) == ChartResultClass)
                    {
                        ChartLoaderClass = c;
                        ChartLoadMethod = m;
                        return;
                    }
                }
            }
        }

        private static void ResolveConstrained2D()
        {
            if (_constrained2D == IntPtr.Zero) return;

#if DEBUG
            IntPtr calcField = IL2CPP.il2cpp_class_get_field_from_name(_constrained2D, "Calculated");
            if (calcField != IntPtr.Zero)
            {
                IntPtr calcClass = FieldClass(calcField);
                int calcBase = RuntimeOffsets.FieldOffset(_constrained2D, calcField);
                foreach (IntPtr f in FieldsOf(calcClass))
                {
                    if (!IsStaticField(f) && FieldClass(f) == _material)
                    {
                        Constrained2DCalcMaterialOffset = calcBase + RuntimeOffsets.FieldOffset(calcClass, f);
                        break;
                    }
                }
            }
#endif

            IntPtr scrollUpdate = _packSelectScrollContainer != IntPtr.Zero
                ? CodeOf(MethodResolver.MethodOn(_packSelectScrollContainer, "Update", 0))
                : IntPtr.Zero;
            if (scrollUpdate == IntPtr.Zero) return;

            IntPtr vec2 = InteropTypeIndex.ResolveOptional("UnityEngine.Vector2");
            foreach (IntPtr m in MethodsOf(_constrained2D))
            {
                if (!IsInstanceMethod(m) || !IsPublicMethod(m)) continue;
                int pc = ParamCount(m);
                if (pc == 0 && ReturnClass(m) == vec2 && PeCalls.Calls(scrollUpdate, CodeOf(m)))
                    Constrained2DGetPosition = m;
                else if (pc == 1 && ParamClass(m, 0) == vec2 && PeCalls.Calls(scrollUpdate, CodeOf(m)))
                    Constrained2DSetPosition = m;
            }
        }

        private static void ResolveCoreSceneAndInput()
        {
            if (_inputReceiver != IntPtr.Zero)
            {
                foreach (IntPtr c in InteropTypeIndex.AllClasses)
                {
                    IntPtr inst = IL2CPP.il2cpp_class_get_field_from_name(c, "Instance");
                    if (inst == IntPtr.Zero || !IsStaticRuntimeField(inst) || FieldClass(inst) != c) continue;

                    foreach (IntPtr m in MethodsOf(c))
                    {
                        if (IsInstanceMethod(m) && IsPublicMethod(m) &&
                            ParamCount(m) == 1 && ParamClass(m, 0) == _inputReceiver && ReturnClass(m) == _bool)
                        {
                            InputManagerInstanceField = inst;
                            InputManagerIsTop = m;
                            break;
                        }
                    }

                    if (InputManagerIsTop != IntPtr.Zero) break;
                }
            }

            if (_coreScene != IntPtr.Zero)
            {
#if DEBUG
                IntPtr objectClass = InteropTypeIndex.ResolveOptional("System.Object");
#endif
                foreach (IntPtr nested in NestedTypesOf(_coreScene))
                {
                    bool hasCore = false;
                    bool hasFuncBool = false;
                    foreach (IntPtr f in FieldsOf(nested))
                    {
                        if (IsStaticField(f)) continue;
                        IntPtr fc = FieldClass(f);
                        if (fc == _coreScene) hasCore = true;
                        else if (IsGenericTypeNamed(fc, "Func`1") &&
                                 TypeNameContains(IL2CPP.il2cpp_field_get_type(f), "Boolean"))
                            hasFuncBool = true;
                    }

                    if (!hasCore || !hasFuncBool) continue;

                    CoreSceneLoadMoveNext = MethodResolver.MethodOn(nested, "MoveNext", 0);
#if DEBUG
                    foreach (IntPtr f in FieldsOf(nested))
                    {
                        if (IsStaticField(f)) continue;
                        IntPtr fc = FieldClass(f);
                        if (CoroutineStateOffset < 0 && fc == _int32)
                            CoroutineStateOffset = RuntimeOffsets.FieldOffset(nested, f);
                        else if (CoroutineCurrentOffset < 0 && objectClass != IntPtr.Zero && fc == objectClass)
                            CoroutineCurrentOffset = RuntimeOffsets.FieldOffset(nested, f);
                    }
#endif
                    break;
                }
            }
        }

#if DEBUG
        internal static int ResolveWaitBoolOffset(IntPtr waitObject)
        {
            if (CoroutineWaitBoolOffset >= 0) return CoroutineWaitBoolOffset;
            if (!Memory.LooksLikeObject(waitObject)) return -1;

            IntPtr klass = IL2CPP.il2cpp_object_get_class(waitObject);
            foreach (IntPtr f in FieldsOf(klass))
            {
                if (!IsStaticField(f) && FieldClass(f) == _bool)
                    return CoroutineWaitBoolOffset = RuntimeOffsets.FieldOffset(klass, f);
            }
            return -1;
        }
#endif

        internal static IntPtr CodeOf(IntPtr method) =>
            method == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)method;

        internal static List<IntPtr> FieldsOf(IntPtr klass)
        {
            var list = new List<IntPtr>();
            if (klass == IntPtr.Zero) return list;
            IntPtr iter = IntPtr.Zero;
            IntPtr f;
            while ((f = IL2CPP.il2cpp_class_get_fields(klass, ref iter)) != IntPtr.Zero)
                list.Add(f);
            return list;
        }

        internal static List<IntPtr> MethodsOf(IntPtr klass)
        {
            var list = new List<IntPtr>();
            if (klass == IntPtr.Zero) return list;
            IntPtr iter = IntPtr.Zero;
            IntPtr m;
            while ((m = IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
                list.Add(m);
            return list;
        }

        internal static List<IntPtr> NestedTypesOf(IntPtr klass)
        {
            var list = new List<IntPtr>();
            if (klass == IntPtr.Zero) return list;
            IntPtr iter = IntPtr.Zero;
            IntPtr n;
            while ((n = IL2CPP.il2cpp_class_get_nested_types(klass, ref iter)) != IntPtr.Zero)
                list.Add(n);
            return list;
        }

        private static List<int> ReadEnumIntValues(IntPtr enumClass)
        {
            var values = new List<int>();
            if (enumClass == IntPtr.Zero || !IL2CPP.il2cpp_class_is_enum(enumClass)) return values;
            foreach (IntPtr f in FieldsOf(enumClass))
            {
                if (!IsStaticLiteralField(f)) continue;
                long v = 0;
                IL2CPP.il2cpp_field_static_get_value(f, &v);
                values.Add((int)v);
            }
            return values;
        }

        private static IntPtr FirstInstanceField(IntPtr klass)
        {
            if (klass == IntPtr.Zero) return IntPtr.Zero;
            IntPtr iter = IntPtr.Zero;
            IntPtr f;
            while ((f = IL2CPP.il2cpp_class_get_fields(klass, ref iter)) != IntPtr.Zero)
            {
                if (!IsStaticField(f)) return f;
            }
            return IntPtr.Zero;
        }

        private static int FindListFieldOffset(IntPtr structClass, IntPtr elementClass)
        {
            if (structClass == IntPtr.Zero || elementClass == IntPtr.Zero) return -1;
            foreach (IntPtr f in FieldsOf(structClass))
            {
                if (!IsStaticField(f) && IsListOf(FieldClass(f), elementClass))
                    return RuntimeOffsets.FieldOffset(structClass, f);
            }
            return -1;
        }

        private static bool IsListOf(IntPtr listClass, IntPtr elementClass)
        {
            if (listClass == IntPtr.Zero || elementClass == IntPtr.Zero) return false;
            if (!IsGenericTypeNamed(listClass, "List`1")) return false;
            IntPtr items = IL2CPP.il2cpp_class_get_field_from_name(listClass, "_items");
            if (items == IntPtr.Zero) return false;
            IntPtr arrClass = FieldClass(items);
            return arrClass != IntPtr.Zero &&
                   IL2CPP.il2cpp_class_get_rank(arrClass) == 1 &&
                   IL2CPP.il2cpp_class_get_element_class(arrClass) == elementClass;
        }

        private static IntPtr FindUniqueMethod(IntPtr klass, bool isPublic, int paramCount, IntPtr returnClass)
        {
            IntPtr match = IntPtr.Zero;
            foreach (IntPtr m in MethodsOf(klass))
            {
                if (!IsInstanceMethod(m) || ParamCount(m) != paramCount) continue;
                if (isPublic && !IsPublicMethod(m)) continue;
                if (ReturnClass(m) != returnClass) continue;
                if (match != IntPtr.Zero) return IntPtr.Zero;
                match = m;
            }
            return match;
        }

        private static IntPtr FindMethod(IntPtr klass, bool isPublic, IntPtr returnClass, IntPtr p0, IntPtr p1)
        {
            foreach (IntPtr m in MethodsOf(klass))
            {
                if (!IsInstanceMethod(m) || ParamCount(m) != 2) continue;
                if (isPublic && !IsPublicMethod(m)) continue;
                if (ReturnClass(m) == returnClass && ParamClass(m, 0) == p0 && ParamClass(m, 1) == p1)
                    return m;
            }
            return IntPtr.Zero;
        }

        internal static bool IsStaticField(IntPtr field) =>
            ((FieldAttributes)IL2CPP.il2cpp_field_get_flags(field) & FieldAttributes.Static) != 0;

        private static bool IsStaticRuntimeField(IntPtr field)
        {
            var flags = (FieldAttributes)IL2CPP.il2cpp_field_get_flags(field);
            return (flags & FieldAttributes.Static) != 0 && (flags & FieldAttributes.Literal) == 0;
        }

        private static bool IsStaticLiteralField(IntPtr field)
        {
            var flags = (FieldAttributes)IL2CPP.il2cpp_field_get_flags(field);
            return (flags & FieldAttributes.Static) != 0 && (flags & FieldAttributes.Literal) != 0;
        }

        private static bool IsInstanceMethod(IntPtr method) =>
            IL2CPP.il2cpp_method_is_instance(method);

        private static bool IsPublicMethod(IntPtr method)
        {
            uint iflags = 0;
            return ((MethodAttributes)IL2CPP.il2cpp_method_get_flags(method, ref iflags) &
                    MethodAttributes.MemberAccessMask) == MethodAttributes.Public;
        }

        private static bool IsPrivateMethod(IntPtr method)
        {
            uint iflags = 0;
            return ((MethodAttributes)IL2CPP.il2cpp_method_get_flags(method, ref iflags) &
                    MethodAttributes.MemberAccessMask) == MethodAttributes.Private;
        }

        private static int ParamCount(IntPtr method) =>
            (int)IL2CPP.il2cpp_method_get_param_count(method);

        internal static IntPtr FieldClass(IntPtr field)
        {
            IntPtr t = IL2CPP.il2cpp_field_get_type(field);
            return t == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_class_from_type(t);
        }

        private static IntPtr ReturnClass(IntPtr method)
        {
            IntPtr t = IL2CPP.il2cpp_method_get_return_type(method);
            return t == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_class_from_type(t);
        }

        private static IntPtr ParamClass(IntPtr method, uint index)
        {
            IntPtr t = IL2CPP.il2cpp_method_get_param(method, index);
            return t == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_class_from_type(t);
        }

        private static bool ParamIsByRef(IntPtr method, uint index)
        {
            IntPtr t = IL2CPP.il2cpp_method_get_param(method, index);
            return t != IntPtr.Zero && IL2CPP.il2cpp_type_is_byref(t);
        }

        private static string MethodName(IntPtr method) =>
            IL2CPP.il2cpp_method_get_name_(method) ?? string.Empty;

        private static string TypeName(IntPtr type) =>
            type == IntPtr.Zero ? string.Empty : (IL2CPP.il2cpp_type_get_name_(type) ?? string.Empty);

        private static bool TypeNameContains(IntPtr type, string value) =>
            TypeName(type).IndexOf(value, StringComparison.Ordinal) >= 0;

        private static bool IsGenericTypeNamed(IntPtr klass, string name) =>
            klass != IntPtr.Zero && string.Equals(IL2CPP.il2cpp_class_get_name_(klass), name, StringComparison.Ordinal);

        private static void ResolveChartTimingFields()
        {
            foreach (IntPtr f in FieldsOf(ChartTupleClass))
            {
                if (IsStaticField(f)) continue;
                IntPtr fc = FieldClass(f);
                int off = RuntimeOffsets.FieldOffset(ChartTupleClass, f);

                if (ChartTupleHeaderOffset < 0 && IL2CPP.il2cpp_class_is_valuetype(fc))
                {
                    int bpmOff = -1, beatsOff = -1;
                    foreach (IntPtr hf in FieldsOf(fc))
                    {
                        if (IsStaticField(hf) || FieldClass(hf) != _single) continue;
                        if (bpmOff < 0) bpmOff = RuntimeOffsets.FieldOffset(fc, hf);
                        else if (beatsOff < 0) beatsOff = RuntimeOffsets.FieldOffset(fc, hf);
                    }
                    if (bpmOff >= 0 && beatsOff >= 0)
                    {
                        ChartTupleHeaderOffset = off;
                        ChartHeaderBpmOffset = bpmOff;
                        ChartHeaderBeatsOffset = beatsOff;
                    }
                }
                else if (ChartTupleEventsOffset < 0 && IsGenericTypeNamed(fc, "List`1"))
                {
                    IntPtr items = IL2CPP.il2cpp_class_get_field_from_name(fc, "_items");
                    IntPtr arrClass = items == IntPtr.Zero ? IntPtr.Zero : FieldClass(items);
                    IntPtr elem = arrClass != IntPtr.Zero && IL2CPP.il2cpp_class_get_rank(arrClass) == 1
                        ? IL2CPP.il2cpp_class_get_element_class(arrClass)
                        : IntPtr.Zero;
                    if (elem == IntPtr.Zero || elem == ChartNoteClass || !IL2CPP.il2cpp_class_is_valuetype(elem))
                        continue;

                    ChartTupleEventsOffset = off;
                    ChartEventSize = RuntimeOffsets.ValueSize(elem);
                    foreach (IntPtr ef in FieldsOf(elem))
                    {
                        if (IsStaticField(ef)) continue;
                        IntPtr efc = FieldClass(ef);
                        int eoff = RuntimeOffsets.FieldOffset(elem, ef);
                        if (ChartEventTimeMsOffset < 0 && efc == _int32) ChartEventTimeMsOffset = eoff;
                        else if (ChartEventKindOffset < 0 && IL2CPP.il2cpp_class_is_enum(efc))
                        {
                            ChartEventKindOffset = eoff;
                            List<int> vals = ReadEnumIntValues(efc);
                            vals.Sort();
                            if (vals.Count >= 3)
                            {
                                ChartEventMeasureKind = vals[1];
                                ChartEventBpmKind = vals[2];
                            }
                        }
                        else if (ChartEventBpmOffset < 0 && efc == _double) ChartEventBpmOffset = eoff;
                        else if (ChartEventBeatsOffset < 0 && efc == _single) ChartEventBeatsOffset = eoff;
                    }
                }
            }
        }

        private static void ResolveShaderPipeline()
        {
            IntPtr rra = InteropTypeIndex.ResolveOptional("ifapp.Game.Common.Rendering.RuntimeRendererFeaturesAccess");
            if (rra != IntPtr.Zero)
            {
                RraInstanceField = IL2CPP.il2cpp_class_get_field_from_name(rra, "Instance");
                IntPtr arrField = IL2CPP.il2cpp_class_get_field_from_name(rra, "analogGlitchEffectRenderFeature");
                if (arrField != IntPtr.Zero) RraAnalogGlitchFieldOffset = RuntimeOffsets.FieldOffset(rra, arrField);
            }

            IntPtr glitch = InteropTypeIndex.ResolveOptional("AnalogGlitchRendererFeature");
            if (glitch != IntPtr.Zero)
            {
                IntPtr eventField = IL2CPP.il2cpp_class_get_field_from_name(glitch, "passEvent");
                if (eventField != IntPtr.Zero) AnalogGlitchPassEventOffset = RuntimeOffsets.FieldOffset(glitch, eventField);
                IntPtr passField = IL2CPP.il2cpp_class_get_field_from_name(glitch, "pass");
                if (passField != IntPtr.Zero) AnalogGlitchPassFieldOffset = RuntimeOffsets.FieldOffset(glitch, passField);
            }

            IntPtr ctxClass = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.ContextContainer");
            IntPtr glitchPass = InteropTypeIndex.ResolveOptional("AnalogGlitchRendererFeature.AnalogGlitchPass");
            if (glitchPass != IntPtr.Zero && ctxClass != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(glitchPass))
                {
                    if (MethodName(m) == "RecordRenderGraph" && ParamCount(m) == 2 && ParamClass(m, 1) == ctxClass)
                    {
                        AnalogGlitchRecordRg = m;
                        break;
                    }
                }
            }

            IntPtr cmdBuf = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.CommandBuffer");
            if (cmdBuf != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(cmdBuf))
                {
                    if (MethodName(m) == "DrawProcedural" && ParamCount(m) == 7 &&
                        ParamClass(m, 1) == _material && ParamClass(m, 2) == _int32 &&
                        ParamClass(m, 4) == _int32 && ParamClass(m, 5) == _int32)
                    {
                        CmdDrawProcedural7 = m;
                        break;
                    }
                }
            }

            IntPtr camData = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.Universal.UniversalCameraData");
            IntPtr resData = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.Universal.UniversalResourceData");
            if (ctxClass != IntPtr.Zero)
            {
                IntPtr getDef = MethodResolver.MethodOn(ctxClass, "Get", 0);
                if (getDef != IntPtr.Zero && camData != IntPtr.Zero)
                    ContextGetCameraData = MethodResolver.InflatedMethod(ctxClass, getDef, "ContextContainer.Get<UniversalCameraData>", camData);
                if (getDef != IntPtr.Zero && resData != IntPtr.Zero)
                    ContextGetResourceData = MethodResolver.InflatedMethod(ctxClass, getDef, "ContextContainer.Get<UniversalResourceData>", resData);
            }

            if (camData != IntPtr.Zero)
            {
                IntPtr camField = IL2CPP.il2cpp_class_get_field_from_name(camData, "camera");
                if (camField != IntPtr.Zero) CamDataCameraOffset = RuntimeOffsets.FieldOffset(camData, camField);
                IntPtr descField = IL2CPP.il2cpp_class_get_field_from_name(camData, "cameraTargetDescriptor");
                if (descField != IntPtr.Zero) CamDataDescriptorOffset = RuntimeOffsets.FieldOffset(camData, descField);
                CamDataIsPreviewCamera = MethodResolver.MethodOn(camData, "get_isPreviewCamera", 0);
            }

            IntPtr cameraClass = InteropTypeIndex.ResolveOptional("UnityEngine.Camera");
            if (cameraClass != IntPtr.Zero)
                CameraGetMain = MethodResolver.MethodOn(cameraClass, "get_main", 0);

            if (resData != IntPtr.Zero)
            {
                ResourceIsBackBuffer = MethodResolver.MethodOn(resData, "get_isActiveTargetBackBuffer", 0);
                ResourceGetActiveColor = MethodResolver.MethodOn(resData, "get_activeColorTexture", 0);
                ResourceSetCameraColor = MethodResolver.MethodOn(resData, "set_cameraColor", 1);
            }

            IntPtr rtd = InteropTypeIndex.ResolveOptional("UnityEngine.RenderTextureDescriptor");
            if (rtd != IntPtr.Zero)
            {
                RtdSize = RuntimeOffsets.ValueSize(rtd);
                RtdSetDepthBits = MethodResolver.MethodOn(rtd, "set_depthBufferBits", 1);
            }

            IntPtr texHandle = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.RenderGraphModule.TextureHandle");
            if (texHandle != IntPtr.Zero) TextureHandleSize = RuntimeOffsets.ValueSize(texHandle);

            IntPtr urp = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.Universal.UniversalRenderer");
            if (urp != IntPtr.Zero && rtd != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(urp))
                {
                    if (MethodName(m) == "CreateRenderGraphTexture" && ParamCount(m) == 6 &&
                        ParamClass(m, 1) == rtd && ParamClass(m, 2) == _string && ParamClass(m, 3) == _bool)
                    {
                        UrpCreateRgTexture = m;
                        break;
                    }
                }
            }

            IntPtr blitParams = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.RenderGraphModule.Util.RenderGraphUtils.BlitMaterialParameters");
            if (blitParams != IntPtr.Zero)
            {
                BlitParamsSize = RuntimeOffsets.ValueSize(blitParams);
                if (texHandle != IntPtr.Zero)
                {
                    foreach (IntPtr m in MethodsOf(blitParams))
                    {
                        if (MethodName(m) == ".ctor" && ParamCount(m) == 4 &&
                            ParamClass(m, 0) == texHandle && ParamClass(m, 1) == texHandle &&
                            ParamClass(m, 2) == _material && ParamClass(m, 3) == _int32)
                        {
                            BlitParamsCtor = m;
                            break;
                        }
                    }
                }
            }

            IntPtr rgUtils = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.RenderGraphModule.Util.RenderGraphUtils");
            if (rgUtils != IntPtr.Zero && blitParams != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(rgUtils))
                {
                    if (MethodName(m) == "AddBlitPass" && ParamCount(m) == 6 && ParamClass(m, 1) == blitParams)
                    {
                        RgAddBlitPass = m;
                        break;
                    }
                }
            }

            IntPtr texDim = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.TextureDimension");
            IntPtr blitter = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.Blitter");
            if (blitter != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(blitter))
                {
                    if (MethodName(m) == "GetBlitMaterial" && ParamCount(m) == 2 &&
                        ParamClass(m, 0) == texDim && ParamClass(m, 1) == _bool)
                    {
                        BlitterGetMaterial = m;
                        break;
                    }
                }
                BlitterPassIndicesField = IL2CPP.il2cpp_class_get_field_from_name(blitter, "s_BlitShaderPassIndicesMap");
            }

            IntPtr hideFlags = InteropTypeIndex.ResolveOptional("UnityEngine.HideFlags");
            IntPtr unityObj = InteropTypeIndex.ResolveOptional("UnityEngine.Object");
            if (unityObj != IntPtr.Zero && hideFlags != IntPtr.Zero)
            {
                foreach (IntPtr m in MethodsOf(unityObj))
                {
                    if (MethodName(m) == "set_hideFlags" && ParamCount(m) == 1 && ParamClass(m, 0) == hideFlags)
                    {
                        ObjectSetHideFlags = m;
                        break;
                    }
                }
            }
            HideFlagsHideAndDontSave = RuntimeOffsets.EnumValue(hideFlags, "HideAndDontSave");

            IntPtr passNames = InteropTypeIndex.ResolveOptional("UnityEngine.Rendering.Blitter.BlitShaderPassNames");
            BlitterBilinearPassEnum = RuntimeOffsets.EnumValue(passNames, "Bilinear");
            TexDimTex2D = RuntimeOffsets.EnumValue(texDim, "Tex2D");
            FilterBilinear = RuntimeOffsets.EnumValue(InteropTypeIndex.ResolveOptional("UnityEngine.FilterMode"), "Bilinear");
            WrapClamp = RuntimeOffsets.EnumValue(InteropTypeIndex.ResolveOptional("UnityEngine.TextureWrapMode"), "Clamp");
        }
    }
}
