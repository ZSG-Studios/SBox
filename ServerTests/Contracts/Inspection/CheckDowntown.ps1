# Use a separate type space for the host-only engine doubles.
$ErrorActionPreference = 'Stop'
$rp = Join-Path $PSScriptRoot '../../../Code/Roleplay'
$module = "$rp/Modules/Downtown"
$sources = @(
    "$rp/Extensions/AddonMetadata.cs"
    "$module/DowntownOpenings.cs"
    "$module/DowntownFit.cs"
    "$module/DowntownOverlay.cs"
    "$module/DowntownDoors.cs"
    "$module/DowntownWindows.cs"
    "$module/DowntownDoorUse.Server.cs"
    "$module/DowntownBuildings.cs"
    "$PSScriptRoot/DowntownPropertyDoors.cs"
    "$PSScriptRoot/DowntownEngine.cs"
    "$PSScriptRoot/DowntownChecks.cs"
)
# Exercise the same component's client branch against replicated dimensions in this isolated fixture.
$doors = Get-Content -LiteralPath "$module/DowntownDoors.cs" -Raw
$visual = $doors.Replace('namespace DarkRPNext;', 'namespace DarkRPNext.TrimClient;')
if ($visual -ceq $doors) { throw 'Review Downtown presentation namespace' }
$client = [IO.Path]::Combine([IO.Path]::GetTempPath(),"qa-door-visual-$([guid]::NewGuid()).cs")
try {
    [IO.File]::WriteAllText($client, "#undef SERVER`n$visual")
    Add-Type -Path ($sources + $client) -CompilerOptions '/define:SERVER'
} finally { [IO.File]::Delete($client) }
[DowntownChecks]::Run()
[DowntownChecks]::TrySurvey()
[DowntownChecks]::MountedModels()
