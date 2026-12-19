#Requires -Version 7.4
# Use only an author-owned local content project's Assets directory.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory)][string] $AssetsRoot,
    [Parameter(Mandatory)][string] $VehicleId,
    [Parameter(Mandatory)][string] $DisplayName,
    [Parameter(Mandatory)][string] $Model
)
$ErrorActionPreference = 'Stop'
$tools = "$PSScriptRoot/../../Docs/Addons"
$root = & "$tools/Write-LocalPack.ps1" -CheckWorkspace -Workspace $AssetsRoot
$outputRoot = & "$tools/Write-LocalPack.ps1" -CheckWorkspace -Workspace $Workspace
if (($outputRoot + '\').StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Keep the disposable output outside the source Assets directory.'
}
if ([IO.Path]::GetFileName($root) -ine 'Assets') {
    throw 'Choose the Assets directory of your own local content project.'
}
if ($Model -cnotmatch '\A(?:[a-z0-9_-]+/)*[a-z0-9_-]+\.vmdl\z' -or
    $Model -match '(^|[/_-])(placeholder|todo|replace_me|your_model|your_vehicle|missing|error)([/_.-]|$)' -or
    $Model -eq 'vehicles/buggy/buggy_rigged.vmdl') {
    throw 'Supply your own lowercase relative .vmdl path using letters, digits, underscores, hyphens and forward slashes.'
}
$source = $root
foreach ($segment in $Model.Split('/')) {
    $source = [IO.Path]::Combine($source, $segment)
    $item = Get-Item -LiteralPath $source -Force -ErrorAction SilentlyContinue
    if (!$item -or $item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Missing or linked model path at $source. Check the local source before generating."
    }
}
if ($item.PSIsContainer -or !$item.Length) { throw 'Expected a nonempty model source file.' }

& "$tools/New-VehiclePack.ps1" -Workspace $Workspace -VehicleId $VehicleId -DisplayName $DisplayName -Model $Model
