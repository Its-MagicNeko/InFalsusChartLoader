@echo off
setlocal
cd /d "%~dp0"

rem Usage: build.bat [Release^|Debug] [--MelonLoader^|--BepInEx]
rem Defaults: Release and MelonLoader.
set CONFIG=Release
set LOADER=MelonLoader

:parse
if "%~1"=="" goto :parsed
set "KNOWN=0"
if /i "%~1"=="Release" ( set "KNOWN=1" & set "CONFIG=Release" )
if /i "%~1"=="Debug" ( set "KNOWN=1" & set "CONFIG=Debug" )
if /i "%~1"=="--MelonLoader" ( set "KNOWN=1" & set "LOADER=MelonLoader" )
if /i "%~1"=="--BepInEx" ( set "KNOWN=1" & set "LOADER=BepInEx" )
if "%KNOWN%"=="0" goto :badarg
shift
goto :parse

:parsed
set BUILD_CONFIG=%CONFIG%
if /i "%LOADER%"=="BepInEx" set BUILD_CONFIG=BepInEx%CONFIG%

rem Warnings are errors, and a rebuild makes the analyzers run.
set WARN=-warnaserror -t:Rebuild

rem Pause at the end unless CI is set.
set PAUSE=pause
if defined CI set PAUSE=

where dotnet >nul 2>&1 || goto :nodotnet

echo ============================================================
echo  InFalsusChartLoader - %CONFIG% build (%LOADER%)
echo  %CD%
echo ============================================================
echo.

dotnet build InFalsusChartLoader.csproj -c %BUILD_CONFIG% --nologo %WARN% -p:Loader=%LOADER%
if errorlevel 1 goto :failed

if /i "%CONFIG%"=="Release" goto :checkartifact
goto :built

:checkartifact

echo.
echo Checking that the Release build carries the function only...

rem ---------------------------------------------------------------------------
rem Release artifact check: the artifact must carry the shipping strings only.
rem ---------------------------------------------------------------------------
set "PSF=%TEMP%\InFalsusChartLoader_artifact_check_%BUILD_CONFIG%.ps1"
> "%PSF%" echo $ErrorActionPreference='Stop';
>> "%PSF%" echo $p='bin\%BUILD_CONFIG%\InFalsusChartLoader.dll';
>> "%PSF%" echo if(-not (Test-Path $p)){ Write-Host ('No artifact at '+$p); exit 1 };
>> "%PSF%" echo $b=[IO.File]::ReadAllBytes($p); $fail=0;
>> "%PSF%" echo $bad=@('charts folder: ','decoded ','streaming assets: ','interop types by name',' hooked','could not be resolved','note records measure','chart folder ','the pack list has','is not an array','has no element class','class pointer could not be read','probe: ','--- before ---','--- after ---','charts folder exists?','kept ','packToAssets    ','readings=','chart[0]','audio name ','audio read index ','is not ours','jacket asked for','jacket load claimed','read bookkeeping reached','outstanding-read sets','outstanding=','noread=','a call into the game','s rendering types raised','is missing','pack screen');
>> "%PSF%" echo $good=@('InFalsusChartLoader loading...','charts: ','offsets asked=','hooks installed','GameAssembly.dll','is already the name of a song this game');
>> "%PSF%" echo foreach($s in $bad){ $n=[Text.Encoding]::Unicode.GetBytes($s); $h=0;
>> "%PSF%" echo   for($i=0;$i -le $b.Length-$n.Length;$i++){ $ok=$true;
>> "%PSF%" echo     for($j=0;$j -lt $n.Length;$j++){ if($b[$i+$j] -ne $n[$j]){ $ok=$false; break } };
>> "%PSF%" echo     if($ok){ $h++ } };
>> "%PSF%" echo   if($h -gt 0){ Write-Host ('  FAIL  '+$s+'   found '+$h); $fail=1 }
>> "%PSF%" echo   else { Write-Host ('  ok    '+$s) } };
>> "%PSF%" echo foreach($s in $good){ $n=[Text.Encoding]::Unicode.GetBytes($s); $h=0;
>> "%PSF%" echo   for($i=0;$i -le $b.Length-$n.Length;$i++){ $ok=$true;
>> "%PSF%" echo     for($j=0;$j -lt $n.Length;$j++){ if($b[$i+$j] -ne $n[$j]){ $ok=$false; break } };
>> "%PSF%" echo     if($ok){ $h++ } };
>> "%PSF%" echo   if($h -eq 0){ Write-Host ('  FAIL  '+$s+'   missing'); $fail=1 }
>> "%PSF%" echo   else { Write-Host ('  ok    '+$s+'   '+$h) } };

rem ---------------------------------------------------------------------------
rem Every UTF-16 literal of 12 characters or more must be on the allow list.
rem ---------------------------------------------------------------------------
>> "%PSF%" echo $str=New-Object 'System.Collections.Generic.HashSet[string]';
>> "%PSF%" echo foreach($o in 0,1){ $c=New-Object System.Text.StringBuilder; for($i=$o;$i -lt $b.Length-1;$i+=2){ $n=$b[$i] + ($b[$i+1] * 256);
>> "%PSF%" echo   if($n -ge 32 -and $n -lt 127){ [void]$c.Append([char]$n) } else { if($c.Length -ge 12){ [void]$str.Add($c.ToString()) }; [void]$c.Clear() } }
>> "%PSF%" echo   if($c.Length -ge 12){ [void]$str.Add($c.ToString()) } };
>> "%PSF%" echo $str=@($str ^| Where-Object { $_.Length -lt 12 -or (($_.ToCharArray() ^| Where-Object { [char]::IsLetter($_) }).Count -ge 4 -and $_.IndexOf('^&') -lt 0 -and ($_.IndexOf(' ') -ge 0 -or $_ -notmatch '^[!.\-]')) });
>> "%PSF%" echo $allow=@(' could not be read: ',' has filter ',' hooks installed',' record(s) filed under this build''s song ids',' unresolved=',''' difficulty ',''' is already the name of a song this game ',''' was left out: ',''' was not loaded. Change the id ','^<exception could not be read: ','^<exception whose class could not be named^>','^<exception with no class^>','AddressableHandleAutoReleaser','Assembly Version','DobbyDestroy','FileDescription','GameAssembly.dll','GameplayBackground','GameplayBackgrounds','InFalsusChartLoader','InFalsusChartLoader loading...','InFalsusChartLoader.dll','InternalName','LegalCopyright','get_gameObject','MakeGenericMethod','OriginalFilename','PackOutlineMember','PackSongCardMember','PackVisualMemberLarge','PackSelectScrollContainer','PackVisualMemberSmall','topScrollContainer','bottomScrollContainer','ProductVersion','Sprites/Default','StringFileInfo','TextureFormat','UnityEngine.','Unlit/Texture','VS_VERSION_INFO','chart loading failed: ','detour faulted, custom charts disabled: ','in its if file.','no custom song could have its audio registered','no zlib data','offsets asked=','preview_seconds','registering the custom songs failed: ','set_mainTexture','the custom songs could not be added to the game''s song list','the game''s chart decoder could not be reached; no charts will load','the game''s song list refresh raised: ','SongInfo.Size','SongChartInfo.Size','PackInfo.Size','SongChartInfo','SongSelectScene','DynamicStringMapping','PackSelectSceneAssets','packToAssets','packIdTypeMapping','songIdTitleTypeMapping','songIdArtistTypeMapping','jacketIllustratorNameTypeMapping','ArtistReadingOverride','LocalizationToTitleReadingOverride','PreviewStartSeconds','PreviewEndSeconds','DisplayChartDesigners','DisplayJacketDesigner','LevelSectionIndicator','GameResultKey.Size','MemoryPack.MemoryPackSerializer','CreateDefault','TryGetResult','IFCL_temp.sav','custom results: ','no save object','no container','the save method is not on the container in this build','the game''s save could not be reached; the custom songs'' scores will not be read or saved','the save folder could not be read; the custom songs'' scores will not be read or saved','the custom results file exists but could not be read, so it was left alone; the custom songs'' scores will not be read or saved','the custom results could not be prepared; the custom songs'' scores will not be read or saved: ','the custom results'' stored song ids could not be rewritten, so scores recorded under an earlier build''s ids will not be found: ','the custom results file could not be written; this session''s custom scores are not saved: ','IFCL self test','no self-test (the record reader could not be found)','no self-test (the result record''s size could not be read)','the table failed its self-test: ','the self-test could not be run: ','EncounterResults','UpdateEncounterResult',': no field by that name in this build',' could not be measured off the live arrays in this build: ','the array holds ',' element(s) in ','there is no array to measure','SongSelectPackAssets','PackSelectLargeNonCompleted','PackSelectNonCompleted',': no class to ask in this build',': no single class to ask in this build');
>> "%PSF%" echo $allow += @('AddComponent','DontDestroyOnLoad','get_isPlaying','get_isPrepared','set_audioOutputMode','set_isLooping','set_playOnAwake','set_renderMode','set_targetTexture','RenderTexture','GeneralSaveState','InFalsusChartLoader background video','no custom song could be registered','the song table does not index the way this build expects ',' carries id ','); no custom song was ','registered, because their names cannot be checked against the game''s','get_mainTexture','; this mod''s background substitution is off for this session','Material.get_mainTexture could not be found','Material.set_mainTexture could not be found','no clip material is loaded','the background material could not be cloned from the game''s own: ','the clone material could not be created','the clone returned but has no native object','the game''s own material did not load','the material''s main texture could not be read','the material could not be cloned','the game''s empty-chart constructor is not in this build; a chart that fails to decode cannot be served','the custom pack has no row of visuals of its own; it will wear whatever this build draws for it','the background video could not be started with the song; the background will not move with it','the background video could not be placed on the chart clock; it will run out of step with the chart','DifficultyUnlockContainer',': no enum member by that name in this build','the results screen''s unlock progress will keep showing for custom songs',''' was left out: its audio could not be registered',''' was left out: the audio file could not be read',''' was not loaded','charts reloaded: +','the chart reload failed: ','the song list could not be rebuilt','the song select''s refresh methods are not in this build; a reloaded chart will not be redrawn until the scene is entered again','the current pack could not be read; the song list was not rebuilt','packSelectLayer','PackSelectScene','UIScrollListView','contentContainer','the hub''s song counts could not be refreshed: ','the song list could not be refilled','the song list could not be sorted','the song could not be selected','the pack list is not in this build; an empty custom pack will keep its category entry','packSelectButtonContainer','PackSelectButtonContainer','Constrained2D','the category screen could not be rebuilt in this build; it will keep the packs it was built with','the category screen could not be rebuilt in this build; it will keep the packs it was built with ','the category screen''s position could not be held across its rebuild: ','the category screen could not be initialised');
>> "%PSF%" echo $allow += @('() has a non-numeric argument ''','() needs at least ',': bpm() needs time and bpm',': chart() needs bpm and beats',': lane() needs time, lane and state',': not a command (empty parentheses)',': not a command (no parentheses)',': track() needs time and speed',': unknown command ''','input is null','internal panic: ','release data has a negative group count (','release data has a negative note count (','release data is truncated (','release data is truncated: header says ');
>> "%PSF%" echo $allow += @('the pack picture''s alpha readback methods could not be found','the pack picture''s alpha pixels could not be read','the pack picture''s alpha could not be baked: ','the render target could not be restored: ','the game''s texture types could not be found','the alpha render target could not be allocated','the alpha render target constructor could not be found');
>> "%PSF%" echo $allow += @('the In Falsus pack could not be found; its pictures cannot be supplied');
>> "%PSF%" echo $allow += @('GetFormatter','MemoryPackFormatterProvider','MemoryPack.MemoryPackFormatterProvider','PackIdToSelectedSongId','the song select''s position methods are not in this build; the custom packs and songs will not be remembered','the song select positions could not be prepared; the custom packs and songs will not be remembered','the song select positions could not be read or written with the custom results file: ');
>> "%PSF%" echo $allow += @(' bytes, header needs 28)',' notes, file has ',' groups, file has ',' has an unsupported type ',' has an unsupported kind ');
>> "%PSF%" echo $allow += @('the pack''s slot ''',''' could not be read','the game''s pack table has no shipped row to take a shape from; the custom packs were not written','the pack names no cover','the pack visual table is not there','the pack''s visual row is not in the table','the pack''s visual row is not there','BackingImageCompleted','BackingImageNonCompleted','OutlineCompleted','OutlineNonCompleted','PackSelectCompleted','PackSelectCompletedHover','PackSelectLargeCompleted','PackSelectLargeCompletedHover','PackSelectLargeNonCompletedHover','PackSelectNonCompletedHover','SongSelectLargeCompleted','SongSelectLargeCompletedHover','SongSelectLargeNonCompleted','SongSelectLargeNonCompletedHover',''' could not be given its pictures: ','a custom song names a pack that was not imported; the custom packs were not written','the pack visual table could not be reached; the custom packs were not applied','the custom packs could not be given their rows; the custom songs were not added','the custom pack''s name could not be written; the custom packs were not applied','PackData.PackInfo and SongCatalog.PackIds are out of step; the custom packs were not written','packOutlineMemberPrefab','the scene''s own visual rows could not be filled; the category layer was not built','no shipped pack row has its own large card and a backing picture to copy','the shipped pack row has no ''',''' material to copy','the song name does not have five language slots');
>> "%PSF%" echo $allow += @('AssetReference','AssetReferenceT','AtlasManager','ChartDifficultyFlag','custom results: upgraded IFCL.sav to current save schema','Dictionary`2','DiveRecordIndex','ERR_FILE_DISKEJECTED','get_AtlasIndex','GetTextureForHandle','HasAnyResult','initialPooledPacks','InputReceiver','IsDiveRecord','judgementTimestampStart','LoadRawTextureData','MemoryPackSerializerOptions','no GameResults field','OnAfterDeserialize','OnPackSelected','ReadOnlySpan`1','RenderTexture(int, int, int, RenderTextureFormat) could not be found','RenderTextureFormat','RenderTextureFormat.Default could not be read','retired resources could not be cleared after scene switch: ','save schema unavailable','SimplifiedChinese','SongData.OnAfterDeserialize could not be found; the new songs will not show','SongSelectSortType','StringTypeMapping.Mapping could not be found in this build','System.IO.FileInfo','System.String','the audio file does not exist','the audio file is empty','the category switch could not be completed; the song list was not rebuilt','the chart decoder layout could not be read in this build','the chart tuple size could not be read','the game''s data assets could not be found in this build; no custom song will be registered','the game''s song and pack tables could not be read in this build; no custom song will be registered','the game''s streaming asset table is not ready','the list could not be cleared: ','the pack''s fields could not be read in this build; the custom pack keeps the game''s own visuals and text','TraditionalChinese','TweenInstanceUnsafe','UnityEngine.GameObject','UnityEngine.Graphics','UnityEngine.Material','UnityEngine.Object','UnityEngine.RenderTexture','UnityEngine.Shader','UnityEngine.Texture2D','UnityEngine.Video.VideoPlayer','VideoPlayer enum values could not be read');
>> "%PSF%" echo $allow += @('    float _ifcl_pad;','    float u_duration;','    float u_local_time;','    float u_progress;','    float u_time;','    float u_value;','    float2 u_resolution;','    o.pos = float4(u * 2.0 - 1.0, 0.0, 1.0);','    o.uv = float2(u.x, 1.0 - u.y);','    return o;','    vec2 u_resolution;',' difficulty ','#define screenTexture sampler2D(_ifcl_tex, _ifcl_smp)','#version 450',''' "code" must be a non-empty string',''' "file" escapes the song folder',''' "file" must be a non-empty string',''' "file" must stay inside the song folder',''' "lang" must be a string',''' could not be read: ',''' does not exist',''' has unsupported lang ''',''' must be an object',''' must set exactly one of "code" or "file"','AnalogGlitchRendererFeature','AnalogGlitchRendererFeature.AnalogGlitchPass','ContextContainer.Get^<UniversalCameraData^>','ContextContainer.Get^<UniversalResourceData^>','CreateRenderGraphTexture','D3D11 constant buffer map failed','D3D11 device unavailable','D3D11 viewport unavailable','DrawProcedural','GLSL compiler could not be extracted: ','GLSL compiler export could not be found','GLSL compiler init failed: ','GLSL compiler is not loaded','GLSL compiler library failed to load','GLSL translation failed (','GetBlitMaterial','HLSL compile failed (0x','HLSL compile failed: ','HideAndDontSave','RecordRenderGraph','SamplerState screenTexture_sampler : register(s0);','Texture2D^<float4^> screenTexture : register(t0);','UnityEngine.Camera','UnityEngine.FilterMode','UnityEngine.HideFlags','UnityEngine.RenderTextureDescriptor','UnityEngine.Rendering.Blitter','UnityEngine.Rendering.Blitter.BlitShaderPassNames','UnityEngine.Rendering.CommandBuffer','UnityEngine.Rendering.ContextContainer','UnityEngine.Rendering.RenderGraphModule.TextureHandle','UnityEngine.Rendering.RenderGraphModule.Util.RenderGraphUtils','UnityEngine.Rendering.RenderGraphModule.Util.RenderGraphUtils.BlitMaterialParameters','UnityEngine.Rendering.TextureDimension','UnityEngine.Rendering.Universal.UniversalCameraData','UnityEngine.Rendering.Universal.UniversalRenderer','UnityEngine.Rendering.Universal.UniversalResourceData','UnityEngine.TextureWrapMode','VOut main(uint id : SV_VertexID) {','] "difficulties" entries must be 0..','] "difficulties" must be 0..','] "difficulties" must be an int or non-empty int array','] "keyframes" needs at least 2 nodes','] difficulty ','] has an invalid [bar, num, den] timestamp','] has an invalid ease','] has unknown ease ''','] must be an object','] must be later than keyframe[','] must have ','] references unknown shader ''','] repeats difficulty ','] requires a "keyframes" array','] requires a "shader" name','] targets absent difficulty ','] value must be a finite number','analogGlitchEffectRenderFeature','cameraTargetDescriptor','cbuffer _IFCL_Params : register(b0) {','chart header has non-positive BPM or beats','chart timing event has non-positive BPM or beats','chart timing event list could not be read','chart timing layout could not be read in this build','compiled shader has no input signature','difficulties','embedded GLSL compiler could not be opened','empty shader slot','get_activeColorTexture','get_isActiveTargetBackBuffer','get_isPreviewCamera','ifapp.Game.Common.Rendering.RuntimeRendererFeaturesAccess','ifcl_free_buf','ifcl_glsl_to_hlsl','ifcl_naga.dll.gz','layout(location = 0) in vec2 uv;','layout(location = 0) out vec4 fragColor;','layout(set = 0, binding = 0, std140) uniform _IFCL_Params {','layout(set = 0, binding = 1) uniform texture2D _ifcl_tex;','layout(set = 0, binding = 2) uniform sampler _ifcl_smp;','s_BlitShaderPassIndicesMap','set_cameraColor','set_depthBufferBits','set_hideFlags','shader blit pipeline is not ready','shader draw failed: ','shader render pass failed: ','shader resources not ready','shader.json "shaders" contains an empty name','shader.json could not be read: ','shader.json is not valid JSON: ','shader.json repeats shader ''','shader.json requires a "shaders" object','shader.json requires a "timeline" array','shader.json root must be a JSON object','shader.json shader ''','struct VOut { float2 uv : LOC0; float4 pos : SV_Position; };','struct VOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };');
>> "%PSF%" echo $arr=@($str); [Array]::Sort($arr); $off=0;
>> "%PSF%" echo foreach($s in $arr){ if($allow -notcontains $s -and -not $s.Contains('!$#') -and -not $s.Contains('! ' + [char]34 + ' $#')){ Write-Host ('  OFF-LIST  '+$s); $off++ } };
>> "%PSF%" echo if($off -ne 0){ Write-Host ('  '+$off+' literal(s) in the artifact are on no list - a release should carry none of them.'); $fail=1 }
>> "%PSF%" echo else { Write-Host ('  ok    all '+$str.Count+' literal(s) of 12+ characters are accounted for') };
>> "%PSF%" echo if($fail -ne 0){ Write-Host 'The Release artifact carries a diagnostic string, or is missing one it should have.'; exit 1 };
>> "%PSF%" echo Write-Host 'Passed: the Release build carries the function only.';

powershell -NoProfile -ExecutionPolicy Bypass -File "%PSF%"
if errorlevel 1 set "CHECKFAILED=1"
del "%PSF%" >nul 2>&1
if defined CHECKFAILED goto :checkfailed

:built
echo.
echo Build succeeded.
echo Output: bin\%BUILD_CONFIG%\InFalsusChartLoader.dll
echo.
echo Nothing was copied into the game. Installing the DLL is a separate,
if /i "%LOADER%"=="BepInEx" (
  echo explicit step - put it in the game's BepInEx\plugins folder yourself, with the Charts
  echo folder at the game root.
) else (
  echo explicit step - put it in the game's Mods folder yourself, with the Charts
  echo folder beside the mod folder it lands in.
)
echo.

set "IFSPCAPI_DLL=%IfSpcApiDll%"
if not defined IFSPCAPI_DLL set "IFSPCAPI_DLL=Managed\if_spc_api_cs.dll"
if exist "%IFSPCAPI_DLL%" goto :built_with_api

echo NOTE: %IFSPCAPI_DLL% not found - the ICP1 conversion was not compiled in.
%PAUSE%
exit /b 2

:built_with_api
echo IF_SPC_API compiled in.
%PAUSE%
exit /b 0

:badarg
echo ERROR: unknown argument: %~1
echo.
echo Usage: build.bat [Release^|Debug] [--MelonLoader^|--BepInEx]
echo.
%PAUSE%
exit /b 1

:nodotnet
echo ERROR: dotnet was not found on PATH.
echo.
echo Install the .NET SDK - the project targets net6.0.
echo.
%PAUSE%
exit /b 1

:failed
echo.
echo BUILD FAILED - see the errors above.
echo.
%PAUSE%
exit /b 1

:checkfailed
echo.
echo BUILD FAILED - the Release artifact carries a diagnostic string, or is
echo missing one it should have. See the FAIL lines above.
echo.
%PAUSE%
exit /b 1
