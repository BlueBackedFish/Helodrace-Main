# Actual RimWorld 1.7 check of the doctrine raid AI (N1: organization, gear, succession, save/load; N2R: Duty-based contact drill, danger memory, fatal funnels, save/load mid-contact).
param([Parameter(Mandatory)][string]$RuntimeRoot,[string]$Seed='raidai',[string]$MainAssembly)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../Game17Runtime.ps1')
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$runtime=New-Game17Runtime -RuntimeRoot $RuntimeRoot -ExtraPackageIds @('helodrace.tests.raidai')
$checks=Join-Path $runtime.Game 'Mods/RaidAIChecks'
New-Item -ItemType Directory -Path (Join-Path $checks 'About') -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $checks 'About/About.xml'),'<ModMetaData><name>Raid AI checks</name><author>Helodrace tests</author><packageId>helodrace.tests.raidai</packageId><supportedVersions><li>1.7</li></supportedVersions><loadAfter><li>BlueBackedFish.Helodrace.Main</li></loadAfter></ModMetaData>')
$mainOutput=Join-Path $runtime.Game 'Mods/Main/Assemblies/'
# -MainAssembly: a Helodrace.dll built already, in place of building the working copy.
if($MainAssembly){Copy-Item -LiteralPath $MainAssembly -Destination (Join-Path $mainOutput 'Helodrace.dll') -Force;$global:LASTEXITCODE=0}
else{dotnet build (Join-Path $repository 'Source/Helodrace/Helodrace.csproj') -p:IntermediateOutputPath=obj/RaidAI/ ("-p:OutputPath="+$mainOutput) -v:minimal}
if($LASTEXITCODE -ne 0){throw 'Main build failed.'}
dotnet build (Join-Path $PSScriptRoot 'RaidAI.csproj') ("-p:OutputPath="+(Join-Path $checks 'Assemblies/')) ("-p:HelodAssembly="+(Join-Path $mainOutput 'Helodrace.dll')) -v:minimal
if($LASTEXITCODE -ne 0){throw 'Raid AI checks build failed.'}
$process=Start-Game17Runtime -Runtime $runtime -Arguments @(('-hdRaidAIChecks='+$runtime.Evidence),'-hdTacticalEngine=doctrine',('-hdRaidAISeed='+$Seed)) -ResultFile (Join-Path $runtime.Evidence 'checks.txt') -CompletionPattern '(?m)^COMPLETE\r?$'
Wait-Game17Runtime -Runtime $runtime -Process $process -TimeoutSeconds 900
