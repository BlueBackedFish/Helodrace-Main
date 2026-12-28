# Renders the views side by side, checks the layers and writes sprite/. Usage: pwsh sprites.ps1 [-Temp folder] [-Views north,top] [-Share kits]     Views and Share: only what has changed; the rest is taken from the folder
param([string]$Temp = (Join-Path ([IO.Path]::GetTempPath()) 'm1a2_layers'), [string[]]$Views = @('north', 'east', 'south', 'west', 'top'), [string[]]$Share = @('base', 'kits'))
$ErrorActionPreference = 'Stop'; $here = $PSScriptRoot; $blender = 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe'
$jobs = @(foreach ($v in $Views) { foreach ($s in $Share) { [pscustomobject]@{ View = $v; Share = $s } } })
$failed = $jobs | ForEach-Object -Parallel { $log = & $using:blender -b --factory-startup --python-exit-code 1 -P "$using:here\sprite_render.py" -- $using:Temp $_.View $_.Share 2>&1; if ($LASTEXITCODE) { "$($_.View) $($_.Share)"; $log | Select-String 'Error|line ' | Out-Host } } -ThrottleLimit 8
if ($failed) { throw "render failed: $failed" }
python "$here\verify_layers.py" $Temp; if ($LASTEXITCODE) { throw 'layers do not add up' }
python "$here\sprite_compose.py" $Temp "$here\sprite"; if ($LASTEXITCODE) { throw 'compose failed' }
python "$here\sprite_sheet.py" "$here\sprite"; if ($LASTEXITCODE) { throw 'sheets failed' }
