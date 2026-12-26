<#
.SYNOPSIS
The joint editor run: one editor, one Play session, one second player, every case file's functions in turn.

.DESCRIPTION
Turns the released Workshop addons off and compiles the turret's assets if a source is newer than its compiled file.
Then: the cases that need no second player, the second player joins once and the Guest cases run, and the unit tests
that cover what differs from -Since (tools/Test.ps1 -Changed). Steam's game is left alone; only the editor and the guest this run opened are closed, and the
addon settings are put back, also after a failure. Logs and pictures go to Exports/Joint/<phase>.

A case file is tools/Joint/<name>.ps1: first line "# Covers: <folders>", only definitions, and a function
Test-Joint<Name> and/or Test-Joint<Name>Guest. It opens no editor and joins nobody. A file without these is not run.

The smoke phase always runs first and stops the whole run when either engine log has a script exception. Later, an
exception from one of our addons skips the phases that depend on it: every phase for Safeguard, which acts in every
scene, else the phases whose files cover that addon.

-Changed runs only phases whose covered folders differ from -Since (the live commit), committed or not.
-Again runs what failed last time and what changed since that run.
-Only names phases (turret, mount, parts, blueprint, alignstack, extras, ghosting, guards, menu, page, sharing, protect, turretguest, tests).
-Restarts adds the sharing checks that restart Play. -Old adds the old turret's last rocket and mounting, last, in an
editor of its own.
#>
param(
	[string] $Only = '',
	[switch] $Changed,
	[string] $Since = '6d647f8',
	[string] $TurretSince = 'd095711',
	[switch] $Again,
	[switch] $Restarts,
	[switch] $Old,
	[string] $OldCopy = ( Join-Path ( [IO.Path]::GetTempPath() ) 'buildkit-joint-turret-d095711' ),
	[string] $Refusal = 'A secret value goes through here. Only its owner can wire or change this.'
)
$ErrorActionPreference = 'Stop'
$started = [Diagnostics.Stopwatch]::StartNew()
$root = Split-Path -Parent ( Split-Path -Parent $PSScriptRoot )
$turretRoot = Join-Path $root '..\circuit_turret'
. "$root\tools\Workshop\Pictures.ps1"
. "$PSScriptRoot\Guest.ps1"
. "$PSScriptRoot\Hands.ps1"
$out = Join-Path $root 'Exports\Joint'
New-Item -ItemType Directory -Force $out | Out-Null
$link = Join-Path $root 'play\Assets\turret'
$engineLogs = 'D:\SteamLibrary\steamapps\common\sbox\logs'
$script:Lines = [Collections.Generic.List[string]]::new()
$summary = [Collections.Generic.List[string]]::new()
$broken = [Collections.Generic.List[string]]::new()
$script:Restarts = [bool]$Restarts
$script:Refusal = $Refusal
$script:HostGame = 0
$script:GuestGame = 0
# Addon -> the phase in which one of its scripts threw.
$script:Thrown = @{}
$script:Exceptions = 0

# What the case files are given.
function Judge( [string] $Case, [string] $What, [bool] $Ok ) {
	if ( $Ok ) { Say "PASS | $Case | $What" } else { Say "FAIL | $Case | $What"; $script:Failed.Add( "$Case`: $What" ) }
}
# The block runs inside this function and would see its variables, so theirs carry names no case file uses.
function Wait-State {
	param(
		[Parameter( Mandatory, Position = 0 )][Alias( 'Is' )][scriptblock] $waitBlock,
		[Alias( 'What' )][string] $waitText = 'the state',
		[Alias( 'Seconds' )][double] $waitLimit = 10
	)
	$waitClock = [Diagnostics.Stopwatch]::StartNew()
	while ( $true ) {
		if ( & $waitBlock ) { return }
		if ( $waitClock.Elapsed.TotalSeconds -ge $waitLimit ) { throw "not reached in $waitLimit s: $waitText" }
		Start-Sleep -Milliseconds 100
	}
}
function Get-ChangedFiles( [string] $Repo, [string] $From ) {
	$done = @( & git -C $Repo diff --name-only $From )
	if ( $LASTEXITCODE ) { throw "git could not compare $Repo with $From." }
	return $done + @( & git -C $Repo ls-files --others --exclude-standard )
}
# The files under the covered folders that differ.
function Get-Covered( [string[]] $Folders, [string] $From, [string] $TurretFrom ) {
	$ours = Get-ChangedFiles $root $From
	foreach ( $folder in $Folders ) {
		if ( $folder -eq 'circuit_turret' ) { Get-ChangedFiles $turretRoot $TurretFrom | Where-Object { $_ -like 'Assets/*' } | ForEach-Object { "circuit_turret/$_" } }
		else { $ours | Where-Object { $_ -like "$folder/Assets/*" } }
	}
}

# Phase name, file, and the middle of its function names.
$known = @(
	@{ Name = 'turret'; File = 'Turret.ps1'; Function = 'Turret' }
	@{ Name = 'mount'; File = 'TurretMount.ps1'; Function = 'TurretMount' }
	@{ Name = 'parts'; File = 'MovingParts.ps1'; Function = 'Parts' }
	@{ Name = 'forces'; File = 'Forces.ps1'; Function = 'Forces' }
	@{ Name = 'forcespull'; File = 'ForcesPull.ps1'; Function = 'ForcesPull' }
	@{ Name = 'forcesdrive'; File = 'ForcesDrive.ps1'; Function = 'ForcesDrive' }
	@{ Name = 'forcespaste'; File = 'ForcesPaste.ps1'; Function = 'ForcesPaste' }
	@{ Name = 'riders'; File = 'Riders.ps1'; Function = 'Riders' }
	@{ Name = 'seatleave'; File = 'SeatLeave.ps1'; Function = 'SeatLeave' }
	@{ Name = 'copying'; File = 'Copying.ps1'; Function = 'Copying' }
	@{ Name = 'blueprint'; File = 'BlueprintZone.ps1'; Function = 'Blueprint' }
	@{ Name = 'alignstack'; File = 'AlignStack.ps1'; Function = 'AlignStack' }
	@{ Name = 'extras'; File = 'Extras.ps1'; Function = 'Extras' }
	@{ Name = 'ghosting'; File = 'Ghosting.ps1'; Function = 'Ghosting' }
	@{ Name = 'guards'; File = 'Guards.ps1'; Function = 'Guards' }
	@{ Name = 'cost'; File = 'SafeguardCost.ps1'; Function = 'SafeguardCost' }
	@{ Name = 'sleep'; File = 'SafeguardSleep.ps1'; Function = 'SafeguardSleep' }
	@{ Name = 'guestprop'; File = 'GuestProp.ps1'; Function = 'GuestProp' }
	@{ Name = 'menu'; File = 'MenuCursor.ps1'; Function = 'MenuCursor' }
	@{ Name = 'page'; File = 'SharingPage.ps1'; Function = 'SharingPage' }
	@{ Name = 'sharing'; File = 'Sharing.ps1'; Function = 'Sharing' }
	@{ Name = 'protect'; File = 'Protect.ps1'; Function = 'Protect' }
	@{ Name = 'turretguest'; File = 'TurretGuest.ps1'; Function = 'Turret' }
	@{ Name = 'partcost'; File = 'PartCost.ps1'; Function = 'PartCost' }
	@{ Name = 'nobridge'; File = 'NoBridge.ps1'; Function = 'NoBridge' }
)
$last = Join-Path $out 'last.json'
$retry = @()
$wanted = @( $Only -split ',' | Where-Object { $_ } )
if ( $Again ) {
	if ( -not ( Test-Path -LiteralPath $last ) ) { throw '-Again needs an earlier run.' }
	$before = Get-Content -Raw -LiteralPath $last | ConvertFrom-Json
	$retry = @( $before.failed )
	$Since = $before.commit
	# Unit tests that failed are picked again only against the commit they were picked against.
	$testsSince = if ( $retry -contains 'tests' -and $before.since ) { $before.since } else { $before.commit }
	$TurretSince = $before.turret
	$Changed = $true
}

$unknown = @( $wanted | Where-Object { $_ -ne 'tests' -and @( $known | ForEach-Object { $_.Name } ) -notcontains $_ } )
if ( $unknown.Count ) { throw "No phase is called $( $unknown -join ', ' )." }
$plan = @()
foreach ( $phase in $known ) {
	if ( $wanted.Count -and $wanted -notcontains $phase.Name ) { continue }
	$path = Join-Path $PSScriptRoot $phase.File
	$functions = @()
	$covers = @()
	if ( Test-Path -LiteralPath $path ) {
		$ast = [Management.Automation.Language.Parser]::ParseFile( $path, [ref]$null, [ref]$null )
		$functions = @( $ast.FindAll( { param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] }, $false ) | ForEach-Object Name )
		if ( ( Get-Content -LiteralPath $path -TotalCount 1 ) -match '^# Covers:\s*(.+)$' ) { $covers = @( $Matches[1] -split '[,\s]+' | Where-Object { $_ } ) }
	}
	$entry = "Test-Joint$( $phase.Function )"
	$item = @{ Name = $phase.Name; Path = $path; Covers = $covers
		Solo = $( if ( $functions -contains $entry ) { $entry } ); Guest = $( if ( $functions -contains "${entry}Guest" ) { "${entry}Guest" } ) }
	if ( -not $item.Solo -and -not $item.Guest ) { $summary.Add( "NOT RUN | $( $phase.Name ) | $( $phase.File ) has no case functions yet" ); continue }
	$files = @( if ( $covers ) { Get-Covered $covers $Since $TurretSince } )
	if ( $Changed -and $covers -and -not $files.Count -and $retry -notcontains $phase.Name ) { $summary.Add( "NOT RUN | $( $phase.Name ) | nothing it covers changed" ); continue }
	$item.Files = $files
	$plan += $item
}
if ( -not $testsSince ) { $testsSince = $Since }
$tests = -not $wanted.Count -or $wanted -contains 'tests'
$turretNeeded = @( $plan | Where-Object { $_.Name -in 'turret', 'mount', 'turretguest' } ).Count -gt 0

if ( Get-HarnessProcess ) { throw 'Buildkit Play is already open. Close it first: this run opens and closes its own editor.' }

# A script that throws in the engine fails no case by itself, so each phase reads what the editor logged meanwhile.
function Add-ScriptErrors( [string] $Name, [datetime] $From ) {
	$stamp = $From.ToString( 'yyyy/MM/dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture )
	foreach ( $log in 'sbox-dev.log', 'sbox.log' ) {		$file = Join-Path $engineLogs $log
		if ( -not ( Test-Path -LiteralPath $file ) ) { $summary.Add( "NOT CHECKED | $Name | no $log in $engineLogs" ); continue }
		$seen = @( Select-String -LiteralPath $file -Pattern "^(\S+ \d\d:\d\d:\d\d)\S*\s.*?(Exception when calling .*|Breen\.ScriptException.*|Error calculating hash on .*|[\w.]+Exception: .*)$" |
			Where-Object { $_.Matches[0].Groups[1].Value -ge $stamp } | ForEach-Object { $said = $_.Matches[0].Groups[2].Value.Trim(); $said.Substring( 0, [Math]::Min( 300, $said.Length ) ) } )
		foreach ( $group in $seen | Group-Object ) { $summary.Add( "FAIL | $Name | $log logged $( $group.Count ) times: $( $group.Name )" ) }
		$script:Exceptions += $seen.Count
		foreach ( $one in $seen ) {
			if ( $one -match 'on (Safeguard|Circuit|Blueprint|Sign|Surface|Align|Stack|Access|Kestrel)\w*' ) {
				$addon = if ( $Matches[1] -eq 'Kestrel' ) { 'circuit_turret' } else { $Matches[1].ToLowerInvariant() }
				if ( -not $script:Thrown[$addon] ) { $script:Thrown[$addon] = $Name }
			}
		}
		if ( $seen.Count ) {			New-Item -ItemType Directory -Force ( Join-Path $out $Name ) | Out-Null
			Copy-Item -LiteralPath $file -Destination ( Join-Path $out "$Name\$log" ) -Force
			if ( $broken -notcontains $Name ) { $broken.Add( $Name ) }
		}
	}
}

# The addon whose exception makes this phase not worth running, or nothing.
function Get-Blocker( $Phase ) {
	if ( $script:Thrown['safeguard'] ) { return 'safeguard' }
	return @( $Phase.Covers | Where-Object { $script:Thrown[$_] } )[0]
}
# One phase's function, in a scope of its own, followed by the cleanup of the scene.
function Invoke-Case( $Phase, [string] $Function ) {
	$name = $Phase.Name
	if ( $addon = Get-Blocker $Phase ) { $summary.Add( "NOTE | $Function | runs although $addon threw in $( $script:Thrown[$addon] ): read its results with that in mind" ) }
	Write-Host "== $name ($Function)$( if ( $Phase.Files ) { ', covers ' + ( $Phase.Files -join ', ' ) } )"
	$clock = [Diagnostics.Stopwatch]::StartNew()
	$startedAt = Get-Date
	$script:PictureFolder = Join-Path $out $name
	New-Item -ItemType Directory -Force $script:PictureFolder | Out-Null
	$script:Lines.Clear()
	$failedBefore = $script:Failed.Count
	try { & { . $Phase.Path; & $Function } }
	catch { $script:Failed.Add( "$name`: $_" ); Say "FAIL | $name | $_" }
	finally {
		$script:HarnessEditorId = $script:HostGame
		foreach ( $undo in { Stop-PicturePress }, { Hide-PictureMenu }, { Invoke-PictureScene 'clear' | Out-Null },
			{ Wait-State -What 'the player alive again' -Seconds 15 { ( Invoke-Script $script:HostGame 'var p = Player.FindLocalPlayer(); return (p.IsValid() && p.Health > 0).ToString();' ) -eq 'True' } } ) {
			try { & $undo } catch { Say "NOTE | $name | cleaning up: $_" }
		}
	}
	$bad = $script:Failed.Count - $failedBefore
	[IO.File]::AppendAllLines( ( Join-Path $script:PictureFolder 'results.txt' ), $script:Lines )
	$summary.Add( "$( if ( $bad ) { "FAIL ($bad)" } else { 'PASS' } ) | $Function | $( [int]$clock.Elapsed.TotalSeconds ) s" )
	if ( $bad -and $broken -notcontains $name ) { $broken.Add( $name ) }
	# The smoke phase reads from before the editor opened: the engine logs a repeated error five times and then mutes it,
	# so one that starts as Play starts would be over before the phase begins.
	Add-ScriptErrors $name $( if ( $name -eq 'smoke' ) { $script:Opened } else { $startedAt } )
	# Said as the phase ends, so it can be read while the run goes on.
	$ended = @( $summary | Where-Object { $_ -like "* | $Function | *" -or $_ -like "FAIL | $name | *" } )
	$ended | ForEach-Object { Write-Host "ENDED | $_" }
	$ended | Add-Content -LiteralPath ( Join-Path $out 'progress.txt' )
}

# A phase whose test script was at fault is asked for again while the run still has its editor: its name in
# Exports/Joint/again.txt. The case file is read anew, so the fix is what runs.
function Invoke-Again( $Plan, [string] $Kind ) {
	$ask = Join-Path $out "again-$Kind.txt"
	while ( Test-Path -LiteralPath $ask ) {
		$names = @( Get-Content -LiteralPath $ask | ForEach-Object { $_ -split '[,\s]+' } | Where-Object { $_ } )
		Remove-Item -LiteralPath $ask
		foreach ( $phase in $Plan | Where-Object { $names -contains $_.Name -and $_.$Kind } ) {
			Write-Host "AGAIN | $( $phase.$Kind )"
			Invoke-Case $phase $phase.$Kind
			if ( $Kind -eq 'Guest' -and $null -ne $script:Kept ) { Restore-Shares $script:Kept }
		}
	}
}
function Open-Editor { & powershell -NoProfile -ExecutionPolicy Bypass -File "$root\tools\Open-Play.ps1"; if ( $LASTEXITCODE ) { throw 'Open-Play failed.' } }
function Close-Editor {
	$process = Get-HarnessProcess
	if ( -not $process ) { return }
	$window = Get-Process -Id $process.Id
	# It is on the tests' own desktop. Its window is closed there, which destroys the editor's scene before the script
	# engine; the quit command left the scene open and each of our scene systems then logged a disposal exception.
	. "$root\tools\TestWindow.ps1"
	Close-TestWindow $process.Id 60
	if ( -not $window.WaitForExit( 1000 ) ) { Stop-Process -Id $process.Id -ErrorAction SilentlyContinue; $window.WaitForExit( 30000 ) | Out-Null }
}
# Sources without a compiled file, or newer than it. A turret first compiled by the editor that plays it may not be
# placeable, so those are compiled by an editor of their own.
function Get-Stale( [string] $Folder ) {
	@( Get-ChildItem -LiteralPath $Folder -Recurse -File | Where-Object Extension -in '.prefab', '.sent', '.vmdl', '.vmat' | Where-Object {
		-not ( Test-Path -LiteralPath "$( $_.FullName )_c" ) -or ( Get-Item -LiteralPath "$( $_.FullName )_c" ).LastWriteTimeUtc -lt $_.LastWriteTimeUtc } )
}
function Initialize-TurretAssets( [string] $Folder, [string] $Name ) {
	if ( -not ( Get-Stale $Folder ).Count ) { return }
	Write-Host "== compiling the $Name turret's assets"
	$clock = [Diagnostics.Stopwatch]::StartNew()
	Open-Editor
	try { Wait-State -What "the $Name turret's assets compiled" -Seconds 300 { -not ( Get-Stale $Folder ).Count } }
	finally { Close-Editor }
	$summary.Add( "TIME | compiling the $Name turret | $( [int]$clock.Elapsed.TotalSeconds ) s" )
}

& "$PSScriptRoot\Addons.ps1" -Off
try {
	if ( $turretNeeded ) { Initialize-TurretAssets "$turretRoot\Assets\turret" 'current' }
	if ( $plan.Count -or $tests ) {
		$clock = [Diagnostics.Stopwatch]::StartNew()
		$script:Opened = Get-Date
		Open-Editor
		$summary.Add( "TIME | opening the editor | $( [int]$clock.Elapsed.TotalSeconds ) s" )
		try {
			if ( $plan.Count ) {
				Invoke-PictureRun 'joint' {
					$script:HostGame = $script:HarnessEditorId
					Invoke-Case @{ Name = 'smoke'; Path = "$PSScriptRoot\Smoke.ps1"; Covers = @( 'safeguard' ) } 'Test-JointSmoke'
					# A first hold alone that catches nothing is recorded but does not stop: what matters is that later ones work.
					if ( $script:Exceptions -or @( $script:Failed | Where-Object { $_ -notlike '*the first hold*' } ).Count ) { Write-Host 'STOPPED: the smoke phase failed.'; throw 'STOPPED: the smoke phase failed. Nothing else was run.' }
					# First what one player can show, then what needs the second. The motion unit tests make players of their
					# own in the live scene, so they run last.
					$soloFirst = 'parts', 'forces', 'forcespull', 'forcesdrive', 'forcespaste', 'blueprint', 'turret', 'mount', 'alignstack'
					$guestFirst = 'sharing', 'protect', 'riders', 'seatleave', 'copying', 'forces', 'ghosting', 'guards', 'cost', 'menu', 'page', 'turretguest'
					$sort = { param( $names ) @( foreach ( $name in $names ) { $plan | Where-Object { $_.Name -eq $name } } ) + @( $plan | Where-Object { $_.Name -notin $names } ) }
					$solo = @( & $sort $soloFirst | Where-Object { $_.Solo } )
					$rest = @( $solo | Where-Object { $_.Name -ne 'riders' } )
					$last = @( $solo | Where-Object { $_.Name -eq 'riders' } )
					$withGuest = @( & $sort $guestFirst | Where-Object { $_.Guest } )
					foreach ( $phase in $rest ) { Invoke-Case $phase $phase.Solo }
					Invoke-Again $rest 'Solo'
					Write-Host 'PART | the one-player phases are done'
					if ( -not $withGuest.Count ) { foreach ( $phase in $last ) { Invoke-Case $phase $phase.Solo }; return }
					$kept = $null
					try {
						$clock = [Diagnostics.Stopwatch]::StartNew()
						Start-JointGuest
						$summary.Add( "TIME | the second player joining | $( [int]$clock.Elapsed.TotalSeconds ) s" )
						$kept = Save-Shares
						$script:Kept = $kept
						$before = $script:Failed.Count
						Invoke-Case @{ Name = 'smoke'; Path = "$PSScriptRoot\Smoke.ps1"; Covers = @( 'safeguard' ) } 'Test-JointSmokeGuest'
						# exit still runs every finally, so the guest, the editor and the settings are put back.
						if ( @( $script:Failed | Select-Object -Skip $before | Where-Object { $_ -notlike '*the first hold*' } ).Count ) { Write-Host "STOPPED: the second player's holds failed in smoke."; exit 1 }
						foreach ( $phase in $withGuest ) {
							Invoke-Case $phase $phase.Guest
							Restore-Shares $kept
						}
						Invoke-Again $withGuest 'Guest'
					}
					catch {
						$summary.Add( "FAIL | second player | $_" )
						foreach ( $phase in $withGuest ) { $summary.Add( "NOT RUN | $( $phase.Guest ) | it needs the second player, which failed (or a phase before it did)" ); $broken.Add( $phase.Name ) }
					}
					finally {
						$script:HarnessEditorId = $script:HostGame
						if ( $null -ne $kept ) { Restore-Shares $kept }
						Stop-JointGuest
					}
					Write-Host 'PART | the two-player phases are done'
					Invoke-Again $solo 'Solo'
					foreach ( $phase in $last ) { Invoke-Case $phase $phase.Solo }
				}
				if ( $script:Edited ) { $summary.Add( "NOTE | scripts changed during the run | $( $script:Edited -join ', ' )" ) }
			}
			if ( $tests ) {
				$clock = [Diagnostics.Stopwatch]::StartNew()
				$startedAt = Get-Date
				& powershell -NoProfile -ExecutionPolicy Bypass -File "$root\tools\Test.ps1" -Changed -Commit $testsSince *>&1 | Tee-Object -FilePath ( Join-Path $out 'addon-tests.log' ) | Out-Host
				$result = if ( $LASTEXITCODE ) { "FAIL ($LASTEXITCODE)" } elseif ( Select-String -LiteralPath ( Join-Path $out 'addon-tests.log' ) -SimpleMatch 'nothing was run' -Quiet ) { 'NOTHING RUN' } else { 'PASS' }
				$summary.Add( "$result | unit tests of what differs from $testsSince | $( [int]$clock.Elapsed.TotalSeconds ) s" )
				if ( $LASTEXITCODE ) { $broken.Add( 'tests' ) }
				Add-ScriptErrors 'tests' $startedAt
			}
		}
		finally { Close-Editor }
	}
	if ( $Old ) {
		if ( -not ( Test-Path -LiteralPath "$OldCopy\Assets\turret\kestrel.prefab" ) ) {
			New-Item -ItemType Directory -Force $OldCopy | Out-Null
			$zip = Join-Path $OldCopy 'old.zip'
			& git -C $turretRoot archive --format=zip -o $zip d095711 Assets/turret
			if ( $LASTEXITCODE ) { throw 'Could not export d095711.' }
			Expand-Archive -LiteralPath $zip -DestinationPath $OldCopy -Force
		}
		if ( ( Get-Item -LiteralPath $link -Force ).LinkType -ne 'Junction' ) { throw "$link is not a link; not changed." }
		$target = ( Get-Item -LiteralPath $link -Force ).Target | Select-Object -First 1
		# Only the link goes, never the files behind it.
		[IO.Directory]::Delete( $link, $false )
		try {
			New-Item -ItemType Junction -Path $link -Target "$OldCopy\Assets\turret" | Out-Null
			Initialize-TurretAssets "$OldCopy\Assets\turret" 'old'
			Open-Editor
			try {
				$script:PictureFolder = Join-Path $out 'turret-old'
				Invoke-PictureRun 'joint-old' {
					$script:HostGame = $script:HarnessEditorId
					Invoke-Case @{ Name = 'turret-old'; Path = "$PSScriptRoot\Turret.ps1" } 'Test-JointTurretOld'
				}
			}
			finally { Close-Editor }
		}
		finally {
			if ( Test-Path -LiteralPath $link ) { [IO.Directory]::Delete( $link, $false ) }
			New-Item -ItemType Junction -Path $link -Target $target | Out-Null
		}
	}
}
catch { $summary.Add( "FAIL | run | $_" ) }
finally {
	& "$PSScriptRoot\Addons.ps1" -Restore
	if ( $tests -and @( Get-Covered @( 'circuit_turret' ) $Since $TurretSince ).Count ) {
		# Under PowerShell 7: the check fails under 5.1, and a line on stderr must not end this block before the summary is written.
		$ErrorActionPreference = 'Continue'
		& pwsh -NoProfile -File "$turretRoot\Tools\Check.ps1" *>&1 | Tee-Object -FilePath ( Join-Path $out 'turret-check.log' ) | Out-Host
		$summary.Add( "$( if ( $LASTEXITCODE ) { "FAIL ($LASTEXITCODE)" } else { 'PASS' } ) | turret Check.ps1" )
	}
	$summary.Add( "TIME | whole run | $( [int]$started.Elapsed.TotalSeconds ) s" )
	# Written for a run that stopped early too.
	$summary | Set-Content -LiteralPath ( Join-Path $out 'summary.txt' )
	@{ commit = "$( & git -C $root rev-parse HEAD )"; since = $testsSince; turret = "$( & git -C $turretRoot rev-parse HEAD )"; failed = @( $broken ) } |
		ConvertTo-Json | Set-Content -LiteralPath $last
}
$summary | ForEach-Object { Write-Host $_ }
if ( $summary -match '^FAIL' ) { exit 1 }
