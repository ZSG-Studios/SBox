# Rows: H1-11, U5-62, U6-45. The server is killed (not stopped) while money is moving and A carries a parcel.
# Afterwards nothing may be lost or created, an old payment code and the old parcel must pay nothing, a new parcel pays once,
# and the data must pass the offline check.
# Leaves the server and both clients up.
$dataRoot = Split-Path $Mp.Data
function Get-Sum { $x = Get-Money A; $y = Get-Money B; $x.Bank + $x.Cash + $y.Bank + $y.Cash }

# No ATM fees, so every move keeps A's and B's money added together the same.
Set-ServerData 'settings.json' '{"VoteDurationSeconds":20,"StartingBalance":20000,"BankDepositFeePercent":0,"BankWithdrawFeePercent":0}'
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
$null = Restart-Server
foreach ($who in 'A', 'B') { Check 'H1-11' "$who rejoins before the crash run" (Restart-Client $who) '' }
Start-Sleep 6

# A courier parcel (taken as in 62-courier) that is still pending when the server dies.
. "$PSScriptRoot\..\Courier.ps1"
Start-Courier
$oldRecipient = Start-Parcel
$parcel = $oldRecipient -ne ''
Check 'H1-11' 'A holds a parcel when the run starts' $parcel "recipient $oldRecipient"

$null = Ask A 'stand(find(DrnAtm))'
$null = Ask A 'GameManager.Current.RequestAtmSession(find(DrnAtm).first.GameObject.Id)'
Start-Sleep 2
$null = Ask A 'GameManager.Current.RequestAtmMove(find(DrnAtm).first.GameObject.Id, 200, new, false)'
Start-Sleep 2
$null = Ask B 'stand(player(A))'

# One confirmed payment, whose code is sent again after the restart.
$null = Ask A "GameManager.Current.RequestPaymentQuote(Bs, '10')"
$code = (Wait-Ask Server 'GameManager.paymentQuotes.pending.Values.first.Code' '^[0-9a-f-]{36}$') -replace '-', ''
Start-Sleep 2
$unpaid = (Get-Money B).Bank
$null = Ask A "GameManager.Current.RequestPaymentConfirmation('$code')"
Start-Sleep 3
$paid = (Get-Money B).Bank
Check 'H1-11' 'the confirmed payment pays before the kill' ($paid -gt $unpaid) "B bank $unpaid -> $paid"

$sum = Get-Sum
$a0 = Get-Money A; $b0 = Get-Money B

# A stream of ATM withdrawals and cash gifts from A, sent in the background so the server can be killed in the middle.
$start = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() + 6000
$lines = foreach ($i in 0..59) {
    "at($($start + $i * 350))"
    if ($i % 2) { "GameManager.Current.RequestCashGift('1', new, B)" }
    else { 'GameManager.Current.RequestAtmMove(find(DrnAtm).first.GameObject.Id, 1, new, false)' }
}
$source = Get-Content -LiteralPath "$PSScriptRoot\..\Probe.cs" -Raw -Encoding UTF8
$quoted = ($lines | ForEach-Object { '@"' + $_.Replace('"', '""') + '"' }) -join ', '
$path = "$($Mp.Stage)\probes\crash-burst.cs"
[IO.File]::WriteAllText($path, $source.Replace('__LINES__', $quoted))
$json = ConvertTo-NativeJson @{ path = $path.Replace('\', '/') }
$burst = Start-Process "$($Mp.Engine)\bin\managed\sbox-cli.exe" "--connect $($Mp.Procs['A'].Id) --call run_csharp $json" `
    -WindowStyle Hidden -PassThru -RedirectStandardOutput "$path.out"

# Kill about half way through the stream.
Start-Sleep -Milliseconds ([math]::Max(0, $start + 10000 - [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()))
$server = $Mp.Procs['Server']
Stop-Process -Id $server.Id -Force
$null = $server.WaitForExit(20000)
$null = $burst | Wait-Process -Timeout 60 -ErrorAction SilentlyContinue
if (!$burst.HasExited) { Stop-Process -Id $burst.Id -Force }

$null = Restart-Server
foreach ($who in 'A', 'B') { Check 'H1-11' "$who rejoins after the server was killed" (Restart-Client $who) '' }
Start-Sleep 6
$a1 = Get-Money A; $b1 = Get-Money B
$moved = $b1.Cash - $b0.Cash
Check 'H1-11,U5-62' 'after a kill no money is lost or created' ($moved -gt 0 -and (Get-Sum) -eq $sum) "before $sum, after $(Get-Sum); A $($a0.Bank)/$($a0.Cash) -> $($a1.Bank)/$($a1.Cash), B $($b0.Bank)/$($b0.Cash) -> $($b1.Bank)/$($b1.Cash)"
if ($moved -le 0 -or $moved -ge 30) {
    See 'H1-11' "The kill did not land inside the stream (B gained $moved of 30 gifts), so a crash during a write is not proven by this run."
}

$null = Ask A "GameManager.Current.RequestPaymentConfirmation('$code')"
Start-Sleep 3
$a2 = Get-Money A; $b2 = Get-Money B
Check 'H1-11' 'the payment code from before the kill pays nothing again' ($a2.Bank -eq $a1.Bank -and $b2.Bank -eq $b1.Bank) "A $($a1.Bank) -> $($a2.Bank), B $($b1.Bank) -> $($b2.Bank)"

if ($parcel) {
    Start-Courier
    $old = Send-Parcel $oldRecipient
    Check 'H1-11' 'the parcel pending at the kill pays nothing afterwards' ($old -match 'CourierDeliver ~ NoSuchJob' -and (Get-ParcelCount) -eq '0') "reply $old"
    $recipient = Start-Parcel
    Check 'H1-11' 'A collects a new parcel after the kill' ($recipient -ne '') "recipient $recipient"
    if ($recipient -ne '') {
        $pay = Get-Money A
        $first = Send-Parcel $recipient
        $got = Get-Money A
        $second = Send-Parcel $recipient
        Check 'H1-11' 'the new parcel pays once' ($first -match 'CourierDeliver ~ None' -and $second -match 'CourierDeliver ~ NoSuchJob' -and $got.Bank + $got.Cash -gt $pay.Bank + $pay.Cash) "replies $first / $second; $($pay.Bank)+$($pay.Cash) -> $($got.Bank)+$($got.Cash)"
    }
    $null = Send-Console A 'rp_business_duty drn.courier off'
}

$report = & "$($Mp.Repo)\Tools\Ops\Test-DrnInstall.ps1" -DataRoot $dataRoot
Check 'U5-62,U6-45' 'the saved data passes the offline check after the kill' ($LASTEXITCODE -eq 0) (($report | Select-String 'ERROR|errors') -join ' / ')
See 'H1-11' 'A delivery is not saved across a restart: the courier loses that run and starts another. Judge whether that is what "pending reconciled" asks for.'
