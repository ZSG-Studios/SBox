# Rows: P-30, R-40, R-43. Staff groups, hierarchy, a ban and revocation, each across a server restart.
# Like Run-Input.ps1, the STAGED copy (under .data_drn) is widened to accept the test accounts as staff SteamIDs; the change
# is taken out again at the end. The repository is not changed. A real Steam staff account stays unproven.
$roles = "$($Mp.Stage)\Code\Roleplay\Configuration\ModerationRoles.Server.cs"
$old = 'if ( account <= IndividualBase || account > IndividualBase + uint.MaxValue )'
$new = "if ( (account <= IndividualBase || account > IndividualBase + uint.MaxValue) && account != $($Mp.A)L && account != $($Mp.B)L )"
$original = [IO.File]::ReadAllText($roles)
if (!$original.Contains($old)) { Check 'P-30' 'the SteamID check is where this scenario expects it' $false $roles; return }

function Restart-Staff {
    foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
    $null = Restart-Server
}
function Send-Staff([string]$who, [string]$op, [string]$first = "''", [string]$second = "''") {
    $null = Ask $who "DrnStaffAdmin.Send(new, '$op', $first, $second, 0)"
    Start-Sleep 3
}
function Get-Rank([string]$who) { Ask Server "StaffAccess.Get(scene).Groups.RankOf($who)" }

try {
    [IO.File]::WriteAllText($roles, $original.Replace($old, $new))
    Restart-Staff
    foreach ($who in 'A', 'B') { Check 'P-30' "$who joins the staff test server" (Restart-Client $who) '' }
    Start-Sleep 6

    $null = Send-Console Server "rp_staff_assign $($Mp.A) owner"
    Expect-Soon 'P-30' 'the console makes A the owner' { Get-Rank A } '^100' 18
    Send-Staff A 'assign' 'Bs' "'moderator'"
    Expect 'P-30' 'A makes B a moderator' (Get-Rank B) '^50'
    $null = Ask B 'watch(DrnStaffAdmin.Replied)'
    Send-Staff B 'revoke' 'As'
    # A request that never reached the server would leave the rank alone too: B must have been told no.
    $said = Ask B 'seen(DrnStaffAdmin.Replied)'
    Check 'P-30' 'a moderator cannot remove the owner' ($said -match '~ False ~' -and (Get-Rank A) -eq '100') "$said; A $(Get-Rank A)"

    $null = Ask A 'watch(DrnStaffAdmin.DiagnosticsReceived)'
    Send-Staff A 'diag.on'
    Start-Sleep 5
    $sample = Ask A 'seen(DrnStaffAdmin.DiagnosticsReceived)'
    Expect 'R-43' 'the dedicated server sends a diagnostics sample to staff' $sample '\{'
    Check 'R-43' 'it carries network in and out from the connected clients' ($sample -match 'NetInKBps"?\W+[0-9.]*[1-9]' -and $sample -match 'NetOutKBps"?\W+[0-9.]*[1-9]') $sample
    Check 'R-43' 'it says what it cannot show, and gives memory or says it cannot' ($sample -match 'Not shown: CPU use, GPU, disk' -and ($sample -match 'MemoryMB"?\W+[1-9]' -or $sample -match 'and memory')) $sample
    . "$PSScriptRoot\..\Input\Drive.ps1"
    Enter-Focus A
    $card = @(Drive A 'find:text=Server memory')[0]
    Check 'R-43' 'the overlay on A''s screen shows the card' ($card -match '^[1-9]') $card
    See 'R-43' 'A: the diagnostics card with network in and out, server memory and the Not shown line.'
    Exit-Focus A
    Send-Staff A 'diag.off'

    Send-Staff A 'sanction' 'Bs' "'{""Kind"":3,""Minutes"":60,""Reason"":""restart test""}'"
    $ban = Ask Server 'StaffSanctions.ActiveBan(B).Id'
    Expect 'R-40' 'A bans B for an hour' $ban '^[0-9a-f]{12}$'

    Restart-Staff
    Check 'P-30' 'A rejoins' (Restart-Client A) ''
    $joins = Get-JoinCount
    $null = Send-Console B 'connect local'
    $joined = Wait-Until { (Get-JoinCount) -gt $joins } 45
    Start-Sleep 6
    # A join without a pawn yet is still a join: the ban holds only if B never got in and the server still has it.
    $pawn = Ask Server 'player(B)'
    $still = Ask Server 'StaffSanctions.ActiveBan(B).Id'
    Check 'R-40' 'the ban holds after a server restart' (!$joined -and $pawn -eq 'null' -and $still -eq $ban) "join line seen: $joined; player $pawn; ban $still"
    Check 'P-30,H1-19' 'groups and ranks survive the restart' ((Get-Rank A) -eq '100' -and (Get-Rank B) -eq '50') "A $(Get-Rank A), B $(Get-Rank B)"

    Send-Staff A 'sanction.revoke' "'$ban'"
    Check 'R-40' 'B joins again once the ban is lifted' (Restart-Client B) ''
    Start-Sleep 6
    Send-Staff A 'revoke' 'Bs'
    Expect 'P-30' 'A removes B from staff' (Get-Rank B) '^0'
    Restart-Staff
    foreach ($who in 'A', 'B') { Check 'P-30' "$who rejoins" (Restart-Client $who) '' }
    Start-Sleep 6
    Expect 'P-30' 'the removal survives a restart' (Get-Rank B) '^0'
    $null = Ask B 'watch(DrnStaffAdmin.Replied)'
    Send-Staff B 'audit'
    Expect 'P-30' 'the removed moderator cannot read the audit log' (Ask B 'seen(DrnStaffAdmin.Replied)') '~ False ~'
} finally {
    # Put the file back first: the server may already be gone, and then these calls throw.
    [IO.File]::WriteAllText($roles, $original)
    try {
        $null = Send-Console Server "rp_staff_revoke $($Mp.A)"
        Start-Sleep 3
        Restart-Staff
        foreach ($who in 'A', 'B') { $null = Restart-Client $who }
    } catch { Check 'P-30' 'the server was put back after the staff test' $false $_.Exception.Message }
}
See 'P-30' 'Filtered staff views on screen, and all of this with a real Steam staff account, are not covered.'
