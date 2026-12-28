#Requires -Version 7.4
# Private authoring only. Use an exclusive disposable workspace on a local drive.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $ProductId,
    [Parameter(Mandatory)][string] $DisplayName,
    [Parameter(Mandatory)][string] $Description
)
$ErrorActionPreference = 'Stop'
if ($ProductId -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
    throw 'Expected a lowercase pack.product ID.'
}

# ProductCatalog requires both public text fields.
function Assert-ProductText([string] $Field, [string] $Text, [int] $Limit) {
    if ([string]::IsNullOrWhiteSpace($Text) -or $Text.Length -gt $Limit -or
        $Text.Length -ne $Text.Trim().Length -or $Text -match '[\p{Cc}<>\u2028\u2029]') {
        throw "Expected plain $Field text up to $Limit UTF-16 units without surrounding whitespace."
    }
    [void][Text.UTF8Encoding]::new($false, $true).GetByteCount($Text)
}
Assert-ProductText DisplayName $DisplayName 64
Assert-ProductText Description $Description 256

$pack, $item = $ProductId.Split('.')
$ident = "${pack}_goods"
# Escape Windows device names in paths only. Keep the canonical product ID intact.
$device = '^(con|prn|aux|nul|com[1-9]|lpt[1-9])$'
$namespace = if ($pack -match $device) { "_$pack" } else { $pack }
if ($item -match $device) { $item = "_$item" }
$asset = "$namespace/products/$item.drngood"
$definition = [ordered]@{
    SchemaVersion = 1; ProductId = $ProductId; DisplayName = $DisplayName; Description = $Description
}

& "$PSScriptRoot/Write-LocalPack.ps1" -Workspace $Workspace -Ident $ident -Title "$pack Goods" -Asset $asset -Definition $definition
