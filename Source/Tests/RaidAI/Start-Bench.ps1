# The fast test bench: one RimWorld process runs many raid fights one after another at full speed, without video.
#   Start-Bench.ps1 -Label base                              the four raids on the colony save, with a snapshot every 600 ticks
#   Start-Bench.ps1 -Label fix -From <bench folder>          every snapshot of those fights again, with the code as it is now
#   Start-Bench.ps1 -Label fix -From <folder> -At 1800 -Seeds a,b,c   one moment, three different courses from there
# Every fight is written like a capture (frames, events, moves, report, analysis); bench.md lists speed and issues, and for
# a snapshot how closely the fight followed the original.
param(
    [string]$Label = 'bench',
    # A folder of an earlier bench: its snapshots are the cases. Without it, raids are started on -SaveFile.
    [string]$From,
    # Only the fights matching these patterns (scenario_mode) and, with -From, the snapshots at these ticks.
    [string[]]$Runs = @('*'),
    [string[]]$At = @(),
    [string[]]$Scenarios = @('notrap', 'encounter'),
    [string[]]$Modes = @('1945', 'marine'),
    # Each case once per seed. Without seeds a snapshot goes on with the random state it was taken with.
    [string[]]$Seeds = @(''),
    # The same case several times: runs of one snapshot with one code must agree.
    [int]$Repeat = 1,
    [int]$Ticks = 0,
    # Take a snapshot every so many ticks; 0 for none. Default: 600 for new raids, none for snapshots.
    [int]$SnapshotEvery = -1,
    [string]$SaveFile = 'H:\Helodrace-RaidAI-Captures\_saves\SimColony_sanitized.rws',
    [string]$OutputRoot = 'H:\Helodrace-RaidAI-Captures\_bench',
    # A Helodrace.dll built already, in place of building the working copy (while other work leaves it unbuildable).
    [string]$MainAssembly,
    [switch]$NoAnalysis,
    [switch]$Headless,
    # Fight on from every snapshot right after the raids it was taken in, in the same game: does a snapshot go on like the original?
    [switch]$Replay,
    # Log who draws random numbers for so many ticks after -TraceFrom (draws.txt) and what every pawn does (pawns.txt), to find what makes two runs differ. Slow.
    [int]$TraceRandom = 0,
    [int]$TraceFrom = 0
)
$ErrorActionPreference = 'Stop'
# 'a,b' arrives as one word from pwsh -File.
$Runs = $Runs -split ','; $Seeds = $Seeds -split ','; $Scenarios = $Scenarios -split ','; $Modes = $Modes -split ','; $At = [int[]]@($At -split ',' | Where-Object { $_ })
. (Join-Path $PSScriptRoot '../Game17Runtime.ps1')
. (Join-Path $PSScriptRoot 'CombatCaptureTools.ps1')
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$clock = [Diagnostics.Stopwatch]::StartNew()
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$out = Join-Path $OutputRoot "${stamp}_$Label"
if ($SnapshotEvery -lt 0) { $SnapshotEvery = if ($From) { 0 } else { 600 } }

$runtime = New-Game17Runtime -RuntimeRoot (Join-Path $repository ".codex-staging\raidai-bench-$stamp") -ExtraPackageIds @('helodrace.tests.raidai')
$saves = Join-Path $runtime.Profile 'Saves'
New-Item -ItemType Directory -Path $saves, $out -Force | Out-Null
$cases = [Collections.Generic.List[object]]::new()
if ($From) {
    $From = (Resolve-Path -LiteralPath $From).Path
    foreach ($run in Get-ChildItem -LiteralPath $From -Directory | Where-Object { $n = $_.Name; $Runs | Where-Object { $n -like $_ } }) {
        $meta = Get-Content -LiteralPath (Join-Path $run.FullName 'meta.json') -Raw | ConvertFrom-Json
        foreach ($state in Get-ChildItem -LiteralPath (Join-Path $run.FullName 'snapshots') -Filter '*.state.gz' -ErrorAction SilentlyContinue | Sort-Object Name) {
            $moment = $state.Name -replace '\.state\.gz$'
            $rel = [int]$moment.Substring(1)
            if ($At.Count -and $rel -notin $At) { continue }
            $save = "$($run.Name)-$moment"
            foreach ($seed in $Seeds) {
                # To the end of the original fight, unless told otherwise.
                $length = if ($Ticks) { $Ticks } else { [Math]::Max(60, $meta.ticks - $rel) }
                $cases.Add([pscustomobject]@{ Name = $save + $(if ($seed) { "-$seed" }); Save = (Join-Path $state.DirectoryName "$moment.rws.gz"); State = $state.FullName; Mode = $meta.mode; Scenario = $meta.scenario; Seed = $seed; Ticks = $length; Original = $run.FullName })
            }
        }
    }
} else {
    Copy-Item -LiteralPath $SaveFile -Destination (Join-Path $saves 'Colony.rws')
    foreach ($s in $Scenarios) { foreach ($m in $Modes) { foreach ($seed in $Seeds) {
        $name = "${s}_$m"
        if (-not ($Runs | Where-Object { $name -like $_ })) { continue }
        $length = if ($Ticks) { $Ticks } elseif ($s -eq 'notrap') { 4800 } else { 3600 }
        $cases.Add([pscustomobject]@{ Name = $name + $(if ($seed) { "-$seed" }); Save = 'Colony'; State = ''; Mode = $m; Scenario = $s; Seed = $seed; Ticks = $length; Original = '' })
    } } }
}
if (-not $cases.Count) { throw 'No case matches.' }
foreach ($c in @($cases)) {
    for ($i = 2; $i -le $Repeat; $i++) { $copy = $c.PSObject.Copy(); $copy.Name += "-run$i"; $cases.Add($copy) }
}

if ($Replay -and $SnapshotEvery -gt 0) {
    foreach ($c in @($cases | Where-Object { -not $_.State })) {
        $folder = Join-Path $out $c.Name
        for ($rel = $SnapshotEvery; $rel -lt $c.Ticks; $rel += $SnapshotEvery) {
            $moment = 't{0:00000}' -f $rel
            if ($At.Count -and $rel -notin $At) { continue }
            $cases.Add([pscustomobject]@{ Name = "$($c.Name)-$moment"; Save = (Join-Path $folder "snapshots\$moment.rws.gz"); State = (Join-Path $folder "snapshots\$moment.state.gz"); Mode = $c.Mode; Scenario = $c.Scenario; Seed = ''; Ticks = $c.Ticks - $rel; Original = $folder })
        }
    }
}

$checks = Join-Path $runtime.Game 'Mods/RaidAIChecks'
New-Item -ItemType Directory -Path (Join-Path $checks 'About') -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $checks 'About/About.xml'), '<ModMetaData><name>Raid AI checks</name><author>Helodrace tests</author><packageId>helodrace.tests.raidai</packageId><supportedVersions><li>1.7</li></supportedVersions><loadAfter><li>BlueBackedFish.Helodrace.Main</li></loadAfter></ModMetaData>')
$mainOutput = Join-Path $runtime.Game 'Mods/Main/Assemblies/'
if ($MainAssembly) { Copy-Item -LiteralPath $MainAssembly -Destination (Join-Path $mainOutput 'Helodrace.dll') -Force }
else {
    dotnet build (Join-Path $repository 'Source/Helodrace/Helodrace.csproj') -p:IntermediateOutputPath=obj/RaidAI/ ("-p:OutputPath=" + $mainOutput) -v:quiet -nologo
    if ($LASTEXITCODE -ne 0) { throw 'Main build failed.' }
}
dotnet build (Join-Path $PSScriptRoot 'RaidAI.csproj') ("-p:OutputPath=" + (Join-Path $checks 'Assemblies/')) ("-p:HelodAssembly=" + (Join-Path $mainOutput 'Helodrace.dll')) -v:quiet -nologo
if ($LASTEXITCODE -ne 0) { throw 'Raid AI checks build failed.' }

$commit = (& git -C $repository rev-parse --short HEAD).Trim()
$changed = [bool](& git -C $repository status --porcelain -- Source)
$plan = foreach ($c in $cases) {
    $folder = Join-Path $out $c.Name
    New-Item -ItemType Directory -Path $folder | Out-Null
    [ordered]@{ captured = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'); commit = $commit; sourceChanged = $changed; mode = $c.Mode; scenario = $c.Scenario
        strategy = 'ImmediateAttack'; ticks = $c.Ticks; save = $c.Save; state = $c.State; seed = $c.Seed; original = $c.Original; gameVersion = $runtime.Version
        fps = 24; frameInterval = 5; width = 1920; height = 1080; zoom = 24 } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $folder 'meta.json') -Encoding utf8NoBOM
    "name=$($c.Name)|save=$($c.Save)|state=$($c.State)|seed=$($c.Seed)|snapshots=$(if ($c.State) { 0 } else { $SnapshotEvery })|traceRandom=$TraceRandom|traceFrom=$TraceFrom|hdRaidRecord=$folder|hdRaidRecordMode=$($c.Mode)|hdRaidRecordScenario=$($c.Scenario)|hdRaidRecordTicks=$($c.Ticks)|hdRaidRecordFrames=false|hdRaidRecordOverlay=false|hdRaidRecordFollow=false"
}
[IO.File]::WriteAllLines((Join-Path $out 'plan.txt'), [string[]]$plan)
$prepared = $clock.Elapsed.TotalSeconds
$benchFile = Join-Path $out 'bench.txt'
$process = Start-Game17Runtime -Runtime $runtime -Arguments @(('-hdRaidBench=' + $out), '-hdTacticalEngine=doctrine') -ResultFile $benchFile -SkipQuicktest -Headless:$Headless
$failure = $null
try { Wait-Game17Runtime -Runtime $runtime -Process $process -TimeoutSeconds ([Math]::Max(300, 60 * $cases.Count)) } catch { $failure = $_ }
$engineLog = Join-Path $runtime.Evidence 'engine.log'
if (Test-Path -LiteralPath $engineLog) { Copy-Item -LiteralPath $engineLog -Destination (Join-Path $out 'engine.log') }
$played = $clock.Elapsed.TotalSeconds

dotnet build (Join-Path $PSScriptRoot '../RaidAIAnalysis/RaidAIAnalysis.csproj') -v:quiet -nologo | Out-Host
$analyzer = (dotnet msbuild (Join-Path $PSScriptRoot '../RaidAIAnalysis/RaidAIAnalysis.csproj') -getProperty:TargetPath).Trim()
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$done = @($cases | Where-Object { Test-Path -LiteralPath (Join-Path $out "$($_.Name)/complete.txt") } | ForEach-Object { Join-Path $out $_.Name })
if (-not $NoAnalysis) { $done | ForEach-Object -ThrottleLimit 4 -Parallel { dotnet $using:analyzer analyze $_ 0 } | Out-Host }
$rows = foreach ($c in $cases) {
    $folder = Join-Path $out $c.Name
    if (-not (Test-Path -LiteralPath (Join-Path $folder 'complete.txt'))) { "| ``$($c.Name)`` | not finished | | |"; continue }
    $issues = '-'
    if (-not $NoAnalysis) {
        $issues = @(Get-Content -LiteralPath (Join-Path $folder 'analysis.json') -Raw | ConvertFrom-Json).Count
    }
    $followed = if ($c.Original) { dotnet $analyzer compare $c.Original $folder } else { '-' }
    $speed = (Select-String -LiteralPath $benchFile -Pattern ('^DONE ' + [regex]::Escape($c.Name) + ': (.*)$')).Matches.Groups[1].Value
    "| ``$($c.Name)`` | $speed | $issues | $followed |"
}
# An exception in the raid AI ends that tick's work for every squad; a run with one shows nothing about behaviour.
$broken = @(Select-String -LiteralPath (Join-Path $out 'engine.log') -Pattern '^   at Helodrace\.RaidAI\.' -ErrorAction SilentlyContinue)
$text = @("# Raid AI bench: $Label", '', "- **Commit**: ``$commit``$(if ($changed) { ' (Source has uncommitted changes)' })", "- **From**: $(if ($From) { $From } else { $SaveFile })",
    ('- **Time**: {0:0}s preparing and building, {1:0}s in the game, {2:0}s analysis' -f $prepared, ($played - $prepared), ($clock.Elapsed.TotalSeconds - $played)), '',
    '| Fight | Run | Issues | Against the original |', '|---|---|---|---|') + $rows
[IO.File]::WriteAllLines((Join-Path $out 'bench.md'), [string[]]$text)
$text
Write-Host "Bench: $out"
if ($broken.Count) { Write-Host "RAID AI EXCEPTIONS, first at engine.log line $($broken[0].LineNumber): $($broken[0].Line.Trim())" }
if ($failure) { throw $failure }
if (Select-String -LiteralPath $benchFile -Pattern '^FAIL ' -Quiet) { throw "A case failed; see $benchFile" }
