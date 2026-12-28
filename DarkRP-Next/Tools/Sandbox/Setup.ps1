<#
.SYNOPSIS
    Fetches everything a clone of DarkRP Next does not carry, at the versions the locks name, and checks it.
.DESCRIPTION
    1. Facepunch's Sandbox game mode (Pull.ps1 -Restore, sandbox.lock).
    2. Buildkit's tools (Get-Addons.ps1, addons.lock), as real copies.
    3. Check.ps1.
    Needs git, and the internet or ../SandboxBase and ../buildkit. Safe to run again: only absent files are written.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Sandbox/Setup.ps1
#>
[CmdletBinding()]
param(
    [string]$Buildkit,
    [string]$Url = 'https://github.com/ZSG-Studios/buildkit.git',
    [string]$SandboxFolder
)
$ErrorActionPreference = 'Stop'
if (!(Get-Command git -ErrorAction SilentlyContinue)) { throw 'git is not installed.' }
& (Join-Path $PSScriptRoot 'Pull.ps1') -Restore -SandboxFolder $SandboxFolder
if ($LASTEXITCODE) { exit 1 }
& (Join-Path $PSScriptRoot 'Get-Addons.ps1') -Buildkit $Buildkit -Url $Url
& (Join-Path $PSScriptRoot 'Check.ps1')
exit $LASTEXITCODE
