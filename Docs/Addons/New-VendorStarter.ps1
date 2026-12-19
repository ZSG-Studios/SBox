#Requires -Version 7.4
# Generate both public projects and a sibling dependency batch as one new directory.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Destination,
    [Parameter(Mandatory)][string] $MakerId
)
$ErrorActionPreference = 'Stop'
# Leave room for "_vendor" within a v1 pack ID segment.
if ($MakerId -cnotmatch '\A[a-z][a-z0-9_]{0,24}\z') { throw 'Use a lowercase maker ID of 1 to 25 characters.' }
$name = [IO.Path]::GetFileName($Destination)
if ($name -notmatch '\A[a-z0-9_-]+\z' -or $name -match '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$') {
    throw 'Use a new folder name with letters, digits, hyphens or underscores.'
}
$parent = & "$PSScriptRoot/Write-LocalPack.ps1" -Workspace ([IO.Path]::GetDirectoryName($Destination)) -CheckWorkspace
$target = [IO.Path]::Combine($parent, $name)
if (Test-Path -LiteralPath $target) { throw 'Destination already exists. Choose a new folder.' }

$temp = [IO.Path]::Combine($parent, '.starter-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $product = "$MakerId.journal"
    $null = & "$PSScriptRoot/New-ProductPack.ps1" -Workspace $temp -ProductId $product -DisplayName 'Pocket journal' -Description 'A small journal with a linen cover.'
    $null = & "$PSScriptRoot/New-VendorPack.ps1" -Workspace $temp -VendorId "$MakerId.kiosk" -DisplayName 'Journal kiosk' -ProductIds @($product)
    $provider = "local.${MakerId}_goods"
    $batch = @(
        [ordered]@{ SchemaVersion = 1; PackId = "local.${MakerId}_vendor"; Dependencies = @($provider) }
        [ordered]@{ SchemaVersion = 1; PackId = $provider; Dependencies = @() }
    )
    [IO.File]::WriteAllText([IO.Path]::Combine($temp, 'dependencies.json'), (ConvertTo-Json -InputObject $batch -Depth 4))
    [IO.Directory]::Move($temp, $target)
} catch {
    $scratch = Get-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue
    if ($scratch -and $scratch.FullName -eq $temp -and $scratch.Parent.FullName -eq $parent -and
        !($scratch.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $scratch.FullName -Recurse -Force
    }
    throw
}
$target
