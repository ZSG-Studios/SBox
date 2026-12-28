<#
.SYNOPSIS
    Dated file backup of everything a Sandbox or Buildkit move touches, checked by file count and checksums.

.DESCRIPTION
    Copies Code, Assets (without build output), Editor, Localization, ProjectSettings, Tools/Extender, Tools/Sandbox and the
    sbproj to .data_drn/backup/<yyyyMMdd-HHmmss>/, then reads every copy back and compares SHA-256. Writes
    manifest.sha256 beside them. Left out: obj and bin folders, links into other projects (their files live
    there), and compiled *_c / *.generated.* files that git does not track and that have a source beside them.
    Tools/Clean-Data.ps1 empties .data_drn: do not run it while the backup is still needed.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$out = Join-Path $root (".data_drn\backup\" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
if (Test-Path -LiteralPath $out) { throw "$out exists already" }

$tracked = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($f in (git -C $root -c core.quotepath=off ls-files)) { $null = $tracked.Add($f) }
if ($LASTEXITCODE -or !$tracked.Count) { throw 'git ls-files failed' }

$links = New-Object Collections.Generic.List[string]
function Get-Files([string]$Folder) {
    foreach ($item in Get-ChildItem -LiteralPath $Folder -Force) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { $links.Add($item.FullName.Substring($root.Length + 1)); continue }
        if ($item.PSIsContainer) { if ($item.Name -notin 'obj', 'bin') { Get-Files $item.FullName } } else { $item }
    }
}
function Test-BuildOutput([IO.FileInfo]$File, [string]$Relative) {
    if ($tracked.Contains($Relative.Replace('\', '/'))) { return $false }
    if ($File.Name -match '\.generated\.') { return $true }
    # A compiled file with no source is the only copy of that asset: keep it.
    if ($File.Name -notmatch '_c$') { return $false }
    Test-Path -LiteralPath ($File.FullName.Substring(0, $File.FullName.Length - 2))
}
function Get-Sha([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

$sources = @(
    foreach ($folder in 'Code', 'Assets', 'Editor', 'Localization', 'ProjectSettings', 'Tools\Extender', 'Tools\Sandbox') { if (Test-Path -LiteralPath (Join-Path $root $folder)) { Get-Files (Join-Path $root $folder) } }
    Get-Item -LiteralPath (Join-Path $root 'darkrp_next.sbproj')
)
$manifest = New-Object Collections.Generic.List[string]
$skipped = 0
$bad = New-Object Collections.Generic.List[string]
foreach ($file in $sources) {
    $relative = $file.FullName.Substring($root.Length + 1)
    if (Test-BuildOutput $file $relative) { $skipped++; continue }
    $target = Join-Path $out $relative
    $null = [IO.Directory]::CreateDirectory((Split-Path $target))
    $hash = Get-Sha $file.FullName
    [IO.File]::Copy($file.FullName, $target)
    if ((Get-Sha $target) -ne $hash) { $bad.Add($relative) }
    $manifest.Add("$hash  $($relative.Replace('\', '/'))")
}
[IO.File]::WriteAllLines((Join-Path $out 'manifest.sha256'), $manifest)
$copies = @(Get-ChildItem -LiteralPath $out -Recurse -File -Force).Count - 1
Write-Output "[backup] $out"
Write-Output "[backup] copied $($manifest.Count), found in backup $copies, checksum mismatches $($bad.Count), build output left out $skipped, links left out $($links.Count)"
$links | ForEach-Object { Write-Output "[backup] link not copied: $_" }
$bad | ForEach-Object { Write-Output "[backup] MISMATCH $_" }
# Every tracked file in those folders must be in the backup (a deleted working file is not one).
$have = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($line in $manifest) { $null = $have.Add($line.Substring(66)) }
$missing = @($tracked | Where-Object { $_ -match '^(Code|Assets|Editor|Localization|ProjectSettings|Tools/Extender|Tools/Sandbox)/|^darkrp_next\.sbproj$' -and (Test-Path -LiteralPath (Join-Path $root $_)) -and !$have.Contains($_) })
Write-Output "[backup] tracked files missing from the backup: $($missing.Count)"
$missing | Select-Object -First 20 | ForEach-Object { Write-Output "[backup] MISSING $_" }
if ($copies -ne $manifest.Count -or $bad.Count -or $missing.Count) { Write-Output '[backup] FAILED'; exit 1 }
Write-Output '[backup] checked'
