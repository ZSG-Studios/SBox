#Requires -Version 7.4
# Read-only check against the exact client bytes approved in a separate binding review.
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp

[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $ParentAssembly,
    [string] $ApprovedParentHash,
    [string] $EngineRoot = $env:FACEPUNCH_ENGINE,
    [switch] $IncludeAlderYard,
    [ValidateNotNullOrEmpty()][string] $VerifyStage,
    [switch] $IncludePaperMill
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($IncludePaperMill -and !$VerifyStage) { throw 'Specify -VerifyStage for the PaperMill pair.' }
if ($ApprovedParentHash -cnotmatch '\A[0-9A-Fa-f]{64}\z') {
    throw 'Missing or invalid approved client assembly SHA-256. Supply the reviewed revision.'
}
$project = Join-Path $PSScriptRoot '../../darkrp_next.sbproj'
$manifestHash = (Get-FileHash -LiteralPath $project -Algorithm SHA256).Hash
if ($ApprovedParentHash -eq $manifestHash) {
    throw 'Project manifest hash supplied. Use the approved compiled client assembly SHA-256.'
}
$parent = Get-Item -LiteralPath $ParentAssembly
if ($parent.PSIsContainer -or $parent.Extension -ine '.dll') { throw 'Expected a compiled client DLL.' }
$bytes = [IO.File]::ReadAllBytes($parent.FullName)
$digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
if ($digest -ne $ApprovedParentHash) { throw "Compiled parent revision mismatch. Actual SHA-256 $digest." }

if (!$EngineRoot) { $EngineRoot = [Environment]::GetEnvironmentVariable('FACEPUNCH_ENGINE', 'User') }
if (!$EngineRoot) { throw 'Set -EngineRoot to the s&box installation.' }
$managed = Join-Path $EngineRoot 'bin/managed'
if (!(Test-Path -LiteralPath "$managed/Sandbox.Engine.dll" -PathType Leaf)) { throw 'Missing installed Sandbox.Engine.dll.' }

# Roslyn binds the actual readers to metadata from the same bytes we hashed. No assembly load or build output.
$clientReference = [MetadataReference]::CreateFromImage($bytes)
[MetadataReference[]] $references = @(
    $clientReference
    foreach ($file in Get-ChildItem -LiteralPath "$PSHOME/ref" -Filter '*.dll' -File) {
        [MetadataReference]::CreateFromFile($file.FullName)
    }
    foreach ($file in Get-ChildItem -LiteralPath $managed -Filter 'Sandbox.*.dll' -File) {
        [MetadataReference]::CreateFromFile($file.FullName)
    }
)
$options = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary)
$packs = 'AshPier', 'PineSteps', 'BellSquare'
if ($IncludeAlderYard) { $packs += 'AlderYard' }
$readers = [ordered]@{}
$errors = foreach ($pack in $packs) {
    $path = "$pack/Assets/$($pack.ToLowerInvariant())/$($pack)Reader.csx"
    $source = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $path))
    $readers[$path] = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($source))
    $text = [Text.UTF8Encoding]::new($false, $true).GetString($source)
    $tree = [CSharpSyntaxTree]::ParseText($text, $null, $path)
    $unit = [CSharpCompilation]::Create("Check$pack", [SyntaxTree[]]@($tree), $references, $options)
    if ($pack -eq 'AlderYard') {
        $client = $unit.GetAssemblyOrModuleSymbol($clientReference)
        if ($client -is [IAssemblySymbol] -and !$client.GetTypeByMetadataName('CityExamples.AlderYardPresentation')) {
            'Missing optional Alder Yard adapter CityExamples.AlderYardPresentation. Compile Examples/Addons/Compiled/AlderYardPresentation.cs into the client parent and review the new DLL hash. Omit -IncludeAlderYard only if the pack is disabled.'
            continue
        }
    }
    foreach ($diagnostic in $unit.GetDiagnostics()) {
        if ($diagnostic.Severity -eq [DiagnosticSeverity]::Error) { $diagnostic.ToString() }
    }
}
if ($errors) { throw ("Reader compilation failed for approved parent $digest." + [Environment]::NewLine + ($errors -join [Environment]::NewLine)) }
$result = [ordered]@{
    status = 'offline-csharp-only'
    parentAssemblySha256 = $digest
    projectManifestSha256 = $manifestHash
    readerSha256 = $readers
}
if ($VerifyStage) {
    # Verify the tree now. Compare exact file bytes, not the LF-normalized review pins.
    $stage = & "$PSScriptRoot/StageLocal.ps1" -VerifyStage $VerifyStage -IncludePaperMill:$IncludePaperMill |
        ConvertFrom-Json
    if ($stage.game.package -cne 'local.darkrp_next' -or $stage.game.sha256 -cne $manifestHash) {
        throw 'Stage parent project differs from the reader check.'
    }
    $scripts = @($stage.inputs | Where-Object path -like '*.csx')
    if ($scripts.Count -ne 2) { throw 'Expected both staged readers.' }
    foreach ($script in $scripts) {
        if ($readers[$script.path] -cne $script.sha256) { throw "Reader differs from stage at $($script.path)." }
    }
    $result['verifiedStage'] = if ($IncludePaperMill) { 'paired' } else { 'base' }
}
$result | ConvertTo-Json
