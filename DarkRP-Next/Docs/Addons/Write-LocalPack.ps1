#Requires -Version 7.4
# Internal writer for the sibling New-*Pack scripts. The caller validates the resource fields.
[CmdletBinding(DefaultParameterSetName='Write')]
param(
    [Parameter(Mandatory)][string] $Workspace,
    [Parameter(Mandatory,ParameterSetName='Check')][switch] $CheckWorkspace,
    [Parameter(Mandatory,ParameterSetName='Write')][ValidatePattern('\A[a-z][a-z0-9_]*\z')][string] $Ident,
    [Parameter(Mandatory,ParameterSetName='Write')][string] $Title,
    [Parameter(Mandatory,ParameterSetName='Write')][ValidatePattern('\A[a-z0-9_]+/[a-z]+/[a-z0-9_]+\.drn(job|brief|board|good|vend|prop|veh|law|poll)\z')][string] $Asset,
    [Parameter(Mandatory,ParameterSetName='Write')][Collections.IDictionary] $Definition
)
$ErrorActionPreference = 'Stop'

if (!$IsWindows -or $Workspace -notmatch '^[a-z]:[\\/]' -or
    $Workspace.Substring(3) -match '[:~]|[. ]([\\/]|$)') {
    throw 'Use an absolute local Windows workspace without aliases or relative segments.'
}
$root = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Workspace))
$drive = [IO.Path]::GetPathRoot($root)
if ($root -eq $drive -or [IO.DriveInfo]::new($drive).DriveType -ne 'Fixed' -or ![IO.Directory]::Exists($root)) {
    throw 'Choose an existing disposable folder on a fixed local drive.'
}
$installs = @($env:FACEPUNCH_ENGINE, [Environment]::GetEnvironmentVariable('FACEPUNCH_ENGINE','User'),
    "${env:ProgramFiles(x86)}\Steam\steamapps\common\sbox")
foreach ($install in $installs) {
    if ($install -and ($root + '\').StartsWith([IO.Path]::GetFullPath($install).TrimEnd('\') + '\',
        [StringComparison]::OrdinalIgnoreCase)) { throw 'Choose a workspace outside the engine installation.' }
}
for ($dir = [IO.DirectoryInfo]::new($root); $dir; $dir = $dir.Parent) {
    if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked workspace paths are unsupported.' }
    if ([IO.File]::Exists([IO.Path]::Combine($dir.FullName, 'darkrp_next.sbproj'))) {
        throw 'Choose a workspace outside the game checkout.'
    }
}

if ($PSCmdlet.ParameterSetName -eq 'Check') { return $root }

$manifest = [ordered]@{
    Title = $Title; Type = 'addon'; Org = 'local'; Ident = $Ident; Schema = 1
    IncludeSourceFiles = $false; Resources = $Asset; PublishUsedAssetsOnly = $false
    PackageReferences = @(); Metadata = @{ ParentPackage = 'local.darkrp_next' }
}
$destination = [IO.Path]::Combine($root, $Ident)
if (Test-Path -LiteralPath $destination) { throw 'Destination already exists. Choose a new workspace or pack ID.' }

# Promote both files together without merging into an existing destination.
$temp = [IO.Path]::Combine($root, '.pack-' + [guid]::NewGuid().ToString('N'))
$project = [IO.Path]::Combine($temp, "$Ident.sbproj")
$resource = [IO.Path]::Combine($temp, 'Assets', $Asset)
$folder = [IO.Path]::GetDirectoryName($resource)
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    [void][IO.Directory]::CreateDirectory($folder)
    [IO.File]::WriteAllText($project, ($manifest | ConvertTo-Json))
    [IO.File]::WriteAllText($resource, ($Definition | ConvertTo-Json))
    [IO.Directory]::Move($temp, $destination)
} catch {
    [IO.File]::Delete($resource)
    [IO.File]::Delete($project)
    for ($path = $folder; $path -ne $root; $path = [IO.Path]::GetDirectoryName($path)) {
        if ([IO.Directory]::Exists($path)) { [IO.Directory]::Delete($path, $false) }
    }
    throw
}
$destination
