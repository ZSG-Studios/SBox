<#
.SYNOPSIS
The joint QA run of Safeguard's player sharing and the Kestrel turret fixes, from a closed editor to a closed editor.

.DESCRIPTION
Turns the eight released Workshop addons off, then: the turret cases on the old turret code (d095711, exported to a
folder of its own and linked in its place), the cases on the current turret, its two-player checks, the sharing proof, the
Sharing page pictures, and the normal tests of safeguard and circuit. Closes the editor it opened and puts the addon
settings and the turret link back, also after a failure. Steam's game is left alone. The turret's own
Tools/Check.ps1 is run last. Logs go to Exports/Joint.

-Only picks phases: old, turret, guest, sharing, protect, pages, tests.
-OldCopy is where the old turret code goes. -Refusal is what a guest must be told when a secret wire is refused.
#>
param( [string] $Only = 'old,turret,guest,sharing,protect,pages,tests', [string] $OldCopy = ( Join-Path ( [IO.Path]::GetTempPath() ) 'buildkit-joint-turret-d095711' ), [string] $Refusal = '' )
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
. "$root\tools\Harness.ps1"
$phases = $Only -split ','
$out = Join-Path $root 'Exports\Joint'
New-Item -ItemType Directory -Force $out | Out-Null
$link = Join-Path $root 'play\Assets\turret'
$summary = [Collections.Generic.List[string]]::new()

if ( Get-HarnessProcess ) { throw 'Buildkit Play is already open. Close it first: this run opens and closes its own editor.' }

function Remove-TurretLink {
	if ( -not ( Test-Path -LiteralPath $link ) ) { return }
	if ( ( Get-Item -LiteralPath $link -Force ).LinkType -ne 'Junction' ) { throw "$link is not a link; not removed." }
	# Only the link goes, never the files behind it.
	[IO.Directory]::Delete( $link, $false )
}
function Invoke-Phase( [string] $Name, [string[]] $Arguments ) {
	Write-Host "== $Name"
	$log = Join-Path $out "$Name.log"
	& powershell -NoProfile -ExecutionPolicy Bypass -File @Arguments *>&1 | Tee-Object -FilePath $log | Out-Host
	$summary.Add( "$( if ( $LASTEXITCODE -eq 0 ) { 'PASS' } else { "FAIL ($LASTEXITCODE)" } ) | $Name" )
}
function Open-Editor { & powershell -NoProfile -ExecutionPolicy Bypass -File "$root\tools\Open-Play.ps1"; if ( $LASTEXITCODE ) { throw 'Open-Play failed.' } }
function Close-Editor {
	$process = Get-HarnessProcess
	if ( -not $process ) { return }
	$window = Get-Process -Id $process.Id
	$null = $window.CloseMainWindow()
	if ( -not $window.WaitForExit( 90000 ) ) { Stop-Process -Id $process.Id; $window.WaitForExit( 30000 ) | Out-Null }
}

& "$PSScriptRoot\Addons.ps1" -Off
try {
	if ( $phases -contains 'old' ) {
		Remove-TurretLink
		if ( Test-Path -LiteralPath $oldCopy ) { Remove-Item -LiteralPath $oldCopy -Recurse -Force }
		New-Item -ItemType Directory -Force $oldCopy | Out-Null
		$zip = Join-Path $oldCopy 'old.zip'
		& git -C "$root\..\circuit_turret" archive --format=zip -o $zip d095711 Assets/turret
		if ( $LASTEXITCODE ) { throw 'Could not export d095711.' }
		Expand-Archive -LiteralPath $zip -DestinationPath $oldCopy
		New-Item -ItemType Junction -Path $link -Target ( Join-Path $oldCopy 'Assets\turret' ) | Out-Null
		try { Open-Editor; Invoke-Phase 'turret-old' @( "$PSScriptRoot\Turret.ps1", '-Label', 'old', '-Cases', 'post,cross,empty,byhand' ) }
		finally { Close-Editor; Remove-TurretLink }
	}
	Open-Editor
	try {
		if ( $phases -contains 'turret' ) { Invoke-Phase 'turret-new' @( "$PSScriptRoot\Turret.ps1", '-Label', 'new' ) }
		if ( $phases -contains 'guest' ) { Invoke-Phase 'turret-guest' @( "$PSScriptRoot\TurretGuest.ps1" ) }
		if ( $phases -contains 'sharing' ) { Invoke-Phase 'sharing' @( "$PSScriptRoot\Sharing.ps1" ) }
		if ( $phases -contains 'protect' ) { Invoke-Phase 'protect' ( @( "$PSScriptRoot\Protect.ps1" ) + $( if ( $Refusal ) { '-Refusal', $Refusal } ) ) }
		if ( $phases -contains 'pages' ) { Invoke-Phase 'sharing-pages' @( "$PSScriptRoot\SharingPage.ps1" ) }
		if ( $phases -contains 'tests' ) { Invoke-Phase 'addon-tests' @( "$root\tools\Test.ps1", '-Only', 'safeguard,circuit' ) }
	}
	finally { Close-Editor }
}
finally { & "$PSScriptRoot\Addons.ps1" -Restore }
if ( $phases -contains 'tests' ) { Invoke-Phase 'turret-check' @( "$root\..\circuit_turret\Tools\Check.ps1" ) }
$summary | Set-Content -LiteralPath ( Join-Path $out 'summary.txt' )
$summary | ForEach-Object { Write-Host $_ }
if ( $summary -match '^FAIL' ) { exit 1 }
