# Builds every RimWorld layer of both variants, side by side. Usage: pwsh sprites.ps1 [-Colour tan|base] [-Temp folder]
param([string]$Colour = 'tan', [string]$Temp = (Join-Path ([IO.Path]::GetTempPath()) 'm2a4_layers'))
$here = $PSScriptRoot
'', '_full' | ForEach-Object -Parallel {
    $ErrorActionPreference = 'Stop'; $dir = Join-Path $using:Temp "$using:Colour$_"
    & 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' -b --factory-startup -P "$using:here\sprite_render.py" -- "$using:here\model\m2a4_$using:Colour$_.glb" $dir | Out-Null
    python "$using:here\sprite_compose.py" $dir "$using:here\sprite\$using:Colour" "m2a4$_"
    python "$using:here\verify_layers.py" $dir
}
