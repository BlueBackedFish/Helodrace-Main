# Builds the wrecks of both variants (after build_model.py) and their RimWorld layers. Usage: pwsh wrecks.ps1 [-Temp folder]
param([string]$Temp = (Join-Path ([IO.Path]::GetTempPath()) 'm2a4_wrecks'))
$here = $PSScriptRoot; $blender = 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe'; $ErrorActionPreference = 'Stop'
'', '_full' | ForEach-Object -Parallel {
    $v = $_; $here = $using:here; $blender = $using:blender; $Temp = $using:Temp; & $blender -b --factory-startup -P "$here\build_wreck.py" -- "m2a4_tan$v" | Select-String 'BUILT|Error'
    'burnt', 'blown' | ForEach-Object -Parallel { & $using:blender -b --factory-startup -P "$using:here\wreck_render.py" -- "$using:here\model\m2a4_tan$($using:v)_$_.glb" (Join-Path $using:Temp "m2a4$($using:v)_$_") | Select-String 'Error' }
}
python "$here\wreck_compose.py" $Temp "$here\sprite\tan\wreck"
