# Cost of the doctrine raid AI against a vanilla raid of the same 24 pawns (N2R).
# Run once per engine with fresh runtime roots, then compare DoSingleTick ms/tick in the captures.
# -Platoon: one 40-man Marine rifle platoon against six defenders instead (Step 8 platoon scale).
# -Platoon1945: one 41-man 1945 rifle platoon against six defenders instead (Step 12).
param([Parameter(Mandatory)][string]$RuntimeRoot,[ValidateSet('doctrine','vanilla')][string]$Engine='doctrine',[switch]$Platoon,[switch]$Platoon1945)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../Game17Runtime.ps1')
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$runtime=New-Game17Runtime -RuntimeRoot $RuntimeRoot -ExtraPackageIds @('helodrace.tests.raidai')
$checks=Join-Path $runtime.Game 'Mods/RaidAIChecks'
New-Item -ItemType Directory -Path (Join-Path $checks 'About') -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $checks 'About/About.xml'),'<ModMetaData><name>Raid AI checks</name><author>Helodrace tests</author><packageId>helodrace.tests.raidai</packageId><supportedVersions><li>1.7</li></supportedVersions><loadAfter><li>BlueBackedFish.Helodrace.Main</li></loadAfter></ModMetaData>')
$mainOutput=Join-Path $runtime.Game 'Mods/Main/Assemblies/'
dotnet build (Join-Path $repository 'Source/Helodrace/Helodrace.csproj') -p:IntermediateOutputPath=obj/RaidAI/ ("-p:OutputPath="+$mainOutput) -v:minimal
if($LASTEXITCODE -ne 0){throw 'Main build failed.'}
dotnet build (Join-Path $PSScriptRoot 'RaidAI.csproj') ("-p:OutputPath="+(Join-Path $checks 'Assemblies/')) ("-p:HelodAssembly="+(Join-Path $mainOutput 'Helodrace.dll')) -v:minimal
if($LASTEXITCODE -ne 0){throw 'Raid AI checks build failed.'}
$profiles=Join-Path $runtime.Evidence 'profiles'
$arguments=@(('-hdRaidAIProfile='+$runtime.Evidence),('-hdTacticalEngine='+$Engine),('-hdMethodProfile='+$profiles))
if($Platoon1945){$arguments+='-hdRaidAIPlatoon1945'}elseif($Platoon){$arguments+='-hdRaidAIPlatoon'}
$process=Start-Game17Runtime -Runtime $runtime -Arguments $arguments -EnableMethodProfile -ResultFile (Join-Path $runtime.Evidence 'profile.txt') -CompletionPattern '(?m)^COMPLETE\r?$'
Wait-Game17Runtime -Runtime $runtime -Process $process -TimeoutSeconds 900
$capture=Get-ChildItem -LiteralPath $profiles -Filter 'capture-*.json' | Sort-Object LastWriteTime | Select-Object -Last 1
$json=Get-Content -LiteralPath $capture.FullName -Raw | ConvertFrom-Json
$ticks=$json.endTick-$json.startTick
$rows=foreach($m in $json.methods){ if($m.calls -gt 0){ [pscustomobject]@{method=$m.method; calls=$m.calls; msPerTick=[Math]::Round($m.inclusiveMs/$ticks,4); cpuMs=$m.threadCpuMs; refPerTick=$m.referencePercentPerTick} } }
$summary=[pscustomobject]@{engine=$Engine; platoon=[bool]$Platoon; platoon1945=[bool]$Platoon1945; ticks=$ticks; complete=$json.complete; wallSeconds=$json.wallSeconds; mainThreadWindowCpuMs=$json.mainThreadWindowCpuMs; methods=@($rows | Sort-Object msPerTick -Descending | Select-Object -First 12)}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $runtime.Evidence 'summary.json') -Encoding UTF8
$summary | ConvertTo-Json -Depth 4
