# Rows: R-56, P-13. The server owner lists a car in DisabledVehicles: no new grant, cars already owned stay,
# other models still work, and taking it off the list allows it again.
$file = "$($Mp.Data)\settings.json"
$was = if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Raw } else { '{}' }
function Get-CarCount([string]$who) { [int](Ask Server "GameManager.Current.OwnedBook($who).Cars.count") }
function Send-Grant([string]$account, [string]$model) {
    $mark = Get-LogMark
    $null = Send-Console Server "rp_vehicle_grant $account $model"
    Start-Sleep 3
    (Get-ServerLog $mark 'Granted|Not granted') -join ' '
}
$said = Send-Grant $Mp.A 'drn.service_van'
$owned = Get-CarCount A
Check 'R-56' 'the van is granted while it is not listed' ($said -match 'Granted drn\.service_van') $said
$settings = $was | ConvertFrom-Json
$settings | Add-Member -NotePropertyName DisabledVehicles -NotePropertyValue @('drn.service_van') -Force
Set-ServerData 'settings.json' ($settings | ConvertTo-Json -Depth 20)
$null = Send-Console Server 'rp_settings_reload'
Start-Sleep 3
$said = Send-Grant $Mp.B 'drn.service_van'
Check 'R-56' 'a listed model is not granted' ($said -match 'is in DisabledVehicles') $said
Check 'R-56' 'the car A already owns stays' ((Get-CarCount A) -eq $owned) "$owned"
$said = Send-Grant $Mp.B 'drn.buggy'
Check 'R-56' 'another model is still granted' ($said -match 'Granted drn\.buggy') $said
Set-ServerData 'settings.json' $was
$null = Send-Console Server 'rp_settings_reload'
Start-Sleep 3
$said = Send-Grant $Mp.B 'drn.service_van'
Check 'R-56' 'off the list it is granted again' ($said -match 'Granted drn\.service_van') $said
