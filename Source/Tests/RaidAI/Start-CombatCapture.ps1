# Automated RimWorld 1.7 combat video + structured movement/action log capture.
# Renders deterministic in-engine frames (default 1920x1080 every 5 ticks; works in background/locked screen),
# encodes combat.mp4 via ffmpeg, captures map.json + frames.jsonl + events.jsonl + report.md,
# then runs Start-CombatAnalysis.ps1 on it: analysis.md, a timeline per pawn, a clip per issue and replay.html.
# -OutputDir writes every capture artifact (frames/, video, logs, report, replay) there instead of the runtime Evidence folder.
param(
    [Parameter(Mandatory)][string]$RuntimeRoot,
    [string]$OutputDir,
    [string]$SaveFile,
    [ValidateSet('marine','1945')][string]$Mode = 'marine',
    # default: vanilla edge walk-in; notrap: the edge whose approach line passes no player trap within 25 cells;
    # encounter: a clean edge with the colonists drafted on a skirmish line ~28 cells in from it.
    [ValidateSet('default','notrap','encounter')][string]$Scenario = 'default',
    # The vanilla raid strategy: a plain assault, sappers digging in, or breachers.
    [ValidateSet('ImmediateAttack','ImmediateAttackSappers','ImmediateAttackBreaching')][string]$Strategy = 'ImmediateAttack',
    [int]$Ticks = 3600,
    [ValidateSet('Normal','Fast','Superfast','Ultrafast')][string]$Speed = 'Ultrafast',
    [int]$Width = 1920,
    [int]$Height = 1080,
    [int]$FrameInterval = 5,
    # At a 5-tick interval: 12 fps = 1x real-time, 24 fps = 2x real-time playback.
    [int]$Fps = 24,
    [int]$Crf = 18,
    [float]$Zoom = 24,
    [switch]$NoVideo,
    [switch]$NoOverlay,
    [switch]$NoFollow,
    [switch]$KeepFrames
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../Game17Runtime.ps1')
. (Join-Path $PSScriptRoot 'CombatCaptureTools.ps1')
if ($OutputDir -and -not $NoVideo) { Assert-CaptureSpace $OutputDir ([int]($Ticks / [Math]::Max(1, $FrameInterval))) $Width $Height }

$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$runtime = New-Game17Runtime -RuntimeRoot $RuntimeRoot -ExtraPackageIds @('helodrace.tests.raidai')
$checks = Join-Path $runtime.Game 'Mods/RaidAIChecks'
New-Item -ItemType Directory -Path (Join-Path $checks 'About') -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $checks 'About/About.xml'),
    '<ModMetaData><name>Raid AI checks</name><author>Helodrace tests</author><packageId>helodrace.tests.raidai</packageId><supportedVersions><li>1.7</li></supportedVersions><loadAfter><li>BlueBackedFish.Helodrace.Main</li></loadAfter></ModMetaData>')

[IO.File]::WriteAllText((Join-Path $runtime.Profile 'Config/Prefs.xml'),
    '<PrefsData><screenWidth>1280</screenWidth><screenHeight>720</screenHeight><fullscreen>False</fullscreen><devMode>True</devMode><runInBackground>True</runInBackground><volumeGame>0</volumeGame><volumeMusic>0</volumeMusic><pauseOnError>False</pauseOnError><pauseOnUrgentLetter>False</pauseOnUrgentLetter></PrefsData>')

if ($SaveFile) {
    if (-not (Test-Path -LiteralPath $SaveFile)) { throw "Save file not found: $SaveFile" }
    $savesDir = Join-Path $runtime.Profile 'Saves'
    New-Item -ItemType Directory -Path $savesDir -Force | Out-Null
    Copy-Item -LiteralPath $SaveFile -Destination (Join-Path $savesDir 'CaptureSave.rws') -Force
}

$mainOutput = Join-Path $runtime.Game 'Mods/Main/Assemblies/'
dotnet build (Join-Path $repository 'Source/Helodrace/Helodrace.csproj') -p:IntermediateOutputPath=obj/RaidAI/ ("-p:OutputPath=" + $mainOutput) -v:minimal
if ($LASTEXITCODE -ne 0) { throw 'Main build failed.' }
dotnet build (Join-Path $PSScriptRoot 'RaidAI.csproj') ("-p:OutputPath=" + (Join-Path $checks 'Assemblies/')) ("-p:HelodAssembly=" + (Join-Path $mainOutput 'Helodrace.dll')) -v:minimal
if ($LASTEXITCODE -ne 0) { throw 'Raid AI checks build failed.' }

$outDir = if ($OutputDir) { [IO.Path]::GetFullPath($OutputDir).TrimEnd('\') } else { $runtime.Evidence }
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$inv = [Globalization.CultureInfo]::InvariantCulture
$argsList = @(
    ('-hdRaidRecord=' + $outDir),
    ('-hdRaidRecordMode=' + $Mode),
    ('-hdRaidRecordScenario=' + $Scenario),
    ('-hdRaidRecordStrategy=' + $Strategy),
    ('-hdRaidRecordTicks=' + $Ticks),
    ('-hdRaidRecordSpeed=' + $Speed),
    ('-hdRaidRecordOverlay=' + $(if ($NoOverlay) { 'false' } else { 'true' })),
    ('-hdRaidRecordFollow=' + $(if ($NoFollow) { 'false' } else { 'true' })),
    ('-hdRaidRecordFrames=' + $(if ($NoVideo) { 'false' } else { 'true' })),
    ('-hdRaidRecordWidth=' + $Width),
    ('-hdRaidRecordHeight=' + $Height),
    ('-hdRaidRecordFrameInterval=' + [Math]::Max(1, $FrameInterval)),
    ('-hdRaidRecordFps=' + $Fps),
    ('-hdRaidRecordZoom=' + $Zoom.ToString($inv)),
    '-hdTacticalEngine=doctrine'
)
if ($SaveFile) { $argsList += '-hdRaidRecordSave=CaptureSave' }

# The analysis turns ticks into video positions with these.
[ordered]@{
    captured = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); commit = (& git -C $repository rev-parse --short HEAD); sourceChanged = [bool](& git -C $repository status --porcelain -- Source)
    mode = $Mode; scenario = $Scenario; strategy = $Strategy; ticks = $Ticks; save = $SaveFile; gameVersion = $runtime.Version
    fps = $Fps; frameInterval = [Math]::Max(1, $FrameInterval); width = $Width; height = $Height; zoom = $Zoom
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $outDir 'meta.json') -Encoding utf8NoBOM

$completeFile = Join-Path $outDir 'complete.txt'
$process = Start-Game17Runtime -Runtime $runtime -Arguments $argsList -ResultFile $completeFile -CompletionPattern '(?m)^COMPLETE\r?$'
# 1080p PNG capture slows the host; scale the timeout with the capture length.
$timeout = [Math]::Max(900, [int]($Ticks / 2))
try {
    Wait-Game17Runtime -Runtime $runtime -Process $process -TimeoutSeconds $timeout
} finally {
    $engineLog = Join-Path $runtime.Evidence 'engine.log'
    if ($OutputDir -and (Test-Path -LiteralPath $engineLog)) { Copy-Item -LiteralPath $engineLog -Destination (Join-Path $outDir 'engine.log') -Force }
}

$videoFile = Join-Path $outDir 'combat.mp4'
$framesDir = Join-Path $outDir 'frames'
$ffmpegPath = if ($NoVideo) { $null } else { Resolve-Ffmpeg }
if (-not $NoVideo -and $ffmpegPath -and (Test-Path -LiteralPath $framesDir)) {
    $pngCount = (Get-ChildItem -LiteralPath $framesDir -Filter 'f_*.png' | Measure-Object).Count
    if ($pngCount -gt 0) {
        Write-Host "Encoding $pngCount frames (${Width}x${Height}) at ${Fps} fps, crf $Crf -> $videoFile"
        $ffmpegLog = Join-Path $outDir 'ffmpeg.log'
        $pattern = Join-Path $framesDir 'f_%05d.png'
        $ffProc = Start-Process -FilePath $ffmpegPath -ArgumentList @('-y','-framerate',"$Fps",'-i',$pattern,'-c:v','libx264','-preset','fast','-crf',"$Crf",'-pix_fmt','yuv420p','-movflags','+faststart',$videoFile) -NoNewWindow -Wait -PassThru -RedirectStandardError $ffmpegLog
        if ($ffProc.ExitCode -eq 0 -and -not $KeepFrames) {
            Remove-Item -LiteralPath $framesDir -Recurse -Force
        }
    }
}

& (Join-Path $PSScriptRoot 'Start-CombatAnalysis.ps1') -CaptureDir $outDir

Write-Host "=== CAPTURE COMPLETE ==="
Write-Host "Report : $(Join-Path $outDir 'report.md')"
Write-Host "Analysis: $(Join-Path $outDir 'analysis.md')"
Write-Host "Replay : $(Join-Path $outDir 'replay.html')"
if (Test-Path -LiteralPath $videoFile) {
    $mb = [Math]::Round((Get-Item -LiteralPath $videoFile).Length / 1MB, 2)
    Write-Host "Video  : $videoFile ($mb MB)"
}
Get-Content (Join-Path $outDir 'report.md')
