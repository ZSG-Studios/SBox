$ErrorActionPreference = 'Stop'
$extensions = "$PSScriptRoot/../../Code/Roleplay/Extensions"
$sources = 'AddonMetadata.cs','PackDependencyValidator.Server.cs','PackManifestReader.Server.cs','PackOrder.Server.cs' |
    ForEach-Object { "$extensions/$_" }
Add-Type -Path ($sources + "$PSScriptRoot/PackChecks.cs") -CompilerOptions /define:SERVER
"PASS $([DarkRPNext.PackChecks]::Run()) simulated pack manifest and dependency checks"
