# Introduction cards, the menu rail by real clicks, and Re-equip Last restoring Keys (U6-43, U6-33, R-63).
# Run-Input.ps1 -Only onboarding. Never run.
function Found([string]$selector) { $line = @(Drive A "find:$selector")[0]; if ($line -match '^(\d+)') { [int]$Matches[1] } else { -1 } }
function Words([string]$selector) { @(Drive A "find:$selector")[0] }
$null = Drive A 'focus', 'tap:escape'

# ---- U6-43: every introduction card, by real clicks on Next ----
$null = Send-Console A 'rp_intro'
Start-Sleep 2
$first = Words 'in=drn-intro class=count'
$total = [int][regex]::Match($first, 'of (\d+)').Groups[1].Value
Check 'U6-43' 'the introduction opens on card 1' ($first -match "'1 of \d+'") $first
for ($card = 2; $card -le $total; $card++) {
  $null = Drive A 'click:in=drn-intro class=next'
  Start-Sleep 1
  $now = Words 'in=drn-intro class=count'
  Check 'U6-43' "Next shows card $card of $total" ($now -match "'$card of $total'") "$now; rows $(Found 'in=drn-intro class=row')"
  See 'U6-43' "introduction card ${card}: title, lead and key rows fit, nothing clipped (screenshot here)"
}
$null = Drive A 'click:in=drn-intro class=next'
Start-Sleep 1
Check 'U6-43' 'the last button closes the introduction' ($total -ge 1 -and (Found 'in=drn-intro class=count') -eq 0) (Words 'in=drn-intro class=count')

# ---- U6-33: M opens the menu and each rail entry opens its page ----
$null = Drive A 'tap:m'
Expect 'U6-33' 'M opens the menu' (Ask A 'DrnMenu.IsOpen(scene)') 'True'
$pages = [ordered]@{ Jobs = 'DrnJobsPage'; Inventory = 'DrnInventoryPage'; Shop = 'DrnShopPage'; Property = 'DrnPropertyPage'
  Character = 'DrnCharacterPage'; City = 'DrnCityPage'; Payments = 'DrnPaymentsPage'; Messages = 'DrnMessagesPage'; Help = 'DrnHelpPage' }
foreach ($label in $pages.Keys) {
  $null = Drive A "click:in=home-nav text=$label"
  Start-Sleep 2
  Check 'U6-33' "the $label rail entry opens its page" ((Found "type=$($pages[$label])") -ge 1) (Words "type=$($pages[$label])")
}
See 'U6-33' "rail entries as drawn: $(Words 'in=home-nav type=Label'). Business and party entries, if listed, need their own click."
$null = Drive A 'tap:escape'
See 'U6-33' 'F4 after "bind f4 rp_help": F keys never reach injected game input, so this stays a real key press.'

# ---- R-63: Re-equip Last gives back exactly one Keys tool ----
$held = "player(A).component('PlayerInventory').Weapons.pick('GameObject')"
function Keys-Count([string]$list) { [regex]::Matches($list, '(?i)\bkeys\b').Count }
$before = Ask Server $held
Check 'R-63' 'A has one Keys tool before dying' ((Keys-Count $before) -eq 1) $before
try {
  $pawn = Ask Server 'player(A).Id'
  $null = Send-Console Server 'sandbox.reequiplast 1'
  $null = Drive A 'tap:2'
  Start-Sleep 1
  $null = Invoke-Script Server "$PSScriptRoot\..\Scenarios\hurt.cs" @{ ACCOUNT = $Mp.A; DAMAGE = '1000' }
  Start-Sleep 12
  $after = Ask Server $held
  # A new pawn is the proof that A really died: without it the old inventory would pass both checks.
  $next = Ask Server 'player(A).Id'
  $respawned = $pawn -notmatch '^(ERR|null|$)' -and $next -notmatch '^(ERR|null|$)' -and $pawn -ne $next
  Check 'R-63' 'A died and respawned' $respawned "$pawn -> $next"
  Check 'R-63' 'after respawn with Re-equip Last there is still exactly one Keys tool' ($respawned -and (Keys-Count $after) -eq 1) $after
  Check 'R-63' 'and the other weapons came back' ($respawned -and (Keys-Count $after) -eq 1 -and ($after -split ',').Count -ge ($before -split ',').Count) "before $before; after $after"
}
finally { $null = Send-Console Server 'sandbox.reequiplast 0' }
