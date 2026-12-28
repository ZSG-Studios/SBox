# The add-on limits' one-time import on a running server (Sandbox-Move, step E). ServerTests/AddonLimits covers our own
# code; only a real engine shows that it hands the value the Extender saved to our declaration of the same name, so run
# this on the master build and on the released engine. The old value is written by the engine itself, at a normal quit.
# It sits in the settings file every game of this engine folder shares: close an editor that runs from the same folder
# first, or it may write its own copy back. The text found at the start is put back at the end, and the closing quit saves it.
function Invoke-Limits([string]$mode = 'get', [string]$text = '', [string]$id = '') {
    "$(Invoke-Script Server "$PSScriptRoot\addon-limits.cs" @{ MODE = $mode; TEXT = $text; ID = $id })".Trim()
}
function Get-OldText { [regex]::Match((Invoke-Limits), 'text:(\S*)').Groups[1].Value }
function Get-Stack([string]$limit) { Ask Server "StackServerHost.Policy().$limit" }
$folder = "$(Split-Path $Mp.Data)\drn_addon_limits"
function Get-Store { "$(Get-ChildItem -LiteralPath $folder -Recurse -Filter *.limits -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1 | ForEach-Object { [IO.File]::ReadAllText($_.FullName) })" }

$sample = 'stack.max_per_stack=12&stack.stacks_per_minute=lots&safeguard.pushspeed=90&circuit.web_anyone=1'
$was = Get-OldText
try {
    $null = Invoke-Limits 'old' $sample
    foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
    Stop-Instance 'Server'
    # This run's own test data: a first start has no store of ours yet.
    if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
    Copy-Item "$($Mp.Stage)\server.out" "$($Mp.Stage)\server-before-limits.out" -Force
    Start-TestServer
    $text = Get-OldText
    Check 'MOVE-E' 'the engine gives the saved text to our declaration' ($text -eq $sample) "'$text'"
    Expect 'MOVE-E' 'Stack has the old limit' (Get-Stack 'MaxPerStack') '^12$'
    Expect 'MOVE-E' 'an unusable value leaves the default' (Get-Stack 'MaxStacksPerMinute') '^30$'
    $rule = Ask Server "find(SafeguardHost).first.Physics.Rules.PushSpeed"
    Expect 'MOVE-E' 'Safeguard has the old limit' $rule '^90$'
    Check 'MOVE-E' 'one log line for the import and one for the unusable value' (@(Get-ServerLog 0 'Add-on limits: took over 2 ').Count -eq 1 -and @(Get-ServerLog 0 'Add-on limit stack\.stacks_per_minute').Count -eq 1) ''
    Check 'MOVE-E' 'the import is on disk' ((Get-Store) -match '"stack\.max_per_stack":"12"') $folder

    $set = Invoke-Limits 'set' '20' 'stack.max_per_stack'
    Check 'MOVE-E' 'a change is on disk at once' ($set -match 'True' -and (Get-Store) -match '"stack\.max_per_stack":"20"') $set
    Restart-Server
    Expect 'MOVE-E' 'the second start keeps the changed limit' (Get-Stack 'MaxPerStack') '^20$'
    $text = Get-OldText
    Check 'MOVE-E' 'with the old text still there, unchanged and not imported again' ($text -eq $sample -and !(Get-ServerLog 0 'Add-on limits: took over')) "'$text'"
} finally {
    $null = Invoke-Limits 'old' $was
    foreach ($who in 'A', 'B') { $null = Send-Console $who 'connect local' }
}
