<#
.SYNOPSIS
  Shows what .data_drn holds and, with -Delete, empties it.

.DESCRIPTION
  .data_drn is the one folder for build, test, check and run output. This script touches nothing outside it: not the
  live saves in .drn-data, not %TEMP%. A junction or symbolic link is never followed: its target is not counted, and
  deleting removes the link itself only. If .data_drn is itself a link, nothing is done. README.txt stays.
  Sizes are file lengths. Works in Windows PowerShell 5.1.
  Exit 0 = done; 1 = refused, or something could not be deleted (usually a file still open).

.PARAMETER Delete
  Delete what is listed. Without it nothing changes.

.PARAMETER Kind
  Only these top folders: build, test, runs, evidence, tmp. Default: everything, including folders other scripts made.

.PARAMETER Name
  Only this subfolder (usually a role) of each of those folders.

.PARAMETER Force
  Delete although %TEMP%\drn-build.lock says a build or test is running.

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Clean-Data.ps1

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Clean-Data.ps1 -Delete -Kind build,tmp
#>
param(
    [switch]$Delete,
    [string[]]$Kind,
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Name,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
# powershell -File passes "-Kind build,tmp" as one string.
if ($Kind) { $Kind = @($Kind | ForEach-Object { $_ -split ',' }) }
$unknown = @($Kind | Where-Object { $_ -and $_ -notin 'build', 'test', 'runs', 'evidence', 'tmp' })
if ($unknown) { "REFUSED: -Kind takes build, test, runs, evidence or tmp, not '$($unknown -join ', ')'. Nothing was read or deleted."; exit 1 }
# The folder beside the repository this script sits in, even for a copy: never a folder further up.
$repo = Split-Path $PSScriptRoot
# The \\?\ form reads and deletes paths over 260 characters.
$data = '\\?\' + (Join-Path $repo '.data_drn')

function Test-Link([IO.FileSystemInfo]$Item) { [bool]($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) }

if (-not [IO.Directory]::Exists($data)) { "Nothing to clean: $(Join-Path $repo '.data_drn') does not exist."; exit 0 }
if (Test-Link (New-Object IO.DirectoryInfo $data)) { "REFUSED: .data_drn is a link. Nothing was read or deleted."; exit 1 }

$script:links = 0
$script:failed = New-Object System.Collections.Generic.List[string]

# Bytes under an entry, without going through any link.
function Get-Size([IO.FileSystemInfo]$Item) {
    if (Test-Link $Item) { $script:links++; return [long]0 }
    if ($Item -is [IO.FileInfo]) { return $Item.Length }
    $sum = [long]0
    try { foreach ($child in $Item.GetFileSystemInfos()) { $sum += Get-Size $child } }
    catch { $script:failed.Add("$($Item.FullName.Substring(4)): $($_.Exception.Message)") }
    $sum
}

function Remove-Entry([IO.FileSystemInfo]$Item) {
    # Belt and braces: every path comes from listing .data_drn, and this stops anything else.
    if (-not $Item.FullName.StartsWith("$data\", [StringComparison]::OrdinalIgnoreCase)) { throw "Outside .data_drn: $($Item.FullName)" }
    try {
        # A folder that changed into a link since it was listed is seen here.
        $Item.Refresh()
        if (-not (Test-Link $Item) -and $Item -is [IO.DirectoryInfo]) {
            foreach ($child in $Item.GetFileSystemInfos()) { Remove-Entry $child }
        }
        if ($Item -is [IO.DirectoryInfo]) { [IO.Directory]::Delete($Item.FullName, $false) }
        else {
            if (-not (Test-Link $Item)) { $Item.Attributes = [IO.FileAttributes]::Normal }
            $Item.Delete()
        }
    } catch {
        # A folder that still holds something it could not delete is not reported a second time.
        if (-not ($Item -is [IO.DirectoryInfo] -and $script:failed.Count)) { $script:failed.Add("$($Item.FullName.Substring(4)): $($_.Exception.Message)") }
    }
}

function Format-Size([long]$Bytes) {
    if ($Bytes -ge 1GB) { '{0,8:N2} GB' -f ($Bytes / 1GB) } else { '{0,8:N1} MB' -f ($Bytes / 1MB) }
}

$targets = New-Object System.Collections.Generic.List[IO.FileSystemInfo]
foreach ($top in (New-Object IO.DirectoryInfo $data).GetFileSystemInfos()) {
    if ($top.Name -eq 'README.txt') { continue }
    if ($Kind -and $Kind -notcontains $top.Name) { continue }
    # Listed by subfolder, so it is clear whose data is large. A linked or loose entry is one line.
    if ($top -is [IO.DirectoryInfo] -and -not (Test-Link $top)) {
        foreach ($sub in $top.GetFileSystemInfos()) { if (-not $Name -or $sub.Name -eq $Name) { $targets.Add($sub) } }
    } elseif (-not $Name) { $targets.Add($top) }
}

$total = [long]0
foreach ($target in $targets) {
    $size = Get-Size $target
    $total += $size
    '{0}  {1}{2}' -f (Format-Size $size), $target.FullName.Substring($data.Length + 1), $(if (Test-Link $target) { '  (link, not followed)' })
}
'{0}  total in .data_drn{1}{2}' -f (Format-Size $total), $(if ($Kind -or $Name) { ' (filtered)' }), $(if ($script:links) { "; $($script:links) link(s) not followed" })

if (-not $Delete) { 'Nothing deleted. Add -Delete to delete what is listed.'; exit [int]($script:failed.Count -gt 0) }
# Not $env:TEMP: a check run directly in a shell can leave that pointing into .data_drn, and the lock would be missed.
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
if ((Test-Path -LiteralPath $lock) -and -not $Force) {
    "REFUSED: $lock is held by '$(Get-Content -LiteralPath $lock -Raw)': a build or test is running. -Force deletes anyway."
    exit 1
}
$script:failed.Clear()
foreach ($target in $targets) { Remove-Entry $target }
if ($script:failed.Count) {
    "NOT DELETED ($($script:failed.Count)):"
    $script:failed | Select-Object -First 20
    exit 1
}
"Deleted $($targets.Count) item(s), $((Format-Size $total).Trim())."
exit 0
