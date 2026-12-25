# Dot-source. Everything a build, test, check or run writes goes under <repo>\.data_drn (Work Brief, "One data folder").
# It is not .drn-data, which holds the live saves. Tools/Clean-Data.ps1 empties it.

function Get-DrnData {
    param([ValidateSet('build', 'test', 'runs', 'evidence', 'tmp')][string]$Kind, [string]$Name)
    # A copy of the project inside .data_drn (PreReport -Paths) uses the real folder, not one inside itself.
    $repo = (Split-Path $PSScriptRoot) -replace '\\\.data_drn\\.*$', ''
    Join-Path $repo ".data_drn\$Kind\$Name"
}

# Points this process, and everything it starts, at .data_drn\tmp\<name> for temporary files. Git is told not to look
# above .data_drn, so a fixture or copy there is never read as part of the repository around it (there "git apply"
# silently skips every file). Take %TEMP%\drn-build.lock before calling this. Give the result to Undo-DrnTemp.
function Use-DrnTemp {
    param([string]$Name)
    $old = @{}
    foreach ($key in 'TEMP', 'TMP', 'GIT_CEILING_DIRECTORIES') { $old[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
    $temp = (New-Item -ItemType Directory -Force (Get-DrnData tmp $Name)).FullName
    $env:TEMP = $env:TMP = $temp
    $env:GIT_CEILING_DIRECTORIES = $temp -replace '\\tmp\\.+$', ''
    $old
}

function Undo-DrnTemp {
    param($Old)
    foreach ($key in $Old.Keys) { [Environment]::SetEnvironmentVariable($key, $Old[$key], 'Process') }
}
