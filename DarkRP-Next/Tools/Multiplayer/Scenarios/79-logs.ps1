# Rows: L-01 to L-05. Each clause of those rows has its entry in the server's log files, and a player without staff rights
# cannot search them. Performs what a script can do here; the rest must have been done by an earlier scenario of this run
# (the data folder is new for every run, so every entry read belongs to it). The list is Docs/Logging.md, "Two-player proof".
$since = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
foreach ($who in 'A', 'B') { $null = Ask $who "GameManager.RoleplayCommand('citizen')" }
Start-Sleep 4
$null = Ask A "GameManager.SetFirstCharacterName('Log Tester', false)"
Start-Sleep 2   # one request a quarter second: a second one sent at once is dropped
$named = (Ask Server 'GameManager.Current.characterNames.Get(A)') -match 'Log Tester'
$null = Ask A "GameManager.RoleplayCommand('courier')"
Start-Sleep 1
foreach ($line in 'log-chat-1', '/p log-party-1', '/b log-business-1') { $null = Ask A "chat.Say('$line')"; Start-Sleep 1 }
$null = Ask A "DrnComms.SendMessage(B, 'log-private-1', new)"
$null = Ask Server 'GameManager.profiles.CreditOnce(A, 77, new, false)'
$null = Ask B "GameManager.Spawn('prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl')"
Start-Sleep 3
$null = Send-Console B 'undo'
$null = Buy-Store
$null = Invoke-Script Server "$PSScriptRoot\logs-hit.cs" @{ ATTACKER = $Mp.A; VICTIM = $Mp.B; DAMAGE = '5' }
Start-Sleep 1
$null = Invoke-Script Server "$PSScriptRoot\logs-hit.cs" @{ ATTACKER = $Mp.A; VICTIM = $Mp.B; DAMAGE = '1000' }
Start-Sleep 6
$null = Ask Server 'kill(B)'
Start-Sleep 2
# More reads at once than the read budget allows.
$null = Invoke-Probe B @(1..20 | ForEach-Object { "DrnStaffAdmin.Send(new, 'access', '', '', 0)" })
$null = Ask B 'watch(DrnLogLink.Replied)'
$null = Ask B "DrnLogLink.Send(new, '{}')"
Expect-Soon 'L-01' 'a player without staff rights cannot search the log' { Ask B 'seen(DrnLogLink.Replied)' } 'False' 18
$null = Ask A "GameManager.RoleplayCommand('citizen')"
$null = Restart-Client A
Start-Sleep 5   # the server writes its queue every 2 s

$folder = "$(Split-Path $Mp.Data)\drn_logs"
$logAll = @(Get-ChildItem -LiteralPath $folder -Filter *.jsonl -ErrorAction SilentlyContinue | Get-Content -Encoding UTF8 |
    ForEach-Object { try { $_ | ConvertFrom-Json } catch {} })
$rows = @($logAll | Where-Object { $_.t -ge $since })
Check 'L-01' 'the server writes log files' ($rows.Count -gt 0) "$($rows.Count) entries since this scenario started, $($logAll.Count) in the run, in $folder"

# Categories: DrnLogCategory in Modules/Logging/Shared/DrnLog.Types.cs.
function Find-Log($entries, [int]$category, [string]$action, [string]$account, [string]$text) {
    @($entries | Where-Object { $_.c -eq $category -and $_.a -match $action -and (!$account -or $_.u -eq $account) -and "$($_.d)" -match $text })
}
# Done above: the entry must be among those written since this scenario started.
function Own([string]$row, [string]$clause, [int]$category, [string]$action, [string]$account = '', [string]$text = '') {
    Check $row "$clause is logged" (@(Find-Log $rows $category $action $account $text).Count -gt 0) ''
}
# Done by an earlier scenario. Not in the log: a failure when that scenario ran, otherwise left for a person.
function Earlier([string]$row, [string]$clause, [int]$category, [string]$action, [string[]]$by) {
    if (@(Find-Log $logAll $category $action '' '').Count -gt 0) { Check $row "$clause is logged" $true ''; return }
    $ran = @($Mp.Results | Where-Object { $by -contains $_.Scenario -and $_.Status -ne 'SKIP' })
    if ($ran.Count) { Check $row "$clause is logged" $false "no entry, though $($by -join ', ') ran" }
    else { See $row "No log entry for ${clause}: do it in the game$(if ($by) { " or run $($by -join ', ') first" }), then read drn_logs." }
}

Own 'L-02' 'a join' 0 '^joined$' $Mp.A
Own 'L-02' 'a leave' 0 '^left$' $Mp.A
if ($named) { Own 'L-02' 'a character name' 0 '^character name$' $Mp.A 'Log Tester' }
else { Earlier 'L-02' 'a character name' 0 '^character name$' @() }
Own 'L-02' 'local chat' 1 '^local$' $Mp.A 'log-chat-1'
Own 'L-02' 'party chat' 1 '^party$' $Mp.A 'log-party-1'
Own 'L-02' 'business chat' 1 '^business$' $Mp.A 'log-business-1'
Own 'L-02' 'a private message' 2 '.' $Mp.A 'log-private-1'
Earlier 'L-02' 'a letter' 2 '^letter' @('mail')
Earlier 'L-02' 'a board post' 1 '^board post$' @('mail')
Own 'L-02' 'a job change' 8 '^job changed$' $Mp.A
Earlier 'L-02' 'a command' 4 '^(government|vote cast)$' @('government')

Own 'L-03' 'a death' 3 '^(died|suicide|killed)$'
Own 'L-03' 'a kill by another player' 3 '^killed$' $Mp.A
Own 'L-03' 'damage' 3 '^damage' $Mp.A
Earlier 'L-03' 'an arrest or warrant' 4 '^(city record|custody )' @('custody', 'police')
Earlier 'L-03' 'a demotion or vote' 4 '^(vote cast|government)$' @('government', 'election')
Earlier 'L-03' 'a law' 4 '^government$' @()

Own 'L-04' 'a spawn' 5 '^spawned$' $Mp.B
Own 'L-04' 'a removal' 5 '^undo$' $Mp.B
Earlier 'L-04' 'a tool use or duplication' 5 '^tool$' @()
Earlier 'L-04' 'a physgun pickup of another''s thing' 5 '^physgun (pickup|refused)$' @()
Earlier 'L-04' 'a property purchase' 6 '^bought$' @('property')
Earlier 'L-04' 'a lock or door' 6 '^(locked|unlocked|door |keypad)' @('property', 'party-doors', 'door-gates')

Own 'L-05' 'a bank credit' 7 '.' $Mp.A '\$77'
Earlier 'L-05' 'a transfer' 7 '^transfer$' @('money')
Earlier 'L-05' 'a purchase' 7 '^purchase$' @('items', 'money')
Earlier 'L-05' 'an item movement' 7 '^(item drop|items received|item removed)$' @('items', 'loadouts')
Own 'L-05' 'a refused search' 10 '^logs\.search refused$' $Mp.B
Own 'L-05' 'a rate-limit hit' 10 '^rate limit$' $Mp.B
See 'L-02,L-04' ('Read the files for anything odd. Actions logged in this run: ' + (($logAll | Group-Object a | ForEach-Object { "$($_.Name) x$($_.Count)" }) -join ', '))
