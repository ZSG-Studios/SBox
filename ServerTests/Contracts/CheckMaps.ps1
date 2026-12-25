param([switch]$DirectoryRace)
# Windows PowerShell 5.1 (ruling R-52): compiled as a net11.0 project; the directory race runs in a second, cold process.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Invoke-Contract.ps1"
$rp = Join-Path $PSScriptRoot '../../Code/Roleplay'
$sources = @(
    "$PSScriptRoot/MapStartupChecks.cs"
    "$PSScriptRoot/../Configuration/SandboxDouble.cs"
    "$rp/Core/Server/MapSettingsStartup.Server.cs"
    "$rp/Configuration/RpConfig.Server.cs"
    "$rp/Configuration/RpConfig.Bank.Server.cs"
    "$rp/Configuration/AddonSettingsResource.cs"
    (Get-ChildItem "$rp/Configuration/RpSettings*.Server.cs").FullName
    "$rp/Extensions/AddonMetadata.cs"
)
# One build; the program runs the normal checks, then (separately, cold) the directory race without resetting static state.
Invoke-DrnContract -Name Maps -Sources $sources -Main 'DarkRPNext.MapStartupChecks.Run();'
Invoke-DrnContract -Name MapsRace -Sources $sources -Main 'DarkRPNext.MapStartupChecks.DirectoryRace();'
