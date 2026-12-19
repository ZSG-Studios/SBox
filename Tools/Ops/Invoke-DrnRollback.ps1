<#
.SYNOPSIS
    Roll a server back to a rollback point made by New-DrnRollbackPoint.ps1.

.DESCRIPTION
    Default: restores both the install and the data from the point, through Restore-DrnData.ps1 (verified,
    staged, the current contents moved aside, nothing deleted).
    -InstallOnly: puts the old game files back and keeps today's data. Only safe when the update you are undoing
      wrote no new record formats (see Docs/Operations/Rollback.md); the older server refuses formats it does not
      know and stops loading that history rather than guess.
    -DataOnly: puts the old data back under the current install (undoing a bad data change, not a bad update).
    Everything players did after the point is lost from the restored data. The moved-aside folders keep it.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Invoke-DrnRollback.ps1 -Point "E:/drn-rollback/rollback-20261218-120000-before-v1.4" -InstallRoot "D:/servers/darkrp_next" -DataRoot "D:/sbox-server/data/local/darkrp_next"
#>
param(
    [string]$Point,
    [string]$InstallRoot,
    [string]$DataRoot,
    [switch]$InstallOnly,
    [switch]$DataOnly,
    [switch]$AcceptDamaged,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')
if (-not $Point) { Write-Output 'ROLLBACK FAILED: -Point <rollback folder> is required.'; exit 1 }
if ($InstallOnly -and $DataOnly) { Write-Output 'ROLLBACK FAILED: choose -InstallOnly or -DataOnly, not both.'; exit 1 }
$pointPath = Get-DrnFullPath $Point
$infoPath = Join-Path $pointPath 'point.json'
if (-not (Test-Path -LiteralPath $infoPath)) { Write-Output "ROLLBACK FAILED: no point.json in $pointPath"; exit 1 }
$info = [IO.File]::ReadAllText($infoPath) | ConvertFrom-Json
if ($info.Format -ne 'drn-ops-rollback/1') { Write-Output 'ROLLBACK FAILED: not a rollback point.'; exit 1 }
$doInstall = -not $DataOnly
$doData = -not $InstallOnly
if ($doInstall -and -not $InstallRoot) { Write-Output 'ROLLBACK FAILED: -InstallRoot is required (or pass -DataOnly).'; exit 1 }
if ($doData -and -not $DataRoot) { Write-Output 'ROLLBACK FAILED: -DataRoot is required (or pass -InstallOnly).'; exit 1 }

# Install-only past a save-format change: the older server would refuse today's data (H1-09), so refuse here instead.
if ($InstallOnly) {
    if (-not $DataRoot) {
        Write-Output 'WARNING: save format not checked. Pass -DataRoot so -InstallOnly can refuse data newer than the old build.'
    } else {
        $dataFormat = Get-DrnDataFormat (Get-DrnFullPath $DataRoot)
        $codeFormat = Get-DrnCodeFormat (Join-Path (Join-Path $pointPath $info.InstallBackup) 'files')
        if ($null -eq $dataFormat -or $null -eq $codeFormat) {
            Write-Output "ROLLBACK FAILED: could not read the save format (data: $dataFormat, old build: $codeFormat). Nothing was changed."; exit 1
        }
        if ($dataFormat -gt $codeFormat) {
            Write-Output "ROLLBACK FAILED: today's data is save format $dataFormat; the build at this point reads up to format $codeFormat and would refuse to start. Roll back the data too (run without -InstallOnly), or restore the server's pre-upgrade backup from drn_backups/. Nothing was changed."; exit 1
        }
        Write-Output "Save format: data $dataFormat, old build ${codeFormat}: install-only is safe for the format."
    }
}

$restore = Join-Path $PSScriptRoot 'Restore-DrnData.ps1'
$extra = @{}
if ($Force) { $extra.Force = $true }
if ($AcceptDamaged) { $extra.AcceptDamaged = $true }
Write-Output "Rolling back to $($info.CreatedUtc) $($info.Label) (git $($info.GitCommit))"

# Data first: if it fails, the install is still untouched and the server can start as it was.
if ($doData) {
    $out = & $restore -Backup (Join-Path $pointPath $info.DataBackup) -Target $DataRoot -Replace @extra
    $code = $LASTEXITCODE
    $out | ForEach-Object { Write-Output "  [data] $_" }
    if ($code -ne 0) { Write-Output 'ROLLBACK FAILED at data: nothing else was changed.'; exit 1 }
}
if ($doInstall) {
    $out = & $restore -Backup (Join-Path $pointPath $info.InstallBackup) -Target $InstallRoot -Replace @extra
    $code = $LASTEXITCODE
    $out | ForEach-Object { Write-Output "  [install] $_" }
    if ($code -ne 0) {
        Write-Output 'ROLLBACK FAILED at install. The data WAS rolled back; its previous contents are in the "[data] Previous contents kept at" folder above. Fix the install restore and run again with -InstallOnly.'
        exit 1
    }
}
Write-Output 'ROLLBACK OK. Next: run Tools/Ops/Test-DrnInstall.ps1, start the server, and check its console for load errors before letting players in.'
exit 0
