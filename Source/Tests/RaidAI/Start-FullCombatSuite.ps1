# Runs Start-CombatCapture.ps1 once per (scenario x raid mode), one RimWorld instance at a time, and archives every
# capture (video, JSONL logs, report, replay) under <ArchiveRoot>\<yyyyMMdd_HHmmss>_<Label>\<scenario>_<mode>\, then
# writes suite_summary.md with a per-run comparison table and every run's scenario setup and detected anomalies, and
# issues.md with the movement analysis of every run against the last suite (kept in <ArchiveRoot>\history.tsv).
param(
    [string]$ArchiveRoot = 'H:\Helodrace-RaidAI-Captures',
    [string]$SaveFile = 'H:\Helodrace-RaidAI-Captures\_saves\SimColony_sanitized.rws',
    [string[]]$Modes = @('1945', 'marine'),
    [ValidateSet('default','notrap','encounter')][string[]]$Scenarios = @('notrap', 'encounter'),
    # The vanilla raid strategy of every run.
    [ValidateSet('ImmediateAttack','ImmediateAttackSappers','ImmediateAttackBreaching')][string]$Strategy = 'ImmediateAttack',
    # 0: per scenario (-NotrapTicks / -EncounterTicks / -DefaultTicks); above 0: every run.
    [int]$Ticks = 0,
    [int]$NotrapTicks = 4800,
    [int]$EncounterTicks = 3600,
    [int]$DefaultTicks = 3600,
    [int]$Width = 1920,
    [int]$Height = 1080,
    [int]$FrameInterval = 5,
    [int]$Fps = 24,
    [int]$Crf = 18,
    [float]$Zoom = 24,
    [string]$Label = 'suite',
    [switch]$NoVideo
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CombatCaptureTools.ps1')

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$capture = Join-Path $PSScriptRoot 'Start-CombatCapture.ps1'
$suiteDir = Join-Path $ArchiveRoot ("$(Get-Date -Format 'yyyyMMdd_HHmmss')_$Label")
New-Item -ItemType Directory -Path $suiteDir -Force | Out-Null
$commit = (& git -C $repo rev-parse --short HEAD).Trim()
$dirty = [bool](& git -C $repo status --porcelain -- Source)
Write-Host "=== RaidAI combat suite -> $suiteDir ==="

$results = [Collections.Generic.List[object]]::new()
foreach ($s in $Scenarios) {
    foreach ($m in $Modes) {
        $run = "${s}_$m"
        $modeOut = Join-Path $suiteDir $run
        $rtRoot = Join-Path $repo ".codex-staging\raidai-suite-$(Get-Date -Format 'yyyyMMddHHmmss')-$run"
        $started = Get-Date
        $status = 'OK'
        $runTicks = 0
        Write-Host "--- Scenario $s / mode $m (runtime $rtRoot) ---"
        try {
            $runTicks = if ($Ticks -gt 0) { $Ticks } elseif ($s -eq 'notrap') { $NotrapTicks } elseif ($s -eq 'encounter') { $EncounterTicks } else { $DefaultTicks }
            & $capture -RuntimeRoot $rtRoot -OutputDir $modeOut -SaveFile $SaveFile -Mode $m -Scenario $s -Strategy $Strategy -Ticks $runTicks `
                -Width $Width -Height $Height -FrameInterval $FrameInterval -Fps $Fps -Crf $Crf -Zoom $Zoom -NoVideo:$NoVideo
        } catch {
            $status = "FAILED: $($_.Exception.Message)"
            Write-Warning "Run $run failed: $($_.Exception.Message)"
        }
        $results.Add([pscustomobject]@{ Scenario = $s; Mode = $m; Run = $run; Out = $modeOut; Status = $status; Ticks = $runTicks; Minutes = ((Get-Date) - $started).TotalMinutes })
    }
}

function Get-ReportValue([string]$text, [string]$pattern, [int]$group = 1) {
    $match = [regex]::Match($text, $pattern)
    if ($match.Success) { $match.Groups[$group].Value } else { '?' }
}

function Get-Triple([string]$text, [string]$side) {
    $match = [regex]::Match($text, "\*\*$side\*\*: (\d+) spawned, (\d+) downed, (\d+) killed")
    if ($match.Success) { "$($match.Groups[1])/$($match.Groups[2])/$($match.Groups[3])" } else { '?' }
}

$inv = [Globalization.CultureInfo]::InvariantCulture
$sb = [Text.StringBuilder]::new()
$null = $sb.AppendLine("# RaidAI Combat Suite: $Label")
$null = $sb.AppendLine()
$null = $sb.AppendLine("- **Generated**: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$null = $sb.AppendLine("- **Commit**: ``$commit``$(if ($dirty) { ' (Source has uncommitted changes)' })")
$null = $sb.AppendLine("- **Save**: ``$SaveFile``")
$null = $sb.AppendLine("- **Video**: $(if ($NoVideo) { 'disabled' } else { "${Width}x${Height}, every ${FrameInterval}t, $Fps fps, crf $Crf, zoom $($Zoom.ToString($inv))" })")
$null = $sb.AppendLine("- **Scenarios x modes**: $($Scenarios -join ', ') x $($Modes -join ', ')")
$null = $sb.AppendLine("- **Raid strategy**: ``$Strategy``")
$null = $sb.AppendLine("- **Ticks per run**: $(if ($Ticks -gt 0) { $Ticks } else { "notrap $NotrapTicks, encounter $EncounterTicks, default $DefaultTicks" })")
$null = $sb.AppendLine()
$null = $sb.AppendLine('| Scenario | Mode | Ticks | Status | Video (MB) | Raiders (spawn/down/dead) | Colonists (spawn/down/dead) | Breach Tool | Wall Bash (Melee/Mine) | Stack-Up (F/P/E/B) | Spread (Avg/Peak) | U-Turns | Wall Splits | Approach Stack-Ups | Tile Stack (frames/peak/held) | Reflexes | Grenades | Anomalies | Links |')
$null = $sb.AppendLine('|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|')

$anomalySections = [Text.StringBuilder]::new()
foreach ($r in $results) {
    $reportPath = Join-Path $r.Out 'report.md'
    $videoPath = Join-Path $r.Out 'combat.mp4'
    $report = if (Test-Path -LiteralPath $reportPath) { Get-Content -LiteralPath $reportPath -Raw -Encoding UTF8 } else { '' }
    $videoMb = if (Test-Path -LiteralPath $videoPath) { [Math]::Round((Get-Item -LiteralPath $videoPath).Length / 1MB, 2).ToString($inv) } else { '-' }
    $raiders = Get-Triple $report 'Raiders'
    $colonists = Get-Triple $report 'Colonists'
    $breach = Get-ReportValue $report 'HD_SledgehammerBreach` starts = \*\*(\d+)\*\*'
    $melee = Get-ReportValue $report '`AttackMelee` wall = (\d+)'
    $mine = Get-ReportValue $report '`Mine` wall = (\d+)'
    $stack = '?'
    $sm = [regex]::Match($report, 'StackUp Forming=(\d+), Prep=(\d+), Execute=(\d+), Breached=(\d+)')
    if ($sm.Success) { $stack = "$($sm.Groups[1])/$($sm.Groups[2])/$($sm.Groups[3])/$($sm.Groups[4])" }
    $avgSpread = Get-ReportValue $report 'AvgSpread = \*\*([\d.]+)\*\*'
    $peakSpread = Get-ReportValue $report 'PeakSpread = \*\*([\d.]+)\*\*'
    $uTurns = Get-ReportValue $report 'U-Turns = \*\*(\d+)\*\*'
    $splits = Get-ReportValue $report 'Multi-wall splits = \*\*(\d+)\*\*'
    $approach = Get-ReportValue $report 'Approach stack-ups = \*\*(\d+)\*\*'
    $tileFrames = Get-ReportValue $report 'Same-Tile Stack \(frames / peak\)\*\*: \*\*(\d+)\*\*'
    $tilePeak = Get-ReportValue $report 'Same-Tile Stack \(frames / peak\)\*\*: \*\*\d+\*\* / \*\*(\d+)\*\*'
    $tileHeld = Get-ReportValue $report 'piles held \d+t\+ = \*\*(\d+)\*\*'
    $reflex = Get-ReportValue $report 'Reflex decisions = \*\*(\d+)\*\*'
    $grenades = Get-ReportValue $report 'Grenade throws = \*\*(\d+)\*\*'
    $anomalyCount = Get-ReportValue $report '## Detected Anomalies \((\d+)\)'
    $links = @()
    foreach ($f in @('combat.mp4', 'replay.html', 'analysis.md', 'report.md')) {
        if (Test-Path -LiteralPath (Join-Path $r.Out $f)) { $links += "[$f]($($r.Run)/$f)" }
    }
    $null = $sb.AppendLine("| ``$($r.Scenario)`` | ``$($r.Mode)`` | $($r.Ticks) | $($r.Status) | $videoMb | $raiders | $colonists | $breach | $melee/$mine | $stack | $avgSpread/$peakSpread | $uTurns | $splits | $approach | $tileFrames/$tilePeak/$tileHeld | $reflex | $grenades | $anomalyCount | $($links -join ' · ') |")

    $null = $anomalySections.AppendLine()
    $setup = [regex]::Match($report, '(?ms)^## Scenario Setup\r?\n(.*?)(?=^## |\z)')
    if ($setup.Success) {
        $null = $anomalySections.AppendLine("## ``$($r.Run)``: Scenario Setup")
        $null = $anomalySections.AppendLine($setup.Groups[1].Value.TrimEnd())
        $null = $anomalySections.AppendLine()
    }
    $null = $anomalySections.AppendLine("## ``$($r.Run)``: Detected Anomalies")
    $section = [regex]::Match($report, '(?ms)^## Detected Anomalies[^\r\n]*\r?\n(.*?)(?=^## |\z)')
    if ($section.Success) { $null = $anomalySections.AppendLine($section.Groups[1].Value.TrimEnd()) }
    else { $null = $anomalySections.AppendLine("- report.md missing ($($r.Status)).") }
}

$null = $sb.AppendLine()
$null = $sb.Append($anomalySections.ToString())
$summaryPath = Join-Path $suiteDir 'suite_summary.md'
[IO.File]::WriteAllText($summaryPath, $sb.ToString(), [Text.UTF8Encoding]::new($false))

Invoke-CombatAnalysis suite $suiteDir $commit

Write-Host "=== SUITE COMPLETE ==="
Write-Host "Issues : $(Join-Path $suiteDir 'issues.md')"
Write-Host "Summary: $summaryPath"
Get-Content -LiteralPath $summaryPath -Encoding UTF8
if ($results | Where-Object { $_.Status -ne 'OK' }) { throw "One or more runs failed; see $summaryPath" }
