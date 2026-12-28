# Puts the finished models into the game: layers of both variants (after build_model.py and wrecks.ps1), then game_export.py.
# Usage: pwsh game.ps1 [-Temp folder] [-Mod Helodrace-LobosArsenal]
param([string]$Temp = (Join-Path ([IO.Path]::GetTempPath()) 'm2a4_game'), [string]$Mod = (Join-Path $PSScriptRoot '..\..\..\Helodrace-LobosArsenal'))
$here = $PSScriptRoot; $blender = 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe'; $ErrorActionPreference = 'Stop'
'm2a4_tan', 'm2a4_tan_full' | ForEach-Object -Parallel { & $using:blender -b --factory-startup -P "$using:here\sprite_render.py" -- "$using:here\model\$_.glb" (Join-Path $using:Temp $_) --game | Select-String 'Error' }
python "$here\game_export.py" $Temp ([IO.Path]::GetFullPath($Mod))
if ($LASTEXITCODE -ne 0) { throw 'Export failed.' }
Write-Output "Look at $Temp\export.png"
