# Rows: M-1, M-2, M-3. The tools half of the Q menu is complete and the Circuit tab opens in it; the four Circuit keys follow
# Settings - Controls, changed or off, also for a player who once chose keys inside Circuit.
# B's engine is told it has focus (inside the game only), as keys reach only a focused game.
$needs = 'B'
. "$PSScriptRoot\..\Input\Drive.ps1"
$scripts = "$PSScriptRoot\..\Scenarios"
function Menu([string]$who, [string]$mode, [string]$arg = '') { "$(Invoke-Script $who "$scripts\q-menu.cs" @{ MODE = $mode; ARG = $arg })" }
function Keys([string]$mode, [string]$id = '') { "$(Invoke-Script B "$scripts\circuit-keys.cs" @{ MODE = $mode; ID = $id })" }
function Open-Menu([string]$who) { if ((Menu $who 'shut') -notmatch 'open=True') { $null = Drive $who 'down:q'; Start-Sleep 2 }; Menu $who 'tabs' }
# With the menu set to toggle, letting go leaves it open: one more tap shuts it.
function Close-Menu([string]$who) {
    $null = Drive $who 'up:q'; Start-Sleep 1
    if ((Menu $who 'shut') -match 'open=True') { $null = Drive $who 'tap:q'; Start-Sleep 1 }
    Menu $who 'shut'
}
$tools = 'BuilderTool,RemoverTool,ColourTool,MaterialTool,NoCollideTool,AlignTool,StackTool,BlueprintTool,SignTool,SurfaceTool'
$held = { Ask B "me.component('Toolgun').GetCurrentMode().GetType().Name" }

# ---- the menu
Enter-Focus B
$tabs = Open-Menu B
Require 'M-1' 'Q opens the menu with its tools half' ($tabs -match 'open=True half=True') $tabs
Check 'M-1' 'a player has the tabs Tools, Circuit and Cleanup, in that order and no other' ($tabs -match 'tabs=ToolsTab,CircuitTab,DrnCleanupPanel;') $tabs
$on = Menu B 'select' 'ToolsTab'; $list = Menu B 'tools' $tools
Check 'M-1' 'the Tools tab lists all ten tools once, and nothing of Sandbox''s own list' ($list -match '^\W*rows=10 missing=none stock=0') "$on $list"
$was = & $held; $sent = @(Drive B 'click:type=DrnListRow in=side text=Remover')[0]; Start-Sleep 2; $now = & $held
Check 'M-1' 'a click on Remover takes it out' ($now -match '^Remover(Tool)?$') "$was to $now; $sent"
$on = Menu B 'select' 'CircuitTab'; $page = Menu B 'circuit'
Check 'M-2' 'the Circuit tab opens with its three tools and its parts, all named' ($on -match 'on=CircuitTab' -and $page -match 'tools=3 parts=[1-9]\d+ blank=0') "$on $page"
$sent = @(Drive B 'click:class=ct-row nth=1')[0]; Start-Sleep 2; $now = & $held
Check 'M-2' 'a click on its first row takes the Wire tool out' ($now -match '^(CircuitWireTool|Wire)$') "$now; $sent"
See 'M-1,M-2' 'picture, B: the Circuit tab in the Q menu, its list and the Wire tool''s settings in our colours, nothing cut off.'
$shut = Close-Menu B
Check 'M-1' 'the menu closes again' ($shut -match 'open=False') $shut
if ((Ask Server "Permissions.Has(conn(A), 'admin')") -eq 'True') {
    # The settings tab is for the owner group, not for every admin. The right is asked for when the menu first opens.
    $null = Send-Console Server "rp_staff_assign $($Mp.A) owner"; Start-Sleep 2
    Enter-Focus A
    $null = Open-Menu A; Start-Sleep 3
    $null = Close-Menu A; $tabs = Open-Menu A
    Check 'M-1' 'an admin has the settings tab as well, last' ($tabs -match 'tabs=ToolsTab,CircuitTab,DrnCleanupPanel,UtilityTab;') $tabs
    $null = Close-Menu A; Exit-Focus A
    $null = Send-Console Server "rp_staff_revoke $($Mp.A)"
} else { See 'M-1' 'the admin''s settings tab is not covered: run with -Turret.' }

# ---- the keys Circuit asks for on every frame
$null = Keys 'noown'
$read = Keys 'default'
Check 'M-3' 'from the start the guide is off and the wire panel has K, L and J' ($read -match 'help=off keep=k next=l close=j') $read
$changed = Keys 'change'
$new = if ($changed -match 'chosen=(\w+),(\w+),(\w+),(\w+)') { @($Matches[1..4]) } else { @() }
Require 'M-3' 'four free letters were found and saved' ($new.Count -eq 4) $changed
$want = "help=$($new[0]) keep=$($new[1]) next=$($new[2]) close=$($new[3])"
Check 'M-3' 'Circuit uses all four changed keys' ($changed.Contains($want)) $changed

$null = Ask B 'stand(find(DrnAtm))'
$null = Invoke-Script B "$scripts\build-act.cs" @{ ACT = 'place-lamp'; ID = ''; ID2 = '' }
$lamp = Ask Server "find(Ownable).where('Owner.SteamId', Bs).last.GameObject.Id"
$aim = Keys 'aim' $lamp
# One real press of each kind; the others are read above.
if ($aim -match 'aimed=True locked=False') {
    $null = Drive B "tap:$($new[1])"; $kept = Keys 'state'
    $null = Drive B "tap:$($new[1])"; $null = Drive B 'tap:k'; $old = Keys 'state'
    Check 'M-3' 'pressing the changed key keeps the wire panel, and K no longer does' ($kept -match 'locked=True' -and $old -match 'locked=False') "$kept then $old"
} else { Check 'M-3' 'B aims the Wire tool at a light of B''s' $false "$aim; $lamp" }
$null = Drive B "tap:$($new[0])"; Start-Sleep 1; $shown = Keys 'guide'
$null = Drive B "tap:$($new[0])"; Start-Sleep 1; $gone = Keys 'guide'
Check 'M-3' 'pressing the changed key opens the guide and closes it' ($shown -match 'guide=True' -and $gone -match 'guide=False') "$shown then $gone"

$off = Keys 'off'
Check 'M-3' 'all four can be off' ($off -match 'help=off keep=off next=off close=off') $off
$aim = Keys 'aim' $lamp
$null = Drive B "tap:$($new[1])", 'tap:k', "tap:$($new[0])"; Start-Sleep 1
$state = Keys 'state'; $guide = Keys 'guide'
Check 'M-3' 'with them off no press does anything' ($aim -match 'aimed=True' -and $state -match 'locked=False' -and $guide -match 'guide=False') "$aim; $state; $guide"
# Circuit before its commit ff84322 lets its own saved keys win, so these fail with an older one.
$own = Keys 'own'
Check 'M-3' 'off stays off with other keys saved inside Circuit' ($own -match 'help=off keep=off next=off close=off') $own
$again = Keys 'change'
Check 'M-3' 'our changed keys win over those saved inside Circuit' ($again.Contains($want)) $again
$null = Keys 'noown'; $read = Keys 'default'
Check 'M-3' 'the defaults are back for the steps after this' ($read -match 'help=off keep=k next=l close=j') $read
$null = Send-Console B 'undo'
Exit-Focus B
