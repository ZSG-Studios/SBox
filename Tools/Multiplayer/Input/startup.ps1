# The startup menu on a real client (U4-35): branding and artwork, Getting started, Settings, Controls, Browse servers
# and the notice after a failed join. B leaves the server to reach the project's menu scene, then joins again.
# Run-Input.ps1 -Only startup. Never run.
function Found([string]$selector) { @(Drive B "find:$selector")[0] }
Enter-Focus B
try {
    $null = Send-Console B 'disconnect'
    $up = Wait-Until { (Found 'type=DrnStartupView') -match '^[1-9]' } 60
    Check 'U4-35' 'leaving the server shows the DarkRP Next startup menu' $up (Found 'type=DrnStartupView')
    if (!$up) { See 'U4-35' 'screenshot verdict: what B shows after leaving instead of the startup menu.'; return }
    Start-Sleep 3
    foreach ($part in @(@('class=wordmark', 'the wordmark is drawn'), @('class=skyline', 'the downtown artwork is drawn'))) {
        $line = Found $part[0]
        Check 'U4-35' $part[1] ($line -match '^[1-9]') $line
    }
    See 'U4-35' 'screenshot verdict, B''s picture: wordmark, artwork, Welcome to Downtown, and Browse servers, Getting started, Settings, Controls; nothing clipped.'

    $null = Drive B 'click:text=Getting started'
    Start-Sleep 2
    $line = Found 'text=City menu'
    Check 'U4-35' 'Getting started lists the keys' ($line -match '^[1-9]') $line
    See 'U4-35' 'screenshot verdict, B''s picture: the Getting started key list.'
    $null = Drive B 'click:text=Back'
    Start-Sleep 2

    # Settings, Controls and Browse servers are the platform's own screens: each is pictured, then closed with Escape.
    foreach ($button in 'Settings', 'Controls', 'Browse servers') {
        $clicked = @(Drive B "click:text=$button")[0]
        Start-Sleep 4
        See 'U4-35' "screenshot verdict, B's picture: the screen the $button button opens."
        $null = Drive B 'tap:escape'
        Start-Sleep 3
        $line = Found 'type=DrnStartupView'
        # The menu staying up proves nothing unless the button was there to click; whether its screen opened is the picture above.
        Check 'U4-35' "closing $button returns to the startup menu" ($clicked -match '^click ' -and $line -match '^[1-9]') "$clicked; $line"
    }

    # Cancel on the joining screen. Nothing listens on this port, so the join is still waiting when Cancel is pressed.
    $null = Send-Console B 'connect 127.0.0.1:1'
    $joining = Wait-Until { (Found 'type=DrnJoiningView') -match '^[1-9]' } 15
    Check 'U5-18' 'a join shows our joining screen' $joining (Found 'type=DrnJoiningView')
    if ($joining) {
        $null = Drive B 'click:text=Cancel'
        $back = Wait-Until { (Found 'type=DrnStartupView') -match '^[1-9]' -and (Found 'type=DrnJoiningView') -match '^0:' } 30
        Check 'U5-18' 'Cancel returns to the startup menu' $back (Found 'type=DrnStartupView')
        Start-Sleep 3
        $line = Found 'text=Couldn''t join the city'
        Check 'U5-18' 'a cancelled join shows no failure notice' ($back -and $line -match '^0:') $line
        See 'U5-18' 'screenshot verdict, B''s picture: the startup menu after Cancel, no notice.'
    }

    # A join that fails: nothing listens on this port.
    $null = Send-Console B 'connect 127.0.0.1:1'
    Start-Sleep 2
    See 'U4-35' 'screenshot verdict, B''s picture: the joining screen.'
    $told = Wait-Until { (Found 'text=Couldn''t join the city') -match '^[1-9]' } 90
    Check 'U4-35' 'a failed join returns to the menu and says so' $told (Found 'type=DrnStartupView')
    See 'U4-35' 'screenshot verdict, B''s picture: the startup menu with the could-not-join notice.'
}
finally {
    $before = Get-JoinCount
    $null = Send-Console B 'connect local'
    Check 'U4-35' 'B joins again afterwards' (Wait-Until { (Get-JoinCount) -gt $before } 120) ''
    Exit-Focus B
}
