# Renders the five views side by side, checks the layers and writes sprite/. Usage: pwsh sprites.ps1 [-Temp folder]
param([string]$Temp = (Join-Path ([IO.Path]::GetTempPath()) 'm1a2_layers'))
$ErrorActionPreference = 'Stop'; $here = $PSScriptRoot; $blender = 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe'
'north', 'east', 'south', 'west', 'top' | ForEach-Object -Parallel { & $using:blender -b --factory-startup --python-exit-code 1 -P "$using:here\sprite_render.py" -- $using:Temp $_ | Select-String 'Error|line ' } -ThrottleLimit 5
python "$here\verify_layers.py" $Temp; if ($LASTEXITCODE) { throw 'layers do not add up' }
python "$here\sprite_compose.py" $Temp "$here\sprite"; if ($LASTEXITCODE) { throw 'compose failed' }
python "$here\sprite_sheet.py" "$here\sprite"
