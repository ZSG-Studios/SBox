<#
.SYNOPSIS
    Check a DarkRP Next server install: game files, operator configuration and saved data. Read-only.

.DESCRIPTION
    Install (-InstallRoot, the game folder holding darkrp_next.sbproj):
      - the .sbproj parses, is the darkrp_next game, and its MenuScene, StartupScene and SystemScene exist
      - Code/Roleplay, Localization/en and ProjectSettings exist
      - in a bundle (SANDBOX-FILES.txt): the Sandbox files are fetched into .sbox/cloud and none lies in Assets
        (-Into Assets: the fallback, all of them in Assets). -BeforeFetch skips this, for a bundle not yet unpacked
      - with -Manifest (a manifest.json from a Backup-DrnData -Kind Install of the release you meant to install),
        every file is present with the same SHA-256; extra files are listed as warnings
    Engine (-EngineDir, optional): sbox-server.exe is there.
    Data (-DataRoot, the server's FileSystem.Data folder for this game, optional):
      - every darkrp/*.json parses; files with a schema in Docs/Configuration are checked against it
        (darkrp/maps/*.json against settings.schema.json)
      - saved histories: layout/equipment/favourite revision digests, the transfer journal (no gaps), profile
        rows, property journals (no gaps), store, vehicle and business rows, the city budget
    The server's own load is still the final word; this catches broken files before you start it.

    Exit code 0 when there are no errors (warnings allowed), 1 otherwise.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Test-DrnInstall.ps1 -InstallRoot "D:/servers/darkrp_next" -DataRoot "D:/sbox-server/data/local/darkrp_next"
#>
param(
    [string]$InstallRoot,
    [string]$DataRoot,
    [string]$EngineDir,
    [string]$Manifest,
    [string]$SchemaDir,
    [ValidateSet('Assets', 'Cloud')][string]$Into = 'Cloud',
    [switch]$BeforeFetch
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DrnOps.Common.ps1')
if (-not $InstallRoot -and -not $DataRoot) { Write-Output 'INSTALL CHECK FAILED: give -InstallRoot and/or -DataRoot.'; exit 1 }

$errors = 0
if ($InstallRoot) {
    $r = New-DrnReport
    $root = Get-DrnFullPath $InstallRoot
    $projects = @(Get-ChildItem -LiteralPath $root -Filter '*.sbproj' -File -ErrorAction SilentlyContinue)
    if ($projects.Count -ne 1) { $r.Errors.Add("expected one .sbproj in $root, found $($projects.Count)") }
    else {
        try {
            $p = [IO.File]::ReadAllText($projects[0].FullName) | ConvertFrom-Json
            if ($p.Ident -ne 'darkrp_next' -or $p.Type -ne 'game') { $r.Errors.Add("$($projects[0].Name): not the darkrp_next game (Ident '$($p.Ident)', Type '$($p.Type)')") }
            foreach ($key in 'MenuScene', 'StartupScene', 'SystemScene') {
                $scene = $p.Metadata.PSObject.Properties[$key]
                if ($null -eq $scene -or -not $scene.Value) { $r.Errors.Add("$($projects[0].Name): Metadata.$key is not set"); continue }
                if (-not (Test-Path -LiteralPath (Join-Path $root ('Assets/' + $scene.Value)))) { $r.Errors.Add("Metadata.$key points to Assets/$($scene.Value), which is missing") }
                else { $r.Notes.Add("$key Assets/$($scene.Value) present") }
            }
            $r.Notes.Add("$($projects[0].Name): $($p.Title), TickRate $($p.Metadata.TickRate), MaxPlayers $($p.Metadata.MaxPlayers)")
        } catch { $r.Errors.Add("$($projects[0].Name): not valid JSON") }
    }
    foreach ($need in 'Code/Roleplay', 'Localization/en', 'ProjectSettings') {
        if (-not (Test-Path -LiteralPath (Join-Path $root $need))) { $r.Errors.Add("$need is missing") }
    }
    if ((Test-Path -LiteralPath (Join-Path $root 'SANDBOX-FILES.txt')) -and -not $BeforeFetch) {
        $at = $DrnSandboxTargets[$Into]
        $names = @(Get-DrnSandboxNames $root $Into)
        $lack = @($names | Where-Object { -not [IO.File]::Exists((Join-Path (Join-Path $root $at) $_)) })
        $fetch = "run Tools/Ops/Get-SandboxAssets.ps1$(if ($Into -eq 'Assets') { ' -Into Assets' })"
        if ($lack.Count * 100 -gt $names.Count) { $r.Errors.Add("$($lack.Count) of $($names.Count) Sandbox files are not in $at (first: $($lack[0])): $fetch") }
        elseif ($lack.Count) { $r.Warnings.Add("$($lack.Count) Sandbox files are not in $at (first: $($lack[0]))") }
        else { $r.Notes.Add("$($names.Count) Sandbox files present in $at") }
        if ($Into -eq 'Cloud') {
            $sent = @($names | Where-Object { [IO.File]::Exists((Join-Path (Join-Path $root 'Assets') $_)) })
            if ($sent.Count) { $r.Errors.Add("$($sent.Count) Sandbox files are in Assets and would be sent to players (first: $($sent[0])): unpack the bundle into an empty folder and $fetch") }
        }
    }
    if ($Manifest) {
        $m = Read-DrnManifest $Manifest
        if ($m.Kind -ne 'Install') { $r.Errors.Add('-Manifest is not an install manifest') }
        else {
            foreach ($d in (Compare-DrnManifest $m $root)) {
                if ($d.StartsWith('unexpected: ')) { $r.Warnings.Add($d) } else { $r.Errors.Add($d) }
            }
            $r.Notes.Add("compared $($m.FileCount) files with the manifest from $($m.CreatedUtc) $($m.Label)")
        }
    }
    if (-not $SchemaDir) { $SchemaDir = Join-Path $root 'Docs/Configuration' }
    Write-DrnReport $r "Install $root"
    $errors += $r.Errors.Count
}
if (-not $SchemaDir -or -not (Test-Path -LiteralPath $SchemaDir)) { $SchemaDir = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'Docs/Configuration' }
if (-not (Test-Path -LiteralPath $SchemaDir)) { Write-Output 'NOTE no schema folder found: configuration files are only checked as JSON.'; $SchemaDir = $null }

if ($EngineDir) {
    $r = New-DrnReport
    if (-not (Test-Path -LiteralPath (Join-Path $EngineDir 'sbox-server.exe'))) { $r.Errors.Add("sbox-server.exe not found in $EngineDir") } else { $r.Notes.Add('sbox-server.exe present') }
    Write-DrnReport $r "Engine $EngineDir"
    $errors += $r.Errors.Count
}

if ($DataRoot) {
    $r = Test-DrnData $DataRoot $SchemaDir
    Write-DrnReport $r "Data $(Get-DrnFullPath $DataRoot)"
    $errors += $r.Errors.Count
}

if ($errors -gt 0) { Write-Output "INSTALL CHECK FAILED: $errors errors."; exit 1 }
Write-Output 'INSTALL CHECK OK'
exit 0
