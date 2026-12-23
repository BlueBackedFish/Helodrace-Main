# Films every disease or drug condition, the body motion with a rifle, or the special jobs, in an isolated RimWorld 1.7 with Facial Animation, using the built mod assemblies as they are.
# Output: frames/, scenes.txt and checks.txt in the runtime's Evidence folder.
param([Parameter(Mandatory)][string]$RuntimeRoot,
    [ValidateSet('disease','drug','body','work','illness','effect','perf')][string]$Set='disease',
    [string]$Only,
    [string]$FacialRoot='C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\1635901197')
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../Game17Runtime.ps1')
$runtime=New-Game17Runtime -RuntimeRoot $RuntimeRoot -ExtraPackageIds @('helodrace.tests.conditioncapture') -ExtraModRoots @($FacialRoot)
$checks=Join-Path $runtime.Game 'Mods/ConditionCapture'
New-Item -ItemType Directory -Path (Join-Path $checks 'About') -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $checks 'About/About.xml'),'<ModMetaData><name>Condition capture</name><author>Helodrace tests</author><packageId>helodrace.tests.conditioncapture</packageId><supportedVersions><li>1.7</li></supportedVersions><loadAfter><li>BlueBackedFish.Helodrace.Main</li></loadAfter></ModMetaData>')
# The facial module needs Facial Animation loaded before the main mod.
$config=Join-Path $runtime.Profile 'Config/ModsConfig.xml'
$xml=[xml](Get-Content -LiteralPath $config -Raw)
$list=$xml.SelectSingleNode('/ModsConfigData/activeMods')
$facial=$list.ChildNodes | Where-Object {$_.InnerText -eq 'nals.facialanimation'}
$main=$list.ChildNodes | Where-Object {$_.InnerText -eq 'bluebackedfish.helodrace.main'}
$null=$list.InsertBefore($facial,$main)
$xml.Save($config)
$runtime.ExplicitMods=@('brrainz.harmony','Nals.FacialAnimation','BlueBackedFish.Helod.BlancasDrugs','BlueBackedFish.Helodrace.Main','helodrace.tests.conditioncapture')
dotnet build (Join-Path $PSScriptRoot 'ConditionCapture.csproj') ("-p:OutputPath="+(Join-Path $checks 'Assemblies/')) ("-p:HelodAssembly="+(Join-Path $runtime.Game 'Mods/Main/Assemblies/Helodrace.dll')) -v:minimal
if($LASTEXITCODE -ne 0){throw 'Condition capture build failed.'}
$arguments=@(('-hdConditionCapture='+$runtime.Evidence),('-hdConditionCaptureSet='+$Set))
if($Only){$arguments+='-hdConditionCaptureOnly='+$Only}
$process=Start-Game17Runtime -Runtime $runtime -Arguments $arguments -ResultFile (Join-Path $runtime.Evidence 'checks.txt')
Wait-Game17Runtime -Runtime $runtime -Process $process -TimeoutSeconds 1500
