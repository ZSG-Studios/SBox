# Settings > HUD switches by real clicks, the vitals card after each, and input passing through the HUD (U3-55).
# Run-Input.ps1 -Only hud. Never run. How the card looks stays a See.
function Found([string]$selector) { $line = @(Drive A "find:$selector")[0]; if ($line -match '^(\d+)') { [int]$Matches[1] } else { -1 } }
function Card { "portrait $(Found 'class=portrait'), wallet $(Found 'class=wallet'), salary $(Found 'class=salary')" }
# A drive step that did not happen fails the row, so a later "nothing changed" cannot pass by itself.
function Step([string]$step) {
  $out = @(Drive A $step) -join '; '
  if ($out -match 'ERR:') { Check 'U3-55' "step $step" $false $out }
  $out
}
# Escape with nothing open would bring up the engine's own menu, so it is only tapped while the M menu shows
# (off the Home page the first tap goes Home, the second closes).
function Close-Menu {
  foreach ($try in 1, 2) { if ((Found 'type=DrnMenuShell') -gt 0) { $null = Step 'tap:escape'; Start-Sleep 1 } }
  Check 'U3-55' 'the menu closed' ((Found 'type=DrnMenuShell') -eq 0) ''
}
# Opens Settings > HUD, clicks the switches given (1 portrait, 2 wallet, 3 salary), applies, and closes the menu.
function Set-Hud([int[]]$switches) {
  $null = Step 'tap:m'
  $null = Step 'click:class=rail-settings'
  Start-Sleep 1
  $null = Step 'click:in=settings-toolbar text=HUD'
  Start-Sleep 1
  foreach ($n in $switches) { $null = Step "click:type=DrnToggle nth=$n"; Start-Sleep 1 }
  $null = Step 'click:text=Apply'
  Start-Sleep 1
  Close-Menu
  Start-Sleep 2
}
Enter-Focus A
$start = Card
Check 'U3-55' 'the card starts with portrait, wallet and salary' ($start -eq 'portrait 1, wallet 1, salary 1') $start

$parts = @{ 1 = 'portrait'; 2 = 'wallet'; 3 = 'salary' }
foreach ($n in 1, 2, 3) {
  Set-Hud $n
  $off = Card
  # The other two must still be there: a hidden card or an open menu reads 0 for all three.
  $want = $start.Replace("$($parts[$n]) 1", "$($parts[$n]) 0")
  Check 'U3-55' "switching off $($parts[$n]) removes it, and only it, from the card" ($off -eq $want) $off
  Set-Hud $n
  $on = Card
  Check 'U3-55' "switching $($parts[$n]) back on restores the card" ($on -eq $start) $on
}
See 'U3-55' 'compact and objective switches: the card shrinks and the objective line goes (screenshot each).'

# Click pass-through. First the control: with the M menu up a press is taken by the UI, so attack stays off. If it
# does not, this probe cannot see a blocked press and the pass-through result below means nothing.
$null = Step 'tap:m'
Start-Sleep 1
Check 'U3-55' 'control: the menu is open' ((Found 'type=DrnMenuShell') -gt 0) ''
$null = Step 'hover:class=rail-settings'
$null = Step 'hold:MouseLeft'
Expect 'U3-55' 'control: a press on the open menu does not reach the game' (Ask A "Input.Down('attack1')") '^False$'
$null = Step 'release:MouseLeft'
Close-Menu
Start-Sleep 1

# In play: the pointer is put on the vitals card itself (the only "card" inside the HUD's "stack"), no cursor comes
# up for it, and the press reaches the game.
Check 'U3-55' 'exactly one vitals card to press on' ((Found 'class=card in=stack') -eq 1) "$(Found 'class=card in=stack')"
$over = Step 'hover:class=card in=stack'
Check 'U3-55' 'the pointer is on the vitals card' ($over -match '^over \d+,\d+') $over
Expect 'U3-55' 'no cursor is up with the pointer on the card' (Ask A 'Mouse.Active') '^False$'
$null = Step 'hold:MouseLeft'
Expect 'U3-55' 'a press over the vitals card reaches the game as attack' (Ask A "Input.Down('attack1')") '^True$'
$null = Step 'release:MouseLeft'
Exit-Focus A
