# Runs Start-CombatCapture.ps1 once per raid mode (one RimWorld instance at a time) and archives every
# capture (video, JSONL logs, report, replay) under one timestamped suite folder, then writes suite_summary.md
# with a per-mode comparison table and every mode's detected anomalies.
param(
    [string]$ArchiveRoot = 'H:\Helodrace-RaidAI-Captures',
    [string]$SaveFile = 'C:\Users\human\.gemini\antigravity\brain\9bc419b8-a298-4bff-addc-0b2b22dd3164\scratch\sim\SimColony_sanitized.rws',
    [string[]]$Modes = @('1945', 'marine'),
    [int]$Ticks = 3600,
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

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$capture = Join-Path $PSScriptRoot 'Start-CombatCapture.ps1'
$suiteDir = Join-Path $ArchiveRoot ("$(Get-Date -Format 'yyyyMMdd_HHmmss')_$Label")
New-Item -ItemType Directory -Path $suiteDir -Force | Out-Null
$commit = (& git -C $repo rev-parse --short HEAD).Trim()
$dirty = [bool](& git -C $repo status --porcelain -- Source)
Write-Host "=== RaidAI combat suite -> $suiteDir ==="

$results = [Collections.Generic.List[object]]::new()
foreach ($m in $Modes) {
    $modeOut = Join-Path $suiteDir $m
    $rtRoot = Join-Path $repo ".codex-staging\raidai-suite-$(Get-Date -Format 'yyyyMMddHHmmss')-$m"
    $started = Get-Date
    $status = 'OK'
    Write-Host "--- Mode $m (runtime $rtRoot) ---"
    try {
        & $capture -RuntimeRoot $rtRoot -OutputDir $modeOut -SaveFile $SaveFile -Mode $m -Ticks $Ticks `
            -Width $Width -Height $Height -FrameInterval $FrameInterval -Fps $Fps -Crf $Crf -Zoom $Zoom -NoVideo:$NoVideo
    } catch {
        $status = "FAILED: $($_.Exception.Message)"
        Write-Warning "Mode $m failed: $($_.Exception.Message)"
    }
    $results.Add([pscustomobject]@{ Mode = $m; Out = $modeOut; Status = $status; Minutes = ((Get-Date) - $started).TotalMinutes })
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
$null = $sb.AppendLine("- **Ticks per mode**: $Ticks")
$null = $sb.AppendLine()
$null = $sb.AppendLine('| Mode | Status | Video (MB) | Raiders (spawn/down/dead) | Colonists (spawn/down/dead) | Breach Tool | Wall Bash (Melee/Mine) | Stack-Up (F/P/E/B) | Reflexes | Grenades | Anomalies | Links |')
$null = $sb.AppendLine('|---|---|---|---|---|---|---|---|---|---|---|---|')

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
    $reflex = Get-ReportValue $report 'Reflex decisions = \*\*(\d+)\*\*'
    $grenades = Get-ReportValue $report 'Grenade throws = \*\*(\d+)\*\*'
    $anomalyCount = Get-ReportValue $report '## Detected Anomalies \((\d+)\)'
    $links = @()
    foreach ($f in @('combat.mp4', 'replay.html', 'report.md')) {
        if (Test-Path -LiteralPath (Join-Path $r.Out $f)) { $links += "[$f]($($r.Mode)/$f)" }
    }
    $null = $sb.AppendLine("| ``$($r.Mode)`` | $($r.Status) | $videoMb | $raiders | $colonists | $breach | $melee/$mine | $stack | $reflex | $grenades | $anomalyCount | $($links -join ' · ') |")

    $null = $anomalySections.AppendLine()
    $null = $anomalySections.AppendLine("## ``$($r.Mode)``: Detected Anomalies")
    $section = [regex]::Match($report, '(?ms)^## Detected Anomalies[^\r\n]*\r?\n(.*?)(?=^## |\z)')
    if ($section.Success) { $null = $anomalySections.AppendLine($section.Groups[1].Value.TrimEnd()) }
    else { $null = $anomalySections.AppendLine("- report.md missing ($($r.Status)).") }
}

$null = $sb.AppendLine()
$null = $sb.Append($anomalySections.ToString())
$summaryPath = Join-Path $suiteDir 'suite_summary.md'
[IO.File]::WriteAllText($summaryPath, $sb.ToString(), [Text.UTF8Encoding]::new($false))

Write-Host "=== SUITE COMPLETE ==="
Write-Host "Summary: $summaryPath"
Get-Content -LiteralPath $summaryPath -Encoding UTF8
if ($results | Where-Object { $_.Status -ne 'OK' }) { throw "One or more modes failed; see $summaryPath" }
