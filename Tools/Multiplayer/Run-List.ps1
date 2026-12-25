# MAIN's priority list: one Run.ps1 per name, one after the other, going on after a failed one. Each run keeps its whole
# results folder (results.md, server logs, pictures of both players) under .data_drn\runs\multiplayer\list\<time>\.
# Before each start it waits for the build lock and for free memory. Close the editor first.
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run-List.ps1
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run-List.ps1 -From party      again from one name on
param([string]$From, [string]$Only, [double]$WantGB = 6)
#   ... -File Tools/Multiplayer/Run-List.ps1 -Only absent-owner,property,reload-build      these names, in this order
$names = 'absent-owner', 'property', 'tenancy', 'party', 'safeguard-page', 'vests', 'spectate', 'reload-build', 'sync', 'courier', 'crash'
if ($Only) { $names = @($Only -split '[,\s]+' | Where-Object { $_ }) }
if ($From) {
    $at = [array]::IndexOf($names, $From)
    if ($at -lt 0) { throw "Not in the list: $From" }
    $names = $names[$at..($names.Count - 1)]
}
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
$results = "$repo\.data_drn\runs\multiplayer\results"
$list = "$repo\.data_drn\runs\multiplayer\list\$(Get-Date -Format 'MMdd-HHmm')"
$null = New-Item -ItemType Directory -Force $list
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
function Get-Free { [math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB, 1) }
function Wait-For([scriptblock]$test, [int]$minutes) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (!(& $test)) { if ($watch.Elapsed.TotalMinutes -ge $minutes) { return $false }; Start-Sleep 20 }
    $true
}
function Write-Summary([string]$line) { "$(Get-Date -Format 'HH:mm')  $line" | Tee-Object -FilePath "$list\summary.txt" -Append }

$n = 0
foreach ($name in $names) {
    $n++
    $tag = '{0:00}-{1}' -f $n, $name
    if (!(Wait-For { !(Test-Path -LiteralPath $lock) } 30)) { Write-Summary "$tag NOT STARTED: the build lock stayed held"; continue }
    $null = Wait-For { (Get-Free) -ge $WantGB } 15
    $free = Get-Free
    if ($free -lt 3) { Write-Summary "$tag NOT STARTED: only $free GB free"; continue }
    Write-Summary "$tag starting, $free GB free"
    $started = Get-Date
    powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\Run.ps1" -Only $name *> "$list\$tag.log"
    $code = $LASTEXITCODE
    $minutes = [int]((Get-Date) - $started).TotalMinutes
    $table = Get-Item -LiteralPath "$results\results.md" -ErrorAction SilentlyContinue
    # MAIN: if the first run fails because of the setup and not the game, stop instead of spending the whole list.
    if (!$table -or $table.LastWriteTime -lt $started) {
        Write-Summary "$tag exit $code, $minutes min, NO RESULTS: see $tag.log"
        if ($n -eq 1) { Write-Summary 'LIST STOPPED: the first run gave no results'; exit 2 }
        continue
    }
    Copy-Item -LiteralPath $results -Destination "$list\$tag" -Recurse
    $rows = @(Get-Content -LiteralPath $table.FullName)
    $count = @{}
    foreach ($status in 'PASS', 'FAIL', 'SEE', 'SKIP') { $count[$status] = @($rows -match "^\| $status ").Count }
    $pictures = @(Get-ChildItem -LiteralPath "$list\$tag\shots" -File -ErrorAction SilentlyContinue).Count
    $disturbed = if (@($rows -match 'window [AB] disturbed').Count) { ', DISTURBED: a test window was resized' } else { '' }
    Write-Summary "$tag exit $code, $minutes min, PASS $($count.PASS) FAIL $($count.FAIL) SEE $($count.SEE) SKIP $($count.SKIP), $pictures pictures$disturbed"
    # A stopped scenario, a client that did not come up, or a helper or probe that answers with an error.
    $broken = @($rows -match '^\| FAIL ' -match 'scenario stopped|did not start|did not join|restarting a process failed|\bERR[: ]|does not compile|no such (object|type|member)')
    if ($n -eq 1 -and $broken) { Write-Summary "LIST STOPPED: setup failure in the first run: $($broken[0])"; exit 2 }
}
Write-Summary "ALL DONE: $list"
