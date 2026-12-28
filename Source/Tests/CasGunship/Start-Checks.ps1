param([Parameter(Mandatory)][string]$RuntimeRoot,[switch]$Visible,[switch]$Transport,[string]$MainAssembly)
$ErrorActionPreference='Stop'
# -Transport checks the transport MH-60M instead of the gunship.
. (Join-Path $PSScriptRoot '../Game17Runtime.ps1')
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$runtime=New-Game17Runtime -RuntimeRoot $RuntimeRoot -ExtraPackageIds @('helodrace.tests.casgunship')
$checks=Join-Path $runtime.Game 'Mods/CasGunshipChecks'
New-Item -ItemType Directory -Path (Join-Path $checks 'About') -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $checks 'About/About.xml'),'<ModMetaData><name>CAS gunship checks</name><author>Helodrace tests</author><packageId>helodrace.tests.casgunship</packageId><supportedVersions><li>1.7</li></supportedVersions><loadAfter><li>BlueBackedFish.Helodrace.Main</li></loadAfter></ModMetaData>')
$mainOutput=Join-Path $runtime.Game 'Mods/Main/Assemblies/'
# -MainAssembly uses an already built Helodrace.dll, for when other work in progress does not compile.
if($MainAssembly){Copy-Item -LiteralPath $MainAssembly -Destination $mainOutput -Force}else{
    dotnet build (Join-Path $repository 'Source/Helodrace/Helodrace.csproj') -p:IntermediateOutputPath=obj/CasGunship/ ("-p:OutputPath="+$mainOutput) -v:minimal
    if($LASTEXITCODE -ne 0){throw 'Main build failed.'}
}
dotnet build (Join-Path $PSScriptRoot 'CasGunship.csproj') ("-p:OutputPath="+(Join-Path $checks 'Assemblies/')) ("-p:HelodAssembly="+(Join-Path $mainOutput 'Helodrace.dll')) -v:minimal
if($LASTEXITCODE -ne 0){throw 'CAS gunship checks build failed.'}
$process=Start-Game17Runtime -Runtime $runtime -Arguments (@('-hdCasGunship='+$runtime.Evidence)+$(if($Transport){@('-hdTransport')})) -Visible:$Visible -ResultFile (Join-Path $runtime.Evidence 'checks.txt') -CompletionPattern '(?m)^COMPLETE\r?$'
Write-Output ('Observe with Source/Tests/Wait-Game17Host.ps1 -RuntimeRoot "'+$runtime.Root+'" -TimeoutSeconds 60')
