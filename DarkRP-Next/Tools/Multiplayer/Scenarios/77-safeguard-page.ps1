# Rows: D-55. Request 38, the part that needs a real server (steps from Protection): a Sandbox admin gets the Q menu's
# Settings tab, the Safeguard page receives the server's rules instead of "Request declined" and can change one; a player
# gets neither. The claim "admin" does not come with a staff rank. It is given to A in the STAGED copy's Permissions.cs
# only (not in the engine's users.json, which is outside the repo), and put back at the end. Never run.
$old = @('if ( connection.IsHost ) return true;', 'connection.HasPermission( x.Name ) ).Select')
$new = @("if ( connection.IsHost || connection.SteamId.Value == $($Mp.A)L ) return true;", 'Has( connection, x.Name ) ).Select')
try { $permissions = Find-StagedFile $Mp.Stage 'Permissions.cs' $old } catch { Check 'REQ-38' 'the permission check is where this scenario expects it' $false $_.Exception.Message; return }
$original = [IO.File]::ReadAllText($permissions)
. "$PSScriptRoot\..\Input\Drive.ps1"
$none = '00000000-0000-0000-0000-000000000000'
# Ask the Safeguard server the way its page does, and give the whole reply on one line.
function Request-Safeguard([string]$who, [string]$op, [string]$key = '', [int]$value = 0) {
    $null = Ask $who "SafeguardMenu.Request('$op', '$none', '$none', '$key', $value)"
    Start-Sleep 2
    (Invoke-Probe $who @('SafeguardMenu.State().Reply')) -join ' / '
}
function Get-Lifetime([string]$reply) { [regex]::Match($reply, 'PickupLifetime=(\d+)').Groups[1].Value }
function Restart-Safeguard {
    foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
    $null = Restart-Server
    foreach ($who in 'A', 'B') { Check 'REQ-38' "$who joins for the Safeguard check" (Restart-Client $who) '' }
    Start-Sleep 6
}
function Get-Panels([string]$who, [string]$selector) { "$(@(Drive $who "find:$selector")[0])" }

try {
    [IO.File]::WriteAllText($permissions, $original.Replace($old[0], $new[0]).Replace($old[1], $new[1]))
    Restart-Safeguard
    $reply = Request-Safeguard A 'read'
    Check 'REQ-38' 'the server answers the admin with its rules' ($reply -match 'admin=1' -and $reply -match 'result=ok' -and (Get-Lifetime $reply)) $reply
    $before = Get-Lifetime $reply
    if ($before) {
        $value = if ($before -eq '600') { 900 } else { 600 }
        $changed = Request-Safeguard A 'rule' 'PickupLifetime' $value
        Check 'REQ-38' 'the admin changes a rule' ($changed -match 'result=ok' -and (Get-Lifetime $changed) -eq "$value") $changed
        $refused = Request-Safeguard B 'rule' 'PickupLifetime' 120
        Check 'REQ-38' 'a player is refused the same change' ($refused -match 'denied|declined') $refused
        $still = Request-Safeguard A 'read'
        Check 'REQ-38' 'and the rule keeps the admin''s value' ((Get-Lifetime $still) -eq "$value") $still
        $null = Request-Safeguard A 'rule' 'PickupLifetime' ([int]$before)
    }
    $theirs = Request-Safeguard B 'read'
    Check 'REQ-38' 'a player''s reply carries no admin rules' ($theirs -match 'admin=0' -and !(Get-Lifetime $theirs)) $theirs

    Enter-Focus A
    $null = Drive A 'down:q'
    Start-Sleep 2
    $null = Drive A 'click:text=Settings'
    Start-Sleep 1
    $null = Drive A 'click:text=Safeguard'
    $null = Wait-Until { $script:ready = Get-Panels A 'text=Server settings received.'; $script:ready -match '^[1-9]' } 12
    $said = Get-Panels A 'class=sg-page'
    Check 'REQ-38' 'the Safeguard page gets the server''s reply for an admin' ($ready -match '^[1-9]') $said
    Check 'REQ-38' 'it does not say the request was declined' ((Get-Panels A 'text=Request declined') -match '^0') $said
    See 'REQ-38' 'screenshot verdict, A''s picture: Q menu, Settings tab, Safeguard page with its sections and no "Request declined".'
    $null = Drive A 'click:class=sg-admin'
    Start-Sleep 2
    $rules = Get-Panels A 'class=sg-rule'
    Check 'REQ-38' 'the Server section lists editable rules' ($rules -match '^[1-9]') $rules
    See 'REQ-38' 'screenshot verdict, A''s picture: the server rules with their values.'
    $null = Drive A 'up:q'
    Exit-Focus A

    Enter-Focus B
    $null = Drive B 'down:q'
    Start-Sleep 2
    $menu = Get-Panels B 'text=Settings'
    Check 'REQ-38' 'a player''s Q menu has no Settings tab' ($menu -match '^0') $menu
    See 'REQ-38' 'screenshot verdict, B''s picture: the Q menu is open, with no Settings tab and nothing named Safeguard.'
    $null = Drive B 'up:q'
    Exit-Focus B
}
finally {
    [IO.File]::WriteAllText($permissions, $original)
    Restart-Safeguard
}
