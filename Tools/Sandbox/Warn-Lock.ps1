<#
.SYNOPSIS
    Says so when the locked Buildkit commit is behind ../buildkit. A warning only: exit 0, the locks are only read.
.DESCRIPTION
    Buildkit's tools/Check-Lock.ps1 does the comparing; this only names what we take from Buildkit. Sandbox moves only on
    purpose, with Pull.ps1 -Commit.
#>
[CmdletBinding()]
param([string]$Buildkit)
try {
    . (Join-Path $PSScriptRoot 'Common.ps1')
    if (!$Buildkit) { $Buildkit = Join-Path (Split-Path (Split-Path (Split-Path $PSScriptRoot))) 'buildkit' }
    $check = Join-Path $Buildkit 'tools/Check-Lock.ps1'
    # No Buildkit folder beside this one (a clone, a build machine): nothing to compare with.
    if (Test-Path -LiteralPath $check) {
        & $check -Folder $Buildkit -Commit (Read-SandboxLock (Join-Path $PSScriptRoot 'addons.lock')).Head.commit -Path @($SandboxAddons.Values)
    }
} catch { Write-Host "Lock check: couldn't check ($($_.Exception.Message))." -ForegroundColor Yellow }
$global:LASTEXITCODE = 0
