<#
.SYNOPSIS
Runs the Buildkit play-mode tests in Buildkit Play.

.DESCRIPTION
Each addon keeps its tests in <addon>/Tests/<Prefix>*Tests.csx (never published). One that names server
types ends in Tests.server.csx, so joining clients are not sent it. A test file
declares `public static class <Name>Tests` with `public static string Run()`, which returns ""
when all its checks pass, or the failures. Use <Prefix>Check (generated from
shared/tests/Check.csx.tmpl) to collect checks.

This script takes the Play lock and runs selected test classes that are already mounted in the editor.
Exit code 0 only when every test passed.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Test.ps1 -Only stack -Filter Spawn
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Test.ps1 -Changed
powershell -NoProfile -ExecutionPolicy Bypass -File tools/Test.ps1 -Changed 74875e9 -List
#>
param(
	# Addon folders to test, comma separated. Default: all.
	[string] $Only,

	# Run only test classes whose name contains this, or any of these comma separated parts.
	[string] $Filter = '',

	# Also run the integration scale benchmarks (BuildkitScale*). They build thousands of objects
	# and are heavy on the PC, so normal runs leave them out.
	[switch] $Scale,

	# Run the strict crowd alone, once, with 64 simulated owners.
	[switch] $Crowd64,

	# Only the test classes that cover what differs from a commit (tools/ChangedTests.ps1 says how they are found),
	# uncommitted and new files included. Prints what is picked and what is left out. Opens Buildkit Play if no
	# test editor is open. -Only, -Filter and -Scale narrow or widen it as usual.
	[switch] $Changed,

	# The commit -Changed compares with, written right after it. Default: the release that is live now.
	[Parameter( Position = 0 )][string] $Commit = '6d647f8',

	# With -Changed: also take the classes that name a changed class but nothing that changed in it.
	[switch] $Wide,

	# With -Changed: print the selection with every name and stop. Needs no editor and no lock.
	[switch] $List,

	# Used by the script itself for the second run, after scripts changed during the first.
	[switch] $Again
)

$ErrorActionPreference = 'Stop'
. ( Join-Path $PSScriptRoot 'Harness.ps1' )

$all = @( 'circuit', 'blueprint', 'stack', 'align', 'access', 'safeguard', 'sign', 'surface', 'integration' )
$selected = @( $all | Where-Object { -not $Only -or ( $Only -split ',' ) -contains $_ } )
if ( $Crowd64 ) {
	if ( $Only -or $Filter -or $Scale ) { throw "Use -Crowd64 alone for strict acceptance." }
	$selected = @( "integration" )
	$Filter = "BuildkitScaleCrowdTests"
}
if ( -not $Changed -and ( $Wide -or $List -or $PSBoundParameters.ContainsKey( 'Commit' ) ) ) { throw 'A commit, -Wide and -List go with -Changed.' }
if ( $Changed ) {
	if ( $Crowd64 ) { throw 'Use -Crowd64 alone for strict acceptance.' }
	. ( Join-Path $PSScriptRoot 'ChangedTests.ps1' )
	$found = Get-ChangedTests $BuildkitRoot $Commit $all -Wide:$Wide -Scale:$Scale
	Write-ChangedTests $found $Commit -All:$List
	$run = @( $found.Tests | Where-Object { $test = $_; $test.Why -and $selected -contains $test.Addon -and ( -not $Filter -or ( $Filter -split ',' | Where-Object { $test.Name.Contains( $_.Trim() ) } ) ) } )
	if ( $Only -or $Filter ) { Write-Host "-Only and -Filter leave $( $run.Count ) of them" }
	if ( $List ) { exit 0 }
	if ( -not $run.Count ) { Write-Host 'No test class covers what changed: nothing was run.'; exit 0 }
	$selected = @( $all | Where-Object { $run.Addon -contains $_ } )
	$Filter = @( $run | ForEach-Object { "=$( $_.Name )" } ) -join ','
}
$stages = [ordered]@{}
$clock = [Diagnostics.Stopwatch]::StartNew()
function Complete-Stage( [string] $Name ) { $stages[$Name] = $clock.Elapsed.TotalSeconds; $clock.Restart() }
$failed = 0
$passed = 0
$startedPlay = $false
$edited = @()

if ( $Changed ) {
	$slot = if ( $env:BUILDKIT_EDITOR ) { [int] $env:BUILDKIT_EDITOR } else { 1 }
	if ( -not ( Test-HarnessSlotOpen $slot ) -and ( $env:BUILDKIT_EDITOR -or -not ( Test-HarnessSlotOpen 2 ) ) ) {
		& ( Join-Path $PSScriptRoot 'Open-Play.ps1' ) -Editor $slot
		Complete-Stage 'open the editor'
	}
}
Wait-HarnessRoom

Enter-Harness "test:$( $selected -join ',' )" -AnyEditor
try {
	Wait-HarnessRoom
	Complete-Stage 'wait for a turn'
	Confirm-HarnessEditor
	Stop-HarnessLeftoverPlay
	$status = Invoke-HarnessTool 'editor_status' | ConvertFrom-Json
	if ( $status.IsPlaying ) { throw 'End manual play before running automated tests in the shared editor.' }
	if ( $status.SceneHasUnsavedChanges ) { throw 'Save the current scene before testing.' }
	if ( $status.IsCompiling -or -not $status.LastCompileSucceeded ) { throw 'Wait for the editor to finish compiling successfully.' }
	if ( -not $status.IsPlaying ) {
		# Broken scripts in a selected addon fail the run; others are only reported, so one chat's
		# unfinished file does not stop another's tests.
		foreach ( $problem in Update-HarnessScripts ) {
			$mine = $selected | Where-Object { $problem -match "(^|[ /])$_/" }
			if ( $mine ) { Write-Host "FAIL compile: $problem"; $failed++ } else { Write-Host "BROKEN elsewhere: $problem" }
		}
		Open-HarnessTestScene
		Complete-Stage 'compile'
		Invoke-HarnessTool 'play_start' | Out-Null
		$startedPlay = $true
		$cursor = Get-HarnessConsoleCursor
		Wait-HarnessPlay
		Complete-Stage 'start Play'
	}

	$report = Invoke-HarnessScript ( Join-Path $PSScriptRoot 'RunTests.cs' ) @{ TIMES = '1'; ROOT = $BuildkitRoot; ADDONS = ( $selected -join ',' ); FILTER = $Filter; SCALE = $( if ( $Crowd64 ) { "64" } elseif ( $Scale ) { '1' } else { '0' } ) }
	Complete-Stage 'tests'
	$edited = @( Get-HarnessChangedScripts )
	if ( $report.error -and -not $edited.Count ) { throw $report.error }

	if ( -not $edited.Count ) {
	# A test that throws the player about is put right for the next one, but never silently.
	foreach ( $line in $report.'player moved' ) { Write-Host "PLAYER MOVED $line" -ForegroundColor Yellow }
	foreach ( $addon in $selected ) {
		$results = $report.$addon
		if ( -not $results -or @( $results.PSObject.Properties ).Count -eq 0 ) {
			Write-Host "FAIL ${addon}: no tests found"
			$failed++
			continue
		}
		foreach ( $result in $results.PSObject.Properties ) {
			if ( $result.Value -eq 'pass' ) { Write-Host "PASS ${addon}: $($result.Name)"; $passed++ }
			else { Write-Host "FAIL ${addon}: $($result.Name): $( $result.Value -join ' | ' )"; $failed++ }
		}
	}

	# Warnings and errors logged during the run count as failures: fix them as they appear.
	# A test that drives a failure path on purpose may expect its log line: tools/ExpectedConsole/<addon>.txt
	# holds one regular expression per line (# starts a comment saying which test logs it and why).
	$expected = @( foreach ( $addon in $selected ) {
		$file = Join-Path $BuildkitRoot "tools/ExpectedConsole/$addon.txt"
		if ( Test-Path $file ) { Get-Content $file | Where-Object { $_ -and $_ -notmatch '^\s*#' } }
	} )
	# "SomeTests => expression" counts only when that test ran, and only for a line logged once.
	$tied = @( foreach ( $line in $expected | Where-Object { $_ -match '^\w+ => ' } ) {
		$test, $pattern = $line -split ' => ', 2
		if ( $selected | Where-Object { $report.$_.PSObject.Properties.Name -contains $test } ) { $pattern }
	} )
	$expected = @( $expected | Where-Object { $_ -notmatch '^\w+ => ' } )
	foreach ( $problem in Get-HarnessConsoleProblems $cursor ) {
		if ( $tied | Where-Object { $problem -match $_ } ) { Write-Host "EXPECTED console: $problem"; continue }
		if ( $expected | Where-Object { ( $problem -replace ' \(x\d+\)$', '' ) -match $_ } ) { Write-Host "EXPECTED console: $problem"; continue }
		Write-Host "FAIL console: $problem"; $failed++
	}
	}
}
finally {
	# Play may already have ended. Stopping it again would replace the run's own error with "Not playing".
	try { if ( $startedPlay -and ( Invoke-HarnessTool 'editor_status' | ConvertFrom-Json ).IsPlaying ) { Invoke-HarnessTool 'play_stop' | Out-Null } }
	finally { Exit-Harness }
}

if ( $edited.Count ) {
	Write-Host "NO RESULT: scripts changed during the run: $( $edited -join ', ' )"
	if ( $Again ) { Write-Host 'FAIL: they changed again in the second run. Run it once nobody is saving scripts.'; exit 1 }
	Write-Host 'Starting over once with the new code.'
	& $PSCommandPath @PSBoundParameters -Again
	exit $LASTEXITCODE
}

Complete-Stage 'read the console and stop'
$times = @( foreach ( $time in $report.'test times'.PSObject.Properties ) { [pscustomobject]@{ Name = $time.Name; All = $time.Value.all; Work = $time.Value.work; Frames = $time.Value.frames } } )
Write-Host 'SLOWEST tests (all = work + waiting for frames or the clock):'
foreach ( $time in $times | Sort-Object All -Descending | Select-Object -First 10 ) { Write-Host ( '  {0,7:0.00} s  work {1,6:0.00} s  {2,4} frames  {3}' -f ( $time.All / 1000 ), ( $time.Work / 1000 ), $time.Frames, $time.Name ) }
Write-Host ( 'TIME {0:0} s in all: {1}' -f ( $stages.Values | Measure-Object -Sum ).Sum, ( @( $stages.Keys | ForEach-Object { '{0} {1:0.0} s' -f $_, $stages[$_] } ) -join ', ' ) )
Write-Host "$passed passed, $failed failed"
if ( $failed -gt 0 ) { exit 1 }
exit 0
