param([Parameter(Mandatory)][string]$RuntimeRoot,[switch]$Visible,[string[]]$ExtraModRoots=@(),[ValidateSet('','carry','support','belt')][string]$Only='',[switch]$KeepGoing)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../Game17Runtime.ps1')
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$runtime=New-Game17Runtime -RuntimeRoot $RuntimeRoot -ExtraPackageIds @('helodrace.tests.modulargraph') -ExtraModRoots $ExtraModRoots
$checks=Join-Path $runtime.Game 'Mods/ModularGraphChecks'
New-Item -ItemType Directory -Path (Join-Path $checks 'About') -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $checks 'About/About.xml'),'<ModMetaData><name>Experimental graph modding checks</name><author>Helodrace tests</author><packageId>helodrace.tests.modulargraph</packageId><supportedVersions><li>1.7</li></supportedVersions><loadAfter><li>BlueBackedFish.Helodrace.Main</li></loadAfter></ModMetaData>')
# Labels and descriptions are checked in the Korean translation.
[IO.File]::WriteAllText((Join-Path $runtime.Profile 'Config/Prefs.xml'),'<PrefsData><devMode>True</devMode><runInBackground>True</runInBackground><volumeGame>0</volumeGame><volumeMusic>0</volumeMusic><langFolderName>Korean (한국어)</langFolderName></PrefsData>')
$mainOutput=Join-Path $runtime.Game 'Mods/Main/Assemblies/'
dotnet build (Join-Path $repository 'Source/Helodrace/Helodrace.csproj') -p:IntermediateOutputPath=obj/ModularGraph/ ("-p:OutputPath="+$mainOutput) -v:minimal
if($LASTEXITCODE -ne 0){throw 'Main build failed.'}
dotnet build (Join-Path $PSScriptRoot 'ModularGraph.csproj') ("-p:OutputPath="+(Join-Path $checks 'Assemblies/')) ("-p:HelodAssembly="+(Join-Path $mainOutput 'Helodrace.dll')) -v:minimal
if($LASTEXITCODE -ne 0){throw 'Graph modding checks build failed.'}
$arguments=@(('-hdModularGraph='+$runtime.Evidence),'-screen-fullscreen','0','-screen-width','1600','-screen-height','900')
# -Only carry runs the sling, sleeping, rain and shimmer checks alone; -Only support the shooting rests; -Only belt the M250.
# -KeepGoing records a failed check and goes on, to see past a known failure.
if($KeepGoing){$arguments+='-hdModularGraphKeepGoing=true'}
if($Only){$arguments+='-hdModularGraphOnly='+$Only}
$null=Start-Game17Runtime -Runtime $runtime -Arguments $arguments -Visible:$Visible -ResultFile (Join-Path $runtime.Evidence 'checks.txt') -CompletionPattern '(?m)^COMPLETE\r?$'
Write-Output ('Observe with Source/Tests/Wait-Game17Host.ps1 -RuntimeRoot "'+$runtime.Root+'" -TimeoutSeconds 180')
