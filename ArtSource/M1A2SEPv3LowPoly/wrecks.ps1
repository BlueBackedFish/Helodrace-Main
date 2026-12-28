# Builds the two wrecks, checks them, renders them and writes sprite/wreck and the wreck previews. Usage: pwsh wrecks.ps1 [-Temp folder] [-State blown]     Run build_model.py first
param([string]$Temp = (Join-Path ([IO.Path]::GetTempPath()) 'm1a2_wrecks'), [string[]]$State = @('burnt', 'blown'))
$ErrorActionPreference = 'Stop'; $here = $PSScriptRoot; $blender = 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe'
function Invoke-All([string]$Script, [object[]]$Jobs) {
    $done = $Jobs | ForEach-Object -Parallel { $rest = @($_.Rest); $log = & $using:blender -b --factory-startup --python-exit-code 1 -P "$using:here\$using:Script" -- @rest 2>&1; [pscustomobject]@{ Name = "$rest"; Bad = $LASTEXITCODE; Log = @($log | Select-String '^OK|^   middle|^BUILT|Error|line ' | ForEach-Object Line) } } -ThrottleLimit 6
    $done | ForEach-Object { $_.Log }; $bad = @($done | Where-Object Bad); if ($bad) { throw "$Script failed: $($bad.Name -join '; ')" }
}
$both = $State | ForEach-Object { [pscustomobject]@{ Rest = @($_) } }
Invoke-All 'build_wreck.py' $both
Invoke-All 'verify_wreck.py' $both
Invoke-All 'wreck_render.py' @(foreach ($s in $State) { foreach ($v in 'north,east', 'south,west', 'top') { [pscustomobject]@{ Rest = @($Temp, $s, $v) } } })
python "$here\wreck_compose.py" $Temp "$here\sprite\wreck"; if ($LASTEXITCODE) { throw 'compose failed' }
