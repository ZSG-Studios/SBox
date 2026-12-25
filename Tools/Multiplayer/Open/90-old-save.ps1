# Rows: H1-17, U6-45. A save in the old format, opened by today's server. The save is made here, by the old code itself: the load
# harness of commit 9eaff7ed (22 December, save format 2) writes payments, purchases, pickups and withdrawals for A, B and
# two made-up players. The server gets a copy. Nobody's real save is read. Runs last: it leaves the server on the old save.
$commit = '9eaff7ed'
$oldFormat = 2
$repo = $Mp.Repo
$work = "$($Mp.Stage)\oldsave"
$dataRoot = Split-Path $Mp.Data
# Every path written or moved below must be this run's own.
if ((Split-Path $dataRoot -Leaf) -notmatch '^drnmp[0-9a-f]{8}$') { throw "Not a test data folder: $dataRoot" }
$null = New-Item -ItemType Directory -Force "$work\tree"

# ---- the old code writes the save
& git -C $repo archive --format=tar -o "$work\old.tar" $commit -- Code/Roleplay Tools/Ops/Load
if ($LASTEXITCODE) { Check 'H1-17' 'the old code can be taken from git' $false $commit; return }
& "$env:SystemRoot\System32\tar.exe" -xf "$work\old.tar" -C "$work\tree"
$program = "$work\tree\Tools\Ops\Load\Economy\Program.cs"
$text = [IO.File]::ReadAllText($program)
$accounts = 'long AccountOf( int p ) => 76561190000000000L + p + 1;'
$report = '// Report.'
if (!$text.Contains($accounts) -or !$text.Contains($report)) { Check 'H1-17' 'the old harness is as this step expects' $false $program; return }
# Players 0 and 1 are the test clients, and the harness says what it left them with.
$text = $text.Replace($accounts, "long AccountOf( int p ) => p == 0 ? $($Mp.A)L : p == 1 ? $($Mp.B)L : 76561190000000000L + p + 1;")
$text = $text.Replace($report, "for ( var o = 0; o < 2; o++ ) { var held = profiles.Get( sessions[o] ); Console.WriteLine( `$`"OLD {o} bank={held.Balance} cash={held.Cash}`" ); }`r`n$report")
[IO.File]::WriteAllText($program, $text, (New-Object Text.UTF8Encoding $false))

$dotnet = "$HOME\.dotnet\dotnet.exe"
$keep = @{}; foreach ($k in 'DOTNET_ROOT', 'MSBUILDDISABLENODEREUSE', 'UseSharedCompilation', 'DOTNET_CLI_USE_MSBUILD_SERVER') { $keep[$k] = [Environment]::GetEnvironmentVariable($k, 'Process') }
$env:DOTNET_ROOT = Split-Path $dotnet; $env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'; $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$preference = $ErrorActionPreference
$ErrorActionPreference = 'Continue'   # a warning on stderr must not end the step
try {
    $built = & $dotnet build "$work\tree\Tools\Ops\Load\Economy\Load.Economy.csproj" -c Release -nologo -v q --artifacts-path "$work\build" 2>&1
    $dll = (Get-ChildItem "$work\build\bin" -Recurse -Filter Load.Economy.dll -ErrorAction SilentlyContinue | Select-Object -First 1).FullName
    $said = if ($dll) { @(& $dotnet $dll --data "$work\save" --out "$work\load.json" --players 4 --minutes 20 2>&1 | ForEach-Object { "$_" }) } else { @() }
} finally {
    $ErrorActionPreference = $preference
    foreach ($k in $keep.Keys) { [Environment]::SetEnvironmentVariable($k, $keep[$k], 'Process') }
}
$old = @{}
foreach ($line in $said) { if ($line -match '^OLD (\d) bank=(\d+) cash=(\d+)') { $old[@('A', 'B')[[int]$Matches[1]]] = "$($Matches[2])/$($Matches[3])" } }
Check 'H1-17' 'the old code wrote a save for A and B' ($old.Count -eq 2 -and (Test-Path "$work\save\drn_profiles")) "A $($old.A), B $($old.B); $(if (!$dll) { ($built | Select-String 'error' | Select-Object -First 3) -join ' / ' })"
if ($old.Count -ne 2) { return }
# The harness is not a server, so it leaves no stamp; a server of that commit writes this one.
[IO.File]::WriteAllText("$work\save\drn_format.json", "{ ""Format"": $oldFormat, ""WrittenUtc"": ""2026-12-22T00:00:00Z"" }")
Remove-Item -LiteralPath "$work\save\drn_writer.lock" -Force -ErrorAction SilentlyContinue

# ---- today's server opens a copy of it
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
$null = Stop-Instance 'Server'
Copy-Item "$($Mp.Stage)\server.out" "$($Mp.Stage)\server-before-old-save.out" -Force
$aside = "$($Mp.Out)\data-before-old-save"
Remove-Item -LiteralPath $aside -Recurse -Force -ErrorAction SilentlyContinue
Move-Item -LiteralPath $dataRoot $aside
Copy-Item -LiteralPath "$work\save" $dataRoot -Recurse
Copy-Item -LiteralPath "$aside\darkrp" $dataRoot -Recurse   # the run's own settings
$null = Start-TestServer
$line = @(Get-ServerLog 0 'Saved data upgraded from format') -join ' / '
Check 'H1-17' 'the server backs the old save up and upgrades it' ($line -match "from format $oldFormat to [3-9]") $line
$bad = @(Get-ServerLog 0 'recovery required|Writes refused|newer than this build')
Check 'H1-17' 'the server reads the old save without a refusal' ($bad.Count -eq 0) (($bad | Select-Object -First 3) -join ' / ')
foreach ($who in 'A', 'B') {
    Check 'H1-17' "$who joins on the old save" (Restart-Client $who) ''
    $have = Get-Money $who
    Check 'H1-17' "$who has the money the old code left" ("$($have.Bank)/$($have.Cash)" -eq $old[$who]) "old $($old[$who]), now $($have.Bank)/$($have.Cash) (bank/cash)"
}
# It can be written to as well: a payment from A to B.
$before = Get-Money B
$null = Ask A "GameManager.Current.RequestPaymentQuote(Bs, '10')"
$code = (Wait-Ask Server 'GameManager.paymentQuotes.pending.Values.first.Code' '^[0-9a-f-]{36}$') -replace '-', ''
Start-Sleep 2
$null = Ask A "GameManager.Current.RequestPaymentConfirmation('$code')"
Start-Sleep 3
$now = Get-Money B
Check 'H1-17' 'a payment works on the upgraded save' (($now.Bank + $now.Cash) - ($before.Bank + $before.Cash) -eq 10) "B $($before.Bank)/$($before.Cash) -> $($now.Bank)/$($now.Cash)"
# The backup the server made is the old save, file for file.
$pre = @(Get-ChildItem "$dataRoot\drn_backups" -Directory -Filter "pre-upgrade-f$oldFormat-*" -ErrorAction SilentlyContinue)[0]
$changed = @(if ($pre) { Get-ChildItem -LiteralPath "$work\save" -Recurse -File | Where-Object {
    $copy = "$($pre.FullName)\files\$($_.FullName.Substring("$work\save".Length + 1))"
    !(Test-Path -LiteralPath $copy) -or (Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $_.FullName).Hash } })
Check 'H1-17,U6-45' 'the server''s backup holds the old save unchanged' ($pre -and $changed.Count -eq 0) "$($pre.Name); different or absent: $(($changed | Select-Object -First 3 | ForEach-Object Name) -join ', ')"
See 'H1-17' 'The old save holds accounts, money and items only: property and businesses written by an old server are not in it.'
