# Rows: U1-31. The Settings page's own buttons on A: preview, Undo, Reset, Discard, Apply, and unreadable colours refused.
# Restore on rejoin is 94-returning; the draft logic alone is ServerTests/PageRows, SettingsRejoin and Appearance.
. "$PSScriptRoot\..\Input\Drive.ps1"
function Now { Ask A "DrnPlayerSettings.Effective('appearance.reducedMotion')" }
function Kept { Ask A "DrnPlayerSettings.Saved.Get('appearance.reducedMotion')" }
function Press([string]$what) { $null = Drive A "click:$what"; Start-Sleep 2 }
# The colour fields start below the fold, and a refused Apply scrolls back to the top.
function Show-TextColour {
    $null = Drive A 'hover:text=Interface colors'
    foreach ($i in 1..15) {
        if (@(Drive A 'find:class=hex nth=4')[0] -match '@\d+,(\d+)' -and [int]$Matches[1] -lt $Mp.Height * 0.75) { break }
        $null = Drive A 'wheel:-1'; Start-Sleep 1
    }
}
$toggle = 'type=DrnToggle nth=1'   # Reduce motion: the first switch on Appearance
Enter-Focus A
$null = Drive A 'tap:m', 'click:text=Settings'
Start-Sleep 2
Expect 'U1-31' 'Reduce motion starts off' (Now) '^off$'
Press $toggle
Check 'U1-31' 'a change previews before it is saved' ((Now) -eq 'on' -and (Kept) -eq 'off') "shown $(Now), saved $(Kept)"
See 'U1-31' 'A: Settings with Unsaved changes, Discard and Apply enabled.'
$changed = Now
Press 'in=settings-actions type=DrnButton nth=1'
Check 'U1-31' 'Undo takes the change back' ($changed -eq 'on' -and (Now) -eq 'off') "$changed -> $(Now)"
Press $toggle
$changed = Now
Press 'type=DrnButton text=Discard'
Check 'U1-31' 'Discard drops the change' ($changed -eq 'on' -and (Now) -eq 'off' -and (Kept) -eq 'off') "$changed -> shown $(Now), saved $(Kept)"
See 'U1-31' 'A: the Discarded line.'
Press $toggle
Press 'type=DrnButton text=Apply'
Expect 'U1-31' 'Apply saves it' (Kept) '^on$'
# "No Unsaved changes" is also true of a closed menu.
$page = @(Drive A 'find:type=DrnSettings')[0]
$dirty = @(Drive A 'find:text=Unsaved changes')[0]
Check 'U1-31' 'nothing is left to apply' ($page -match '^[1-9]' -and $dirty -match '^0:') "page $page; unsaved $dirty"
See 'U1-31' 'A: the Saved line, nothing left to apply.'
Press 'in=settings-actions type=DrnButton nth=2'
Check 'U1-31' 'Reset previews the default' ((Now) -eq 'off' -and (Kept) -eq 'on') "shown $(Now), saved $(Kept)"
Press 'type=DrnButton text=Apply'
Expect 'U1-31' 'the reset applies' (Kept) '^off$'
# Text colour (the fourth field) set to the background's: too little contrast to read.
$colours = 'DrnTheme.Current.Text'
$before = Ask A $colours
$background = Ask A 'DrnTheme.Current.Background'
Show-TextColour
Press 'class=hex nth=4'
$null = Drive A (@('tap:end') + @('tap:backspace') * 9 + @("text:$background"))
Start-Sleep 2
Press 'type=DrnButton text=Apply'
$said = @(Drive A 'find:text=These colours are hard to read')[0]
Check 'U1-31' 'unreadable colours are refused and the old ones stay' ($said -match '^[1-9]' -and $before -notmatch '^ERR' -and (Ask A $colours) -eq $before) "background $background; $said"
See 'U1-31' 'A: the refusal line at the top of Settings.'
Show-TextColour
See 'U1-31' 'A: the Text field holding the background colour.'
Press 'type=DrnButton text=Discard'
Exit-Focus A
