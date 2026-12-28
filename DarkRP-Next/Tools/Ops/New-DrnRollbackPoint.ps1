<#
.SYNOPSIS
    Before an update: save the current install and data as one rollback point.

.DESCRIPTION
    Runs Backup-DrnData.ps1 twice (Install, then Data) into <OutDir>/rollback-<stamp>[-label]/ and writes
    point.json naming both backups, the install's git commit when it is a checkout, and the data check result.
    Invoke-DrnRollback.ps1 restores from it. Stop the server first.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/New-DrnRollbackPoint.ps1 -InstallRoot "D:/servers/darkrp_next" -DataRoot "D:/sbox-server/data/local/darkrp_next" -OutDir "E:/drn-rollback" -Label before-v1.4
#>
param(
    [string]$InstallRoot,
    [string]$DataRoot,
    [string]$OutDir,
    [string]$Label,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')
if (-not $InstallRoot -or -not $DataRoot -or -not $OutDir) { Write-Output 'ROLLBACK POINT FAILED: -InstallRoot, -DataRoot and -OutDir are required.'; exit 1 }
if ($Label -and $Label -notmatch '^[A-Za-z0-9._-]{1,40}$') { Write-Output 'ROLLBACK POINT FAILED: bad -Label.'; exit 1 }

$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$name = "rollback-$stamp"; if ($Label) { $name += "-$Label" }
$point = Join-Path (Get-DrnFullPath $OutDir) $name
if (Test-Path -LiteralPath $point) { Write-Output "ROLLBACK POINT FAILED: $point exists."; exit 1 }
$null = New-Item -ItemType Directory -Force -Path $point

$backup = Join-Path $PSScriptRoot 'Backup-DrnData.ps1'
$common = @{ OutDir = $point }
if ($Force) { $common.Force = $true }
$installOut = & $backup -Source $InstallRoot -Kind Install @common
$installCode = $LASTEXITCODE
$installOut | ForEach-Object { Write-Output "  [install] $_" }
if ($installCode -ne 0) { Write-Output 'ROLLBACK POINT FAILED: install backup failed.'; exit 1 }
$dataOut = & $backup -Source $DataRoot -Kind Data @common
$dataCode = $LASTEXITCODE
$dataOut | ForEach-Object { Write-Output "  [data] $_" }
if ($dataCode -eq 1) { Write-Output 'ROLLBACK POINT FAILED: data backup failed.'; exit 1 }

$commit = $null
if (Test-Path -LiteralPath (Join-Path $InstallRoot '.git')) {
    $commit = (& git -C $InstallRoot rev-parse HEAD 2>$null)
}
$info = [ordered]@{
    Format       = 'drn-ops-rollback/1'
    CreatedUtc   = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
    Label        = $Label
    InstallBackup = (@(Get-ChildItem -LiteralPath $point -Directory -Filter 'drn-install-*') | Select-Object -First 1).Name
    DataBackup   = (@(Get-ChildItem -LiteralPath $point -Directory -Filter 'drn-data-*') | Select-Object -First 1).Name
    GitCommit    = $commit
    DataCheckClean = ($dataCode -eq 0)
}
[IO.File]::WriteAllText((Join-Path $point 'point.json'), ($info | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
Write-Output "ROLLBACK POINT OK: $point"
if ($dataCode -eq 2) { Write-Output 'WARNING the data check found errors before the update; see the data backup integrity.txt. Fix those before updating.' }
exit $dataCode
