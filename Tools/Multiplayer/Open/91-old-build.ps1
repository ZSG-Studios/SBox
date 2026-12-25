# Rows: SB-3. Data written by the last build on the Extender (24 December) opens in this one: money, a bought door, server
# settings, the add-on limits an owner set, props and a dupe. All made up, all of player A. At the end the server goes
# back to the data of the run, so the 7-prop limit in the old data cannot reach the steps after it. The add-on
# limits sit in the settings file every game of this engine folder shares, as in 94-addon-limits: no editor may be open on that folder. The text found at the start is put back at the end.
$needs = 'B'
$aside = $null
$scripts = "$PSScriptRoot\..\Scenarios"
$evidence = "$($Mp.Repo)\.data_drn\evidence\multiplayer"
$old = "$evidence\old-build-final"
$source = "$old\data"
$dataRoot = Split-Path $Mp.Data
$mine = "find(Ownable).where('Owner.SteamId', As)"
$chairs = "find(Prop).where('GameObject', 'bentwood_chair').count"
function Invoke-Limits([string]$mode = 'get', [string]$text = '') { "$(Invoke-Script Server "$scripts\addon-limits.cs" @{ MODE = $mode; TEXT = $text; ID = '' })".Trim() }
if ((Split-Path $dataRoot -Leaf) -notmatch '^drnmp[0-9a-f]{8}$') { throw "Not a test data folder: $dataRoot" }
$wanted = 'data\drn_format.json', 'data\darkrp\settings.json', 'data\old-world.sav', 'dupe.json', 'game-convars.json'
$gone = @($wanted | Where-Object { !(Test-Path -LiteralPath "$old\$_") })
Require 'SB-3' 'the copy of the old build''s data is complete' ($gone.Count -eq 0) "missing in ${old}: $($gone -join ', ')"
# What the files say, read here and not typed in, so a change to them cannot pass unseen.
$profileA = Get-ChildItem "$source\drn_profiles\$($Mp.A)\*.json" | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json } | Sort-Object Sequence | Select-Object -Last 1
$titles = @(Get-ChildItem "$source\drn_property\titles\*.json" | Sort-Object Name | ForEach-Object { (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).Data })
$last = @{}; foreach ($t in $titles) { $last[$t.GroupId] = $t.Owner }
$bought = @($last.Keys | Where-Object { "$($last[$_])" -eq "$($Mp.A)" } | Sort-Object)[0]
$settings = Get-Content -LiteralPath "$source\darkrp\settings.json" -Raw | ConvertFrom-Json
$saved = (Get-Content -LiteralPath "$old\game-convars.json" -Raw | ConvertFrom-Json).'convar.extender_settings_data'.Value
Require 'SB-3' 'the old data holds money and a door of A''s, and limits that are not the usual ones' ($profileA.Balance -gt 0 -and $bought -and $settings.MaxProps -eq 7 -and $saved -match 'collisionspampersecond=33&blueprint.max_objects=123$') "bank $($profileA.Balance), door $bought, props $($settings.MaxProps), add-ons $saved"

$was = [regex]::Match((Invoke-Limits), 'text:(\S*)').Groups[1].Value
try {
    # The engine writes the old text itself, at the normal quit.
    $null = Invoke-Limits 'old' $saved
    foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
    $null = Stop-Instance 'Server'
    Copy-Item "$($Mp.Stage)\server.out" "$($Mp.Stage)\server-before-old-build.out" -Force
    $aside = "$($Mp.Out)\data-before-old-build"
    Remove-Item -LiteralPath $aside -Recurse -Force -ErrorAction SilentlyContinue
    Move-Item -LiteralPath $dataRoot $aside
    Copy-Item -LiteralPath $source $dataRoot -Recurse
    Remove-Item -LiteralPath "$dataRoot\drn_writer.lock" -Force -ErrorAction SilentlyContinue
    $null = Start-TestServer
    $bad = @(Get-ServerLog 0 'recovery required|Writes refused|newer than this build')
    Check 'SB-3' 'the server reads the old data without a refusal' ($bad.Count -eq 0) (($bad | Select-Object -First 3) -join ' / ')
    foreach ($who in 'A', 'B') { Check 'SB-3' "$who joins on the old data" (Restart-Client $who) '' }
    $have = Get-Money A
    # Never a starting balance ($20,000 here) in its place or on top.
    Check 'SB-3' 'A has the old bank money' ($have.Bank -ge $profileA.Balance -and $have.Bank -lt $profileA.Balance + 3000) "file $($profileA.Balance), now $($have.Bank)"
    $owner = Ask Server "find(DrnPropertyDoorStatus).where('GroupId', '$bought').first.OwnerSteamId"
    Check 'SB-3' 'A still owns the door bought on the old build' ($owner -eq "$($Mp.A)") "${bought}: $owner"
    $vote = Ask Server 'RpConfig.Current.VoteDurationSeconds'
    Check 'SB-3' 'the old server settings are in force' ($vote -eq "$($settings.VoteDurationSeconds)" -and $vote -ne '60') "vote seconds $vote"
    $cap = Ask Server 'LimitsSystem.MaxPropsPerPlayer'
    Check 'SB-3' 'the owner''s prop limit is in force' ($cap -eq '7') "props $cap"
    $spam = Invoke-Script Server "$scripts\addon-state.cs" @{ MODE = 'rule'; ID = ''; ID2 = ''; WHO = ''; TEXT = 'CollisionSpamPerSecond' }
    $objects = Ask Server 'BlueprintPolicy.Current().MaxObjects'
    Check 'SB-3' 'the owner''s add-on limits are taken over: Safeguard and Blueprint' ("$spam" -eq 'value=33' -and $objects -eq '123' -and @(Get-ServerLog 0 'Add-on limits: took over 2 ').Count -eq 1) "collisions $spam, objects $objects; $(@(Get-ServerLog 0 'Add-on limit') -join ' / ')"
    $before = Get-Money B
    $null = Ask Server 'GameManager.profiles.CreditOnce(A, 1000, new, null)'
    $null = Ask A "GameManager.Current.RequestPaymentQuote(Bs, '5000')"
    $code = (Wait-Ask Server 'GameManager.paymentQuotes.pending.Values.first.Code' '^[0-9a-f-]{36}$') -replace '-', ''
    Start-Sleep 2
    $null = Ask A "GameManager.Current.RequestPaymentConfirmation('$code')"
    Start-Sleep 3
    $now = Get-Money B; $left = Get-Money A
    $gain = ($now.Bank + $now.Cash) - ($before.Bank + $before.Cash)
    $spent = ($have.Bank + $have.Cash + 1000) - ($left.Bank + $left.Cash)
    Check 'SB-3' 'A pays B from the old money, and both balances are written' ($gain -ge 5000 -and $gain -lt 8000 -and $spent -ge 5000) "B gained $gain, A spent $spent"

    # ---- a dupe
    $null = Ask A 'stand(find(DrnAtm))'
    $n = [int](Ask Server "$mine.count")
    $said = Invoke-Script A "$scripts\dupe.cs" @{ MODE = 'load'; PATH = "$old\dupe.json" }
    $paste = Invoke-Script A "$scripts\build-act.cs" @{ ACT = 'paste'; ID = ''; ID2 = '' }
    Start-Sleep 4
    $after = [int](Ask Server "$mine.count")
    Check 'SB-3' 'a dupe saved on the old build is accepted and pasted' ("$said" -match '^held objects=[1-9]' -and $after -gt $n) "$said; $n to $after; $paste"

    # ---- worlds with props. The earlier one is from 08:01 the same day, before the Extender: named so, and no stand-in.
    $had = "$dataRoot\old.sav"
    foreach ($world in @("$source\old-world.sav", 'the old build', '^3$'), @("$evidence\old-world-1224\drn-absent.sav", 'the build before the Extender, 08:01', '^[1-9]')) {
        if (!(Test-Path -LiteralPath $world[0])) { Check 'SB-3' "a world saved by $($world[1]) brings its props back" $false "not there: $($world[0])"; continue }
        Copy-Item -LiteralPath $world[0] $had -Force
        foreach ($id in (Ask Server "find(Prop).where('GameObject', 'bentwood_chair').pick('GameObject.Id')").Trim('[', ']') -split ', ' | Where-Object { $_ -match '^[0-9a-f-]{36}$' }) { $null = Ask Server "find(Prop).where('GameObject.Id', '$id').first.GameObject.Destroy()" }
        Start-Sleep 1
        $none = Ask Server $chairs
        $loaded = Ask Server "SaveSystem.Load('old.sav')"
        Start-Sleep 25
        $back = Ask Server $chairs
        Check 'SB-3' "a world saved by $($world[1]) brings its props back" ($none -eq '0' -and $loaded -eq 'True' -and $back -match $world[2]) "loaded $loaded, chairs $none to $back"
    }
} finally {
    # Saved by the server's normal quit.
    $null = Invoke-Limits 'old' $was
    if ($aside -and (Test-Path -LiteralPath $aside)) {
        foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
        $null = Stop-Instance 'Server'
        Copy-Item "$($Mp.Stage)\server.out" "$($Mp.Stage)\server-old-build.out" -Force
        Remove-Item -LiteralPath $dataRoot -Recurse -Force -ErrorAction SilentlyContinue
        Move-Item -LiteralPath $aside $dataRoot
        Remove-Item -LiteralPath "$dataRoot\drn_writer.lock" -Force -ErrorAction SilentlyContinue
        $null = Start-TestServer
        foreach ($who in 'A', 'B') { Check 'SB-3' "$who is back on the run''s own data" (Restart-Client $who) '' }
        $cap = Ask Server 'LimitsSystem.MaxPropsPerPlayer'
        Check 'SB-3' 'the old prop limit is gone again' ($cap -match '\d' -and $cap -ne '7') "props $cap"
    }
}
