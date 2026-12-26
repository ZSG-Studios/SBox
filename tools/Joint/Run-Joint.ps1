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
param( [string] $Only = 'old,turret,guest,sharing,protect,blueprint,parts,mount,extras,pages,tests', [string] $OldCopy = ( Join-Path ( [IO.Path]::GetTempPath() ) 'buildkit-joint-turret-d095711' ), [string] $Refusal = '' )
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
. "$root\tools\Harness.ps1"
$phases = $Only -split ','
$out = Join-Path $root 'Exports\Joint'
New-Item -ItemType Directory -Force $out | Out-Null
$link = Join-Path $root 'play\Assets\turret'
$summary = [Collections.Generic.List[string]]::new()
$engineLogs = 'D:\SteamLibrary\steamapps\common\sbox\logs'

if ( Get-HarnessProcess ) { throw 'Buildkit Play is already open. Close it first: this run opens and closes its own editor.' }

function Remove-TurretLink {
	if ( -not ( Test-Path -LiteralPath $link ) ) { return }
	if ( ( Get-Item -LiteralPath $link -Force ).LinkType -ne 'Junction' ) { throw "$link is not a link; not removed." }
	# Only the link goes, never the files behind it.
	[IO.Directory]::Delete( $link, $false )
}
# A script that throws in the engine fails no case by itself, so each phase reads what the editor logged meanwhile.
function Add-ScriptErrors( [string] $Name, [datetime] $Since ) {
	$from = $Since.ToString( 'yyyy/MM/dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture )
	# The editor's log, and the second player's.
	foreach ( $log in 'sbox-dev.log', 'sbox.log' ) {
		$file = Join-Path $engineLogs $log
		if ( -not ( Test-Path -LiteralPath $file ) ) { $summary.Add( "NOT CHECKED | $Name | no $log in $engineLogs" ); continue }
		$seen = @( Select-String -LiteralPath $file -Pattern "^(\S+ \d\d:\d\d:\d\d)\S*\s.*(Exception when calling .*|Breen\.ScriptException.*)$" |
			Where-Object { $_.Matches[0].Groups[1].Value -ge $from } | ForEach-Object { $_.Matches[0].Groups[2].Value.Trim() } )
		foreach ( $group in $seen | Group-Object ) { $summary.Add( "FAIL | $Name | $log logged $( $group.Count ) times: $( $group.Name )" ) }
		if ( $seen.Count ) { Copy-Item -LiteralPath $file -Destination ( Join-Path $out "$Name-$log" ) -Force }
	}
}
function Invoke-Phase( [string] $Name, [string[]] $Arguments ) {
	Write-Host "== $Name"
	$log = Join-Path $out "$Name.log"
	$since = Get-Date
	& powershell -NoProfile -ExecutionPolicy Bypass -File @Arguments *>&1 | Tee-Object -FilePath $log | Out-Host
	$code = $LASTEXITCODE
	$summary.Add( "$( if ( $code -eq 0 ) { 'PASS' } else { "FAIL ($code)" } ) | $Name" )
	Add-ScriptErrors $Name $since
	$global:LASTEXITCODE = $code
}
function Open-Editor { & powershell -NoProfile -ExecutionPolicy Bypass -File "$root\tools\Open-Play.ps1"; if ( $LASTEXITCODE ) { throw 'Open-Play failed.' } }
function Close-Editor {
	$process = Get-HarnessProcess
	if ( -not $process ) { return }
	$window = Get-Process -Id $process.Id
	$null = $window.CloseMainWindow()
	if ( -not $window.WaitForExit( 90000 ) ) { Stop-Process -Id $process.Id; $window.WaitForExit( 30000 ) | Out-Null }
}

# A turret whose assets are first compiled by the editor that plays them may not be placeable, so each version is
# opened once on its own, until its compiled files are on disk, and closed. The run itself starts a fresh editor.
function Initialize-TurretAssets( [string] $Folder, [string] $Name ) {
	Write-Host "== compiling the $Name turret's assets"
	Open-Editor
	try {
		$deadline = [DateTime]::UtcNow.AddMinutes( 5 )
		do {
			$sources = @( Get-ChildItem -LiteralPath $Folder -Recurse -File | Where-Object Extension -in '.prefab', '.sent', '.vmdl', '.vmat' )
			$missing = @( $sources | Where-Object { -not ( Test-Path -LiteralPath "$( $_.FullName )_c" ) } | ForEach-Object Name )
			if ( $sources.Count -and -not $missing.Count ) { Write-Host "$( $sources.Count ) assets compiled."; return }
			Start-Sleep -Seconds 5
		} while ( [DateTime]::UtcNow -lt $deadline )
		throw "STOPPED: after five minutes in the editor the $Name turret still has $( $missing.Count ) of $( $sources.Count ) assets uncompiled: $( $missing -join ', ' )"
	}
	finally { Close-Editor }
}
# The turret scripts exit 3 when no turret can be placed: nothing after that would mean anything.
function Assert-TurretPlaced( [string] $Name ) {
	if ( $LASTEXITCODE -eq 3 ) { throw "STOPPED: the turret could not be placed in $Name. See $out\$Name.log for why." }
}

& "$PSScriptRoot\Addons.ps1" -Off
try {
	if ( $phases -contains 'old' ) {
		Remove-TurretLink
		# An earlier export is kept, with the files the editor compiled in it.
		if ( -not ( Test-Path -LiteralPath "$oldCopy\Assets\turret\kestrel.prefab" ) ) {
			New-Item -ItemType Directory -Force $oldCopy | Out-Null
			$zip = Join-Path $oldCopy 'old.zip'
			& git -C "$root\..\circuit_turret" archive --format=zip -o $zip d095711 Assets/turret
			if ( $LASTEXITCODE ) { throw 'Could not export d095711.' }
			Expand-Archive -LiteralPath $zip -DestinationPath $oldCopy -Force
		}
		New-Item -ItemType Junction -Path $link -Target ( Join-Path $oldCopy 'Assets\turret' ) | Out-Null
		try {
			Initialize-TurretAssets "$oldCopy\Assets\turret" 'old'
			Open-Editor
			Invoke-Phase 'turret-old' @( "$PSScriptRoot\Turret.ps1", '-Label', 'old', '-Cases', 'post,cross,empty,byhand' )
			Assert-TurretPlaced 'turret-old'
		}
		finally { Close-Editor; Remove-TurretLink }
	}
	if ( $phases -contains 'turret' -or $phases -contains 'guest' -or $phases -contains 'mount' ) { Initialize-TurretAssets "$root\..\circuit_turret\Assets\turret" 'current' }
	Open-Editor
	try {
		if ( $phases -contains 'turret' ) { Invoke-Phase 'turret-new' @( "$PSScriptRoot\Turret.ps1", '-Label', 'new' ); Assert-TurretPlaced 'turret-new' }
		if ( $phases -contains 'guest' ) { Invoke-Phase 'turret-guest' @( "$PSScriptRoot\TurretGuest.ps1" ); Assert-TurretPlaced 'turret-guest' }
		if ( $phases -contains 'sharing' ) { Invoke-Phase 'sharing' @( "$PSScriptRoot\Sharing.ps1" ) }
		if ( $phases -contains 'protect' ) { Invoke-Phase 'protect' ( @( "$PSScriptRoot\Protect.ps1" ) + $( if ( $Refusal ) { '-Refusal', $Refusal } ) ) }
		if ( $phases -contains 'blueprint' ) { Invoke-Phase 'blueprint' @( "$PSScriptRoot\BlueprintZone.ps1" ) }
		if ( $phases -contains 'parts' ) { Invoke-Phase 'parts' @( "$PSScriptRoot\MovingParts.ps1" ) }
		if ( $phases -contains 'mount' ) { Invoke-Phase 'mount' @( "$PSScriptRoot\TurretMount.ps1" ) }
		if ( $phases -contains 'extras' ) { Invoke-Phase 'extras' @( "$PSScriptRoot\Extras.ps1" ) }
		if ( $phases -contains 'pages' ) { Invoke-Phase 'sharing-pages' @( "$PSScriptRoot\SharingPage.ps1" ) }
		if ( $phases -contains 'tests' ) { Invoke-Phase 'addon-tests' @( "$root\tools\Test.ps1", '-Only', 'safeguard,circuit,blueprint,sign,surface' ) }
	}
	finally { Close-Editor }
}
finally {
	& "$PSScriptRoot\Addons.ps1" -Restore
	# Written for a run that stopped early too.
	$summary | Set-Content -LiteralPath ( Join-Path $out 'summary.txt' )
}
if ( $phases -contains 'tests' ) { Invoke-Phase 'turret-check' @( "$root\..\circuit_turret\Tools\Check.ps1" ) }
$summary | ForEach-Object { Write-Host $_ }
if ( $summary -match '^FAIL' ) { exit 1 }
