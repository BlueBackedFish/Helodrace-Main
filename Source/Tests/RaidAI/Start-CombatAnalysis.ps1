# Analyzes a finished combat capture without starting the game: finds stalls and unnatural movement, writes
# analysis.md, analysis.json and timeline/<pawn>.txt, cuts a clip per issue from combat.mp4 and rebuilds replay.html.
param(
    [Parameter(Mandatory)][string]$CaptureDir,
    # The most issues to cut a clip for, worst first; 0 for none.
    [int]$Clips = 12
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'CombatCaptureTools.ps1')
$CaptureDir = (Resolve-Path -LiteralPath $CaptureDir).Path
$video = Join-Path $CaptureDir 'combat.mp4'
$ffmpeg = if (Test-Path -LiteralPath $video) { Resolve-Ffmpeg } else { $null }

Invoke-CombatAnalysis analyze $CaptureDir $(if ($ffmpeg) { $Clips } else { 0 })

$clipDir = Join-Path $CaptureDir 'clips'
# Clips of an earlier analysis carry other issue numbers.
if (Test-Path -LiteralPath $clipDir) { Get-ChildItem -LiteralPath $clipDir -Filter '*.mp4' | Remove-Item }
$list = @(Get-Content -LiteralPath (Join-Path $CaptureDir 'clips.tsv') -Encoding UTF8 | Where-Object { $_ })
if ($ffmpeg -and $list.Count) {
    New-Item -ItemType Directory -Path $clipDir -Force | Out-Null
    foreach ($line in $list) {
        $name, $from, $length = $line -split "`t"
        # Half speed: the capture plays at twice the game's normal speed.
        & $ffmpeg -v error -y -ss $from -t $length -i $video -vf 'setpts=2*PTS' -c:v libx264 -preset fast -crf 20 -pix_fmt yuv420p -an (Join-Path $clipDir $name)
        if ($LASTEXITCODE -ne 0) { throw "ffmpeg could not cut $name" }
    }
    Write-Host "Cut $($list.Count) clips -> $clipDir"
}
& (Join-Path $PSScriptRoot 'Generate-ReplayHtml.ps1') -CaptureDir $CaptureDir
