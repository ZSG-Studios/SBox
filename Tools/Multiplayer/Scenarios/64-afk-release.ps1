# Rows: R-66, P-25. A takes the one courier seat and does nothing: a warning, then A is returned to Citizen and B can
# take the seat. Uses a 30 s warning and 45 s release for this run only.
$file = "$($Mp.Data)\activities.json"
$was = if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Raw } else { '{}' }
Set-ServerData 'activities.json' '{"Afk":{"WarnSeconds":30,"ActionSeconds":45,"Action":"away","ExemptAdmins":false,"ReturnToCitizen":true}}'
$null = Send-Console Server 'rp_activities_reload'
$null = Ask B "GameManager.RoleplayCommand('citizen')"
Start-Sleep 5
$null = Ask A "GameManager.RoleplayCommand('courier')"
Start-Sleep 3
$job = Get-PlayerJob A
Check 'R-66' 'A takes the courier seat' ($job -match '(?i)courier') $job
if ($job -match '(?i)courier') {
    $null = Wait-Until { (Get-PlayerJob A) -notmatch '(?i)courier' } 65
    $job = Get-PlayerJob A
    Check 'R-66,P-25' 'after standing idle A is no longer the courier' ($job -notmatch '(?i)courier') $job
    $null = Ask B "GameManager.RoleplayCommand('courier')"
    Start-Sleep 4
    $job = Get-PlayerJob B
    Check 'R-66' 'the freed seat can be taken by B' ($job -match '(?i)courier') $job
    See 'P-25' 'A saw the idle warning, then the away notice, and the scoreboard marks A away.'
}
$null = Ask B "GameManager.RoleplayCommand('citizen')"
Set-ServerData 'activities.json' $was
$null = Send-Console Server 'rp_activities_reload'
