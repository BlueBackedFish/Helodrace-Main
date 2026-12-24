# Shared by the combat capture scripts. Defines functions only.
function Resolve-Ffmpeg {
    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $wingetLinks = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links\ffmpeg.exe'
    if (Test-Path -LiteralPath $wingetLinks) { return $wingetLinks }
    $pkg = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages') -Recurse -Filter 'ffmpeg.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($pkg) { return $pkg.FullName }
    return $null
}

function Invoke-CombatAnalysis {
    dotnet run --project (Join-Path $PSScriptRoot '../RaidAIAnalysis/RaidAIAnalysis.csproj') -v q -- @args | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Combat analysis failed: $args" }
}

# Frames are PNG until they are encoded, a few MB each at 1080p.
function Assert-CaptureSpace([string]$Folder, [int]$Frames, [int]$Width, [int]$Height) {
    $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot([IO.Path]::GetFullPath($Folder)))
    if (-not $drive.IsReady) { throw "The capture drive $($drive.Name) is not available." }
    $needed = 2GB + [long]$Frames * $Width * $Height * 3
    if ($drive.AvailableFreeSpace -lt $needed) {
        throw ('{0} has {1:0.0} GB free; this capture may need {2:0.0} GB. Choose another folder or fewer ticks.' -f $drive.Name, ($drive.AvailableFreeSpace / 1GB), ($needed / 1GB))
    }
}
