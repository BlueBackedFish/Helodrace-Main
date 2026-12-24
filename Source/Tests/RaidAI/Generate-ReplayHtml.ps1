# Builds a self-contained interactive 2D tactical replay (replay-template.html) from a CombatRecorder output folder.
# analysis.json (Source/Tests/RaidAIAnalysis) adds the issue list, combat.mp4 the video beside the map.
param([Parameter(Mandatory)][string]$CaptureDir)
$ErrorActionPreference = 'Stop'

function Read-Text([string]$name, [string]$other) {
    $path = Join-Path $CaptureDir $name
    if (Test-Path -LiteralPath $path) { [IO.File]::ReadAllText($path) } else { $other }
}
function Read-Lines([string]$name) {
    '[' + (([IO.File]::ReadAllLines((Join-Path $CaptureDir $name)) | Where-Object { $_.Trim() }) -join ",`n") + ']'
}
$video = if (Test-Path -LiteralPath (Join-Path $CaptureDir 'combat.mp4')) { '"combat.mp4"' } else { 'null' }
$data = '{"map":' + (Read-Text 'map.json' '{}') + ',"frames":' + (Read-Lines 'frames.jsonl') + ',"events":' + (Read-Lines 'events.jsonl') +
    ',"issues":' + (Read-Text 'analysis.json' '[]') + ',"video":' + $video + ',"report":' + (ConvertTo-Json -InputObject (Read-Text 'report.md' '')) + '}'
# "</" would end the script element.
$html = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'replay-template.html')).Replace('/*DATA*/null', $data.Replace('</', '<\/'))
[IO.File]::WriteAllText((Join-Path $CaptureDir 'replay.html'), $html, [Text.UTF8Encoding]::new($false))
Write-Host "Generated replay.html in $CaptureDir"
