<#
.SYNOPSIS
Turns the eight released Buildkit Workshop addons off for a test run, and puts the settings file back after it.

.DESCRIPTION
-Off keeps a copy of Steam's s&box workshop-addons.json and sets the eight release items to "false". -Restore puts that
exact copy back. Run both with every editor of yours closed: a running game writes the file itself.
#>
param( [switch] $Off, [switch] $Restore, [string] $Backup = "$env:TEMP\buildkit-workshop-addons.backup.json" )
$ErrorActionPreference = 'Stop'
. ( Join-Path ( Split-Path -Parent $PSScriptRoot ) 'Engine.ps1' )
$file = Join-Path ( Get-SteamEngine ) 'config\workshop-addons.json'
$ids = 3858906407, 3858907548, 3858907174, 3858906846, 3860442624, 3860503892, 3862537669, 3862537151
if ( $Off -eq $Restore ) { throw 'Give -Off or -Restore.' }
if ( $Restore ) {
	if ( -not ( Test-Path -LiteralPath $Backup ) ) { throw "No copy at $Backup." }
	Copy-Item -LiteralPath $Backup -Destination $file -Force
	if ( ( Get-FileHash -LiteralPath $file ).Hash -ne ( Get-FileHash -LiteralPath $Backup ).Hash ) { throw 'The settings file did not come back as it was.' }
	Remove-Item -LiteralPath $Backup
	Write-Host 'Workshop addon settings are back as they were.'
	return
}
# A copy left from a run that never restored is the player's real choice: keep it.
if ( Test-Path -LiteralPath $Backup ) { throw "An unrestored copy is at $Backup. Restore it first (-Restore)." }
Copy-Item -LiteralPath $file -Destination $Backup
$settings = [IO.File]::ReadAllText( $file ) | ConvertFrom-Json
foreach ( $id in $ids ) {
	$entry = $settings."facepunch.sandbox.$id"
	if ( $entry ) { $entry.Value = 'false' }
	else { $settings | Add-Member "facepunch.sandbox.$id" ( [pscustomobject]@{ Value = 'false'; Timeout = -1; DeleteAt = 0 } ) }
}
[IO.File]::WriteAllText( $file, ( $settings | ConvertTo-Json -Depth 8 ), [Text.UTF8Encoding]::new( $false ) )
Write-Host "Eight release addons are off; the copy is at $Backup."
