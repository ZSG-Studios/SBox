<#
.SYNOPSIS
    Fails if one of Buildkit's addon folders would be missing from the published package, or if a .server.csx
    would be in it. Reads the project's Resources rules and the files; no editor, engine or upload.
.DESCRIPTION
    Scripts and loose files reach a package only through Resources rules (PublishUsedAssetsOnly): nothing in a
    scene points at them. The matching below is the engine's (Sandbox.Engine/Resources/ResourceRules.cs): the
    last matching line wins, * and ? also cross folders, case does not matter.
    This is not the editor's publisher preview: look at that once before a release.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Release/Test-AddonPackaging.ps1
#>
[CmdletBinding()]
param(
    [string]$Root,
    [string]$Project
)
$ErrorActionPreference = 'Stop'
if (!$Root) { $Root = Split-Path (Split-Path $PSScriptRoot) }
if (!$Project) { $Project = Join-Path $Root 'darkrp_next.sbproj' }
. (Join-Path (Split-Path $PSScriptRoot) 'Sandbox\Common.ps1')

$rules = New-Object Collections.Generic.List[object]
foreach ($line in ([IO.File]::ReadAllText($Project) | ConvertFrom-Json).Resources -split "`n") {
    $text = $line.Trim()
    if (!$text -or $text.StartsWith('#') -or $text.StartsWith('//')) { continue }
    $exclude = $text.StartsWith('!')
    if ($exclude) { $text = $text.Substring(1).Trim() }
    $text = '/' + $text.Replace('\', '/').TrimStart('/')
    if ($text.EndsWith('/')) { $text += '*' }
    $regex = '^' + [regex]::Escape($text).Replace('\*', '.*').Replace('\?', '.') + '$'
    $rules.Add(@{ Exclude = $exclude; Regex = New-Object regex($regex, 'IgnoreCase') })
}
# The names one asset goes by; the last rule matching any of them decides.
function Test-Published([string[]]$Names) {
    for ($i = $rules.Count - 1; $i -ge 0; $i--) {
        foreach ($name in $Names) { if ($rules[$i].Regex.IsMatch($name)) { return !$rules[$i].Exclude } }
    }
    $false
}

$failed = 0
foreach ($folder in $SandboxAddonNames) {
    $at = Join-Path (Join-Path $Root 'Assets') $folder
    $missing = New-Object Collections.Generic.List[string]
    $leaked = New-Object Collections.Generic.List[string]
    $shipped = 0; $server = 0
    if (Test-Path -LiteralPath $at) {
        $base = (Get-Item -LiteralPath $at -Force).FullName.TrimEnd('\')
        foreach ($file in [IO.Directory]::EnumerateFiles($base, '*', 'AllDirectories')) {
            $path = "/$folder/" + $file.Substring($base.Length + 1).Replace('\', '/')
            if ($path -match '\.server\.csx$') {
                $server++
                if (Test-Published $path) { $leaked.Add($path) }
                continue
            }
            # Sources the publisher never ships, and textures that travel with the material using them.
            if ($path -match '\.(meta|fbx|png|jpg|tga|vtex_c)$') { continue }
            $names = switch -Regex ($path) {
                '\.(csx|scss|txt)$' { , @($path) }
                '\.(lang|vmdl|vmat|prefab|sent|ag|anim|sound|vsnd)(_c)?$' { $bare = $path -replace '_c$', ''; , @($bare, "${bare}_c") }
                '\.wav$' { $bare = $path -replace '\.wav$', '.vsnd'; , @($bare, "${bare}_c", $path) }
                default { $null }
            }
            if ($null -ne $names -and (Test-Published $names)) { $shipped++ } else { $missing.Add($path) }
        }
    }
    $ok = $shipped -gt 0 -and !$missing.Count -and !$leaked.Count
    if (!$ok) { $failed++ }
    Write-Output ("[{0}] {1}: {2} files packaged, {3} missing, {4} server scripts kept out, {5} leaked" -f
        $(if ($ok) { 'PASS' } else { 'FAIL' }), $folder, $shipped, $missing.Count, ($server - $leaked.Count), $leaked.Count)
    if (!(Test-Path -LiteralPath $at)) { Write-Output "    the folder is not there (Tools/Sandbox/Get-Addons.ps1)" }
    $missing | Select-Object -First 3 | ForEach-Object { Write-Output "    missing $_" }
    $leaked | Select-Object -First 3 | ForEach-Object { Write-Output "    server script in the package: $_" }
}
if ($failed) { Write-Output "[addons] FAILED: $failed of $($SandboxAddonNames.Count) folders"; exit 1 }
Write-Output "[addons] all $($SandboxAddonNames.Count) folders are in the package, no server scripts"
exit 0
