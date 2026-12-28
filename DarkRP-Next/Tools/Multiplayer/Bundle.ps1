# The server bundle, used the way someone who only has Docs/Release/Hosting.md would: made by Tools/Release, copied, checked
# with its own install check, started with an empty data folder and no settings, and joined by a player it has never seen.
# Three things differ from the guide, all for safety on this PC: the copy has its own ident, so it never opens
# data/local/darkrp_next; its lobby is private and hidden; and it gets a password and local ports.
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Bundle.ps1
. "$PSScriptRoot\Lib.ps1"
. "$PSScriptRoot\State.ps1"
$Mp.Out = "$($Mp.Repo)\.data_drn\runs\multiplayer"
$pause = "$($Mp.Out)\pause"
if (Test-Path -LiteralPath $pause) { "Paused: $pause is there. Delete it to run."; exit 3 }
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
try { $null = New-Item -ItemType File -Path $lock -Value 'multiplayer-run' } catch { throw "Another build or test run holds $lock" }
$made = "$($Mp.Repo)\.data_drn\runs\platform\bundle\stage"
try {
    Stop-Session
    $Mp.Low = $true
    Initialize-Run
    Remove-Stage
    $null = New-Item -ItemType Directory -Force $Mp.Stage, "$($Mp.Stage)\probes"
    $Mp.Scenario = 'bundle'

    # Its own process: the release script sets its own environment and ends with exit.
    $ErrorActionPreference = 'Continue'
    $out = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$($Mp.Repo)\Tools\Release\Test-DedicatedBundle.ps1" -Keep 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    [IO.File]::WriteAllLines("$($Mp.Stage)\bundle-check.txt", [string[]]$out)
    Check 'U5-17' 'Tools/Release makes the bundle and its checks pass' ($code -eq 0) (($out | Where-Object { $_ -match '^\[FAIL\]|FAILED' } | Select-Object -First 4) -join ' / ')
    if ($code -ne 0) { throw 'No bundle to start. See bundle-check.txt.' }

    # Hosting.md 1: copy it to the server's folder and check it in place.
    $server = "$($Mp.Stage)\server"
    Move-Item -LiteralPath $made $server
    $out = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$server\Tools\Ops\Get-SandboxAssets.ps1" -InstallRoot $server -SandboxFolder "$($Mp.Engine)\addons\sandbox" -Into Cloud | ForEach-Object { "$_" })
    Check 'U5-17' 'the server''s Sandbox files are fetched from the s&box install' ($LASTEXITCODE -eq 0) (($out | Select-Object -First 3) -join ' / ')
    $out = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$server\Tools\Ops\Test-DrnInstall.ps1" -InstallRoot $server -EngineDir $Mp.Engine | ForEach-Object { "$_" })
    Check 'U5-17' 'the bundle''s own install check passes where it was copied to' ($LASTEXITCODE -eq 0) (($out | Select-Object -Last 3) -join ' / ')

    # The safety changes named at the top.
    $p = [IO.File]::ReadAllText("$server\darkrp_next.sbproj") | ConvertFrom-Json
    $p.Ident = $Mp.Run
    $Mp.Game = "$server\$($Mp.Run).sbproj"
    $utf8 = New-Object Text.UTF8Encoding $false
    [IO.File]::WriteAllText($Mp.Game, ($p | ConvertTo-Json -Depth 20), $utf8)
    Remove-Item -LiteralPath "$server\darkrp_next.sbproj"
    [IO.File]::WriteAllText("$($Mp.Stage)\$($Mp.Run).sbproj", '{}', $utf8)   # Remove-Stage finds this run's data by this name
    Set-PrivateLobby $server
    Use-InstalledSandbox $server
    if (Test-Path -LiteralPath (Split-Path $Mp.Data)) { throw "The data folder is not new: $(Split-Path $Mp.Data)" }

    # Hosting.md 2 and 3: no settings at all, then start.
    Use-RunTemp
    Start-TestServer
    $lines = @(Get-ServerLog)
    $fatal = @($lines | Where-Object { $_ -match 'error CS\d|Failed to load startup scene|game\.load fail|[Mm]issing prefab|Couldn''t find' })
    Check 'H1-01' 'the bundle starts with no settings and without compile, load or prefab errors' ($fatal.Count -eq 0) (($fatal | Select-Object -First 5) -join ' / ')
    $errors = @($lines | Where-Object { $_ -match 'Exception|\berror\b' })
    if ($errors.Count) { See 'H1-01' "$($errors.Count) error or exception lines in the bundle's log, first: $(($errors | Select-Object -First 3) -join ' / ')" }
    See 'H1-01' "What 'status' answers a server owner who looks for the lobby id: $((Send-Console Server 'status') -replace '\s+', ' ')"

    # A player the server has never seen.
    Start-TestClient B
    Expect 'H1-01' 'the new player stands in the city' (Wait-Ask Server 'player(B).Health' '^[1-9]' 20) '^[1-9]'
    foreach ($type in 'CameraComponent', 'HudLayer', 'SpawnMenuHost', 'DrnPlayerHud') { Expect 'U1-05' "the new player's client has a $type" (Ask B "find($type).count") '^[1-9]' }
    $money = Get-Money B
    Expect 'H1-01' 'the new player gets the shipped starting balance' "$($money.Bank)" "^$(Ask Server 'RpConfig.Current.StartingBalance')$"
    See 'U1-05' 'screenshot verdict, B''s picture: the city and the complete HUD on the bundle server.'

    # A server owner's first restart.
    $null = Send-Console B 'disconnect'
    Restart-Server
    Check 'H1-11' 'the player joins again after the owner restarts the server' (Restart-Client B) ''
    $now = Get-Money B
    Check 'H1-11' 'and still has the money' ($now.Bank -eq $money.Bank -and $now.Cash -eq $money.Cash) "$($money.Bank)/$($money.Cash) -> $($now.Bank)/$($now.Cash)"
    See 'H1-01' 'Not covered: joining by lobby id through Steam''s relay, which needs a second real Steam account, and the released engine: this is the master build.'
}
catch { Add-Result 'FAIL' '-' 'bundle run stopped' $_.Exception.Message }
finally {
    if ($Mp.Stage -and (Test-Path -LiteralPath $Mp.Stage)) { "Results: $(Save-Results)" }
    Stop-Run
    Remove-Item -LiteralPath $lock -Force -ErrorAction SilentlyContinue
}
if (@($Mp.Results | Where-Object Status -eq 'FAIL').Count) { exit 1 }
