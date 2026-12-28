# Rows: H1-08, H1-14, H2-14, U2-33. Runs after the restart scenario.
# A second server on the same data folder must not take the writer's claim.
$port = $Mp.Port + 10
$arguments = "-mcp +game `"$($Mp.Game)`" +net_allow_local 1 +net_hide_address 1 +net_local_port $port +port $($port + 1) +net_query_port $($port + 2) +hostname $($Mp.Run)-second +sv_password $($Mp.Key)"
if ((Get-FreeGB) -lt 3) {
    See 'H1-08' 'Not enough free memory to start a second server; run it on a quieter machine.'
} else {
    $second = Start-ServerProcess $arguments second
    Set-Cap Server $second
    try {
        $null = Wait-Until { $second.HasExited -or (Select-String -LiteralPath "$($Mp.Stage)\second.out" -Pattern 'stores placed on|data folder' -Quiet) } 600
        Start-Sleep 10
        $lines = @(Select-String -LiteralPath "$($Mp.Stage)\second.out" -Pattern 'data folder' | ForEach-Object Line)
        Check 'H1-08' 'the second server is refused the data folder' ($lines.Count -gt 0 -and !($lines -match 'claimed by this server')) ($lines -join ' / ')
    } finally {
        if (!$second.HasExited) { Stop-Process -Id $second.Id -Force }
    }
}

$files = @(Get-ChildItem -LiteralPath $Mp.Data -Recurse -File | ForEach-Object { $_.FullName.Substring($Mp.Data.Length + 1) })
See 'H2-14' "Config, records, backups and logs should sit apart. Data folder: $(($files | Select-Object -First 40) -join ', ')"
See 'U2-33' "A's saved layout after the restart: $(Ask A 'DrnLoadout.Layout'). It must hold 3 bars of 10, the active bar and a revision."

# H1-14: switch Jobs off, restart, and see it refused.
Set-ServerData 'settings.json' '{"VoteDurationSeconds":20,"StartingBalance":20000,"Modules":{"Jobs":false}}'
Restart-Server
$before = Get-JoinCount
$null = Send-Console A 'connect local'
if (Wait-Until { (Get-JoinCount) -gt $before } 120) {
    Start-Sleep 6
    $null = Ask A "GameManager.RoleplayCommand('courier')"
    Expect-Soon 'H1-14' 'the courier command is refused with a reason' { Ask A "GameManager.Current.privateReplies.entries.pick('Text')" } 'Jobs are disabled' 19
    Expect 'H1-14' 'with Jobs switched off the courier job cannot be taken' (Get-PlayerJob A) 'Citizen'
} else { Check 'H1-14' 'A rejoins after the settings change' $false '' }
See 'H1-14' 'Repeat for the other module switches and for one shop item and job switched off by id.'
Set-ServerData 'settings.json' '{"VoteDurationSeconds":20,"StartingBalance":20000}'
# Put the run back as it was: Jobs on again and the players in the city.
Restart-Server
foreach ($who in 'A', 'B') {
    if ($Mp.Procs[$who] -and !$Mp.Procs[$who].HasExited) {
        $before = Get-JoinCount
        $null = Send-Console $who 'connect local'
        $null = Wait-Until { (Get-JoinCount) -gt $before } 120
    }
}
