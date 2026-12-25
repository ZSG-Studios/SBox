#Requires -Version 7.4
# Offline metadata and policy only. No scene bindings or titles are created.
param([string]$Root)
. (Join-Path $PSScriptRoot '..\..\DataFolder.ps1')
# The pack generators refuse a folder inside the project (user, 2026-12-24: only the add-on pack checks may write beside it).
. (Join-Path $PSScriptRoot '..\..\Addons\OutsideScratch.ps1')
try {
$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 has no Directory.CreateTempSubdirectory (.NET 7+).
$scratch = (New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) "qa-groups-$([guid]::NewGuid().ToString('N'))")).FullName
try {
    $generator = "$Root/Docs/Addons/New-PropertyGroupPack.ps1"
    $compare = "$Root/Docs/Configuration/Compare-PropertyPrices.ps1"
    $map = 'DRN.OLD-TOWN'
    $files = foreach ($prefix in 'oakcourt','annex') {
        $bound = if ($prefix -eq 'oakcourt') { $map } else { '4100000001' }
        $fields = @{ Workspace=$scratch; GroupId="$prefix.loft"; Title="Loft $prefix"; MapId=$bound; DoorKeys=@('entry','back_gate') }
        $folder = & $generator @fields
        & "$Root/ServerTests/AssertPackDestination.ps1" $generator $fields
        $manifest = Get-Content -LiteralPath "$folder/${prefix}_groups.sbproj" -Raw | ConvertFrom-Json
        if ($folder -cne [IO.Path]::Combine($scratch,"${prefix}_groups") -or $manifest.Ident -cne "${prefix}_groups" -or $manifest.Type -cne 'addon' -or
            $manifest.IncludeSourceFiles -isnot [bool] -or $manifest.IncludeSourceFiles -or
            $manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or $manifest.Resources -cne "$prefix/groups/loft.drnprop" -or
            @(Get-ChildItem -LiteralPath $folder -Force -File -Recurse).Count -ne 2) { throw 'Unexpected property pack' }
        "$folder/Assets/$($manifest.Resources)"
    }
    $before = "$scratch/before.json"
    $next = "$scratch/next.json"
    Set-Content -LiteralPath $before -Value '{"oakcourt.loft":{"Price":12500}}'
    Set-Content -LiteralPath $next -Value '{"oakcourt.loft":{"Price":1},"oakcourt\u002eloft":{"Price":2}}'
    $duplicate = $false
    try { & $compare -MapId $map -Before $before -Candidate $next -Definitions $files | Out-Null }
    catch { $duplicate = $_.Exception.Message -eq 'Candidate contains a duplicate key.' }
    if (!$duplicate) { throw 'Expected rejection of escaped duplicate oakcourt.loft' }
    $reports = foreach ($mode in 'foreign','missing','omitted') {
        $rules = @{ 'oakcourt.loft' = @{ Price = 1 } }
        if ($mode -ne 'omitted') { $rules['annex.loft'] = @{ Purchasable = $false } }
        $rules | ConvertTo-Json | Set-Content -LiteralPath $next
        $paths = if ($mode -eq 'missing') { $files[0] } else { $files }
        $rows = @(& $compare -MapId $map -Before $before -Candidate $next -Definitions $paths)
        @{ Mode = $mode; Rows = $rows; Policy = Get-Content -LiteralPath $next -Raw }
    }
    # Return only ASCII so a Windows PowerShell parent can collect the data without an encoding dependency.
    $payload = [ordered]@{
        Local = Get-Content -LiteralPath $files[0] -Raw
        Foreign = Get-Content -LiteralPath $files[1] -Raw
        Before = Get-Content -LiteralPath $before -Raw
        Reports = $reports | ConvertTo-Json -Depth 5
    }
    $json = ConvertTo-Json -InputObject $payload -Compress
    [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($json))
} finally {
    # Only this run's direct temp child and the two fixed generator layouts.
    # Validate parents before children. Never enumerate ancestors or follow links.
    $temp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
    if ([IO.Path]::GetDirectoryName($scratch) -cne $temp -or
        [IO.Path]::GetFileName($scratch) -cnotmatch '\Aqa-groups-[A-Za-z0-9._-]+\z') {
        throw 'Unexpected group cleanup path'
    }
    $directories = [Collections.Generic.Stack[string]]::new()
    $filesToDelete = [Collections.Generic.List[string]]::new()
    function Register-GroupOutput([string]$Path, [bool]$Directory) {
        try { $attributes = [IO.File]::GetAttributes($Path) }
        catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException] { return }
        if (($attributes -band [IO.FileAttributes]::ReparsePoint) -or
            [bool]($attributes -band [IO.FileAttributes]::Directory) -ne $Directory) {
            throw 'Unexpected group cleanup entry'
        }
        if ($Directory) { $directories.Push($Path) } else { $filesToDelete.Add($Path) }
    }
    Register-GroupOutput $scratch $true
    foreach ($name in 'before.json','next.json') {
        Register-GroupOutput ([IO.Path]::Combine($scratch,$name)) $false
    }
    foreach ($prefix in 'oakcourt','annex') {
        $folder = [IO.Path]::Combine($scratch,"${prefix}_groups")
        Register-GroupOutput $folder $true
        Register-GroupOutput ([IO.Path]::Combine($folder,"${prefix}_groups.sbproj")) $false
        foreach ($name in 'Assets',$prefix,'groups') {
            $folder = [IO.Path]::Combine($folder,$name)
            Register-GroupOutput $folder $true
        }
        Register-GroupOutput ([IO.Path]::Combine($folder,'loft.drnprop')) $false
    }
    foreach ($file in $filesToDelete) { [IO.File]::Delete($file) }
    foreach ($folder in $directories) { [IO.Directory]::Delete($folder, $false) }
}
} finally { Remove-DrnOutsideScratch; Restore-DrnTemp $drnTempOld }
