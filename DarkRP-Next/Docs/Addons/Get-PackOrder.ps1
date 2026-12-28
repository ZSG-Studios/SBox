#Requires -Version 7.6
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateNotNullOrEmpty()][string] $Manifest)

$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $PWD.Provider.Name -ne 'FileSystem' -or $Manifest -match '^[\\/]' -or
    ($Manifest -replace '^[a-z]:[\\/]', '') -match ':' -or [IO.Path]::GetExtension($Manifest) -ne '.json') {
    throw 'Supply one local Windows .json path.'
}
$path = [IO.Path]::GetFullPath($Manifest, $PWD.ProviderPath)
$current = [IO.Path]::GetPathRoot($path)
if ($current -notmatch '\A[a-z]:[\\/]\z' -or [IO.DriveInfo]::new($current).DriveType -ne 'Fixed') {
    throw 'Use a fixed local drive.'
}
foreach ($part in $path.Substring(3).Split([char[]]'\/')) {
    $current = [IO.Path]::Combine($current, $part)
    if ([IO.File]::GetAttributes($current) -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Use a manifest path without links.'
    }
}

# The caller supplies data only. All compiled sources are fixed relative to this script.
$extensions = "$PSScriptRoot/../../Code/Roleplay/Extensions"
$sources = @(
    "$extensions/AddonMetadata.cs"
    "$extensions/PackDependencyValidator.Server.cs"
    "$extensions/PackManifestReader.Server.cs"
    "$PSScriptRoot/Private/LocalPackOrder.cs"
)
Add-Type -LiteralPath $sources -CompilerOptions '/define:SERVER'

$stream = [IO.File]::OpenRead($path)
try {
    $limit = [CityExamples.LocalPackOrder]::MaxBytes
    if ($stream.Length -gt $limit) { throw "Expected at most $limit manifest bytes." }
    $bytes = [byte[]]::new($stream.Length)
    $stream.ReadExactly($bytes, 0, $bytes.Length)
} finally { $stream.Dispose() }

$order = $diagnostic = $null
if (![CityExamples.LocalPackOrder]::TryRead($bytes, [ref]$order, [ref]$diagnostic)) {
    throw $diagnostic
}
$order
