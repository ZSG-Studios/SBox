# Dot-source after ..\Lib.ps1. Drive runs Drive.cs steps on a test client: keys and mouse from inside the game.
$script:DriveSource = "$PSScriptRoot\Drive.cs"
function Drive([ValidateSet('A', 'B')][string]$who, [string[]]$steps) {
    $source = Get-Content -LiteralPath $script:DriveSource -Raw -Encoding UTF8
    $quoted = ($steps | ForEach-Object { '@"' + $_.Replace('"', '""') + '"' }) -join ', '
    $path = "$($Mp.Stage)\probes\drive-$who-$([guid]::NewGuid().ToString('N').Substring(0, 8)).cs"
    [IO.File]::WriteAllText($path, $source.Replace('__LINES__', $quoted))
    $out = Invoke-Cli $who 'run_csharp' @{ path = $path.Replace('\', '/') }
    $out -split "`r?`n" | ForEach-Object { if ($_ -match 'ERR:') { Write-Host "  drive $who : $_" }; $_ }
}

# A test client never has window focus, and without it the M menu, notices, the party card and private replies are not
# drawn. Enter-Focus tells that client's engine it has focus (Drive.cs 'focus': inside the game only; no window is ever
# focused) and skips the first-visit introduction, which opens a moment later. Exit-Focus closes the M menu if it is open
# and undoes it. Close other screens (scoreboard, store) yourself before Exit-Focus.
function Enter-Focus([ValidateSet('A', 'B')][string]$who) {
    $null = Drive $who 'focus'
    Start-Sleep 4
    if (@(Drive $who 'find:text=Skip')[0] -match '^[1-9]') { $null = Drive $who 'click:text=Skip' }
}
function Exit-Focus([ValidateSet('A', 'B')][string]$who) {
    # Escape with nothing open would bring up the engine's own menu.
    if (@(Drive $who 'find:type=DrnMenuShell')[0] -match '^[1-9]') { $null = Drive $who 'tap:escape' }
    $null = Drive $who 'blur'
}
