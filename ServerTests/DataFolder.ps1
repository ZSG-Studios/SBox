# Dot-source before writing anything or calling dotnet: temporary files go to .data_drn\tmp\qa, not %TEMP%
# (Work Brief, "One data folder"). A runner that already points TEMP under .data_drn (Tools/Test-All.ps1) is left alone.
. (Join-Path $PSScriptRoot '..\Tools\DataRoot.ps1')
# A script keeps $drnTempOld and gives it back in a finally block, so a shell that runs a check directly is left as it
# was (later scripts look for drn-build.lock in TEMP). Dot-source this file only in such a script, or in a function.
$drnTempOld = if ($env:TEMP -notmatch '\\\.data_drn\\') { Use-DrnTemp 'qa' }
function Restore-DrnTemp($Old) { if ($Old) { Undo-DrnTemp $Old } }
$env:MSBUILDDISABLENODEREUSE = '1'
$env:UseSharedCompilation = 'false'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
