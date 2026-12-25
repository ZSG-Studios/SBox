# The pack scripts refuse a workspace inside the game project, and .data_drn is inside it. For these checks only, the
# user allowed a scratch folder beside the project (2026-12-24). Dot-source after DataFolder.ps1 and call
# Remove-DrnOutsideScratch in a finally block: it gives TEMP back and deletes the folder.
$drnOutsideOld = $env:TEMP, $env:TMP
$drnOutside = Join-Path (Split-Path (Resolve-Path "$PSScriptRoot/../..").Path) ('drn-check-scratch-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $drnOutside | Out-Null
$env:TEMP = $env:TMP = $drnOutside
function Remove-DrnOutsideScratch {
    $env:TEMP, $env:TMP = $drnOutsideOld
    Remove-Item -LiteralPath $drnOutside -Recurse -Force
}
