# Which test classes cover what differs from a commit, read from the code each time: nothing here is a kept list.
# Used by tools/Test.ps1 -Changed. Uncommitted and new files count as changed. Needs git only, no editor.
#
# A test class is picked when
#   - its own file changed, or it names a type of a changed test helper;
#   - it names a changed class AND something that changed in it. A private member is followed to the public ones that
#     use it, inside its class. A class that is new or gone needs no member. A subclass counts as its base class;
#   - it is called after a changed class (CircuitTab -> CircuitTab...Tests);
#   - it names a changed asset, or a changed phrase of a .lang file.
# A changed shared/*.tmpl counts through its stamped copy in every addon that has one. A change in play/ picks everything.
# What only names a changed class, or is reached through another class, is left out and printed; -Wide takes the former in.

# The scanning is C#: in PowerShell alone it takes minutes. Windows PowerShell compiles C# 5.
if ( -not ( 'BuildkitTests.Script' -as [type] ) ) {
	Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace BuildkitTests
{
	// A type (Name is empty) or a member of one, with its first and last line.
	public class Member { public string Type, Name; public bool Open, Engine; public int From, To; }

	public static class Script
	{
		static readonly Regex TypeLine = new Regex( @"^(?:[a-z]+\s+)*(class|struct|interface|enum|record)\s+(?:struct\s+)?([A-Za-z_]\w*)", RegexOptions.Compiled );
		static readonly Regex Lead = new Regex( @"^\t?(//|\[|#)", RegexOptions.Compiled );
		static readonly Regex MemberLine = new Regex( @"^\t[^\s{}/\[#)]", RegexOptions.Compiled );
		static readonly Regex Generic = new Regex( @"<[^<>]*>", RegexOptions.Compiled );
		static readonly Regex Tuple = new Regex( @"^((?:[a-z]+\s+)*)\([^()]*\)\??(\[\])?\s", RegexOptions.Compiled );
		static readonly Regex LastName = new Regex( @"([A-Za-z_]\w*)\s*(\[\s*\w*)?$", RegexOptions.Compiled );
		static readonly Regex Public = new Regex( @"\b(public|internal)\b", RegexOptions.Compiled );
		static readonly Regex Override = new Regex( @"\boverride\b", RegexOptions.Compiled );
		static readonly Regex Word = new Regex( @"\w+", RegexOptions.Compiled );

		// Relies on the repository's layout: types at the start of a line, members one tab in, the rest deeper.
		public static Member[] Members( string[] lines )
		{
			var found = new List<Member>();
			string type = null;
			var allOpen = false;
			var lead = -1;
			for ( var i = 0; i < lines.Length; i++ )
			{
				var line = lines[i];
				if ( Lead.IsMatch( line ) ) { if ( lead < 0 ) lead = i; continue; }
				Member one = null;
				var match = TypeLine.Match( line );
				if ( match.Success )
				{
					type = match.Groups[2].Value;
					allOpen = match.Groups[1].Value == "interface" || match.Groups[1].Value == "enum";
					one = new Member { Type = type, Name = "", Open = true };
				}
				else if ( type != null && MemberLine.IsMatch( line ) )
				{
					var head = line.Trim();
					for ( var next = Generic.Replace( head, "" ); next != head; next = Generic.Replace( head, "" ) ) head = next;
					head = Tuple.Replace( head, "$1tuple " );
					var end = head.IndexOfAny( new[] { '(', '=', '{', ';', ',' } );
					if ( end >= 0 ) head = head.Substring( 0, end );
					var name = LastName.Match( head );
					if ( name.Success )
					{
						var open = Public.IsMatch( head );
						one = new Member { Type = type, Name = name.Groups[1].Value, Open = allOpen || open, Engine = !open && Override.IsMatch( head ) };
					}
				}
				if ( one != null )
				{
					one.From = lead >= 0 ? lead : i;
					one.To = lines.Length - 1;
					if ( found.Count > 0 ) found[found.Count - 1].To = one.From - 1;
					found.Add( one );
				}
				lead = -1;
			}
			return found.ToArray();
		}

		public static HashSet<string> Words( string text )
		{
			var words = new HashSet<string>( StringComparer.Ordinal );
			foreach ( Match match in Word.Matches( text ) ) words.Add( match.Value );
			return words;
		}
	}
}
'@
}

function Get-ChangedTests( [string] $Root, [string] $Commit, [string[]] $Addons, [switch] $Wide, [switch] $Scale ) {
	# Windows PowerShell turns redirected native stderr into a terminating error under 'Stop'.
	$ErrorActionPreference = 'Continue'
	function Read-Git { $out = @( & git -C $Root -c core.quotepath=off -c core.safecrlf=false @args 2>$null ); if ( $LASTEXITCODE ) { throw "git $args failed." }; return $out }
	Read-Git rev-parse --verify --quiet "$Commit^{commit}" | Out-Null

	# --- what changed
	$status = @{}
	foreach ( $line in Read-Git diff --no-renames --name-status $Commit '--' ) { $kind, $file = $line -split "`t", 2; $status[$file] = $kind }
	foreach ( $file in Read-Git ls-files --others --exclude-standard ) { $status[$file] = 'A' }
	# Line endings alone are listed as a change, but have no hunk.
	$hunks = @{}; $file = $null; $old = $null
	foreach ( $line in Read-Git diff --no-renames --no-color -U0 $Commit '--' ) {
		if ( $line -cmatch '^--- (?:a/)?(.*)$' -and $null -eq $new ) { $old = $Matches[1].TrimEnd( "`t" ); $new = ''; continue }
		if ( $line -cmatch '^\+\+\+ (?:b/)?(.*)$' -and $new -eq '' ) {
			$new = $Matches[1].TrimEnd( "`t" ); $file = if ( $new -eq '/dev/null' ) { $old } else { $new }
			$hunks[$file] = [Collections.Generic.List[object]]::new(); continue
		}
		if ( $line.StartsWith( 'diff --git ' ) ) { $new = $null; $file = $null; continue }
		if ( $line.StartsWith( 'Binary files ' ) ) { foreach ( $name in $status.Keys ) { if ( $line.Contains( "/$name " ) ) { $hunks[$name] = [Collections.Generic.List[object]]::new() } }; continue }
		if ( -not $file ) { continue }
		if ( $line -match '^@@ -(\d+)(?:,\d+)? \+(\d+)' ) { $oldAt = [int] $Matches[1]; $newAt = [int] $Matches[2]; continue }
		if ( $line.StartsWith( '-' ) ) { $hunks[$file].Add( @{ Old = $true; At = $oldAt - 1; Text = $line.Substring( 1 ) } ); $oldAt++ }
		elseif ( $line.StartsWith( '+' ) ) { $hunks[$file].Add( @{ Old = $false; At = $newAt - 1; Text = $line.Substring( 1 ) } ); $newAt++ }
	}
	$changed = @( $status.Keys | Where-Object { $status[$_] -ne 'M' -or $hunks.ContainsKey( $_ ) } | Sort-Object )

	# --- the test classes, as RunTests.cs finds them, and the helpers beside them
	$tests = [Collections.Generic.List[object]]::new(); $helpers = @{}
	foreach ( $addon in $Addons ) {
		foreach ( $path in [IO.Directory]::GetFiles( ( Join-Path $Root "$addon/Tests" ), '*.csx', 'AllDirectories' ) ) {
			$name = [IO.Path]::GetFileNameWithoutExtension( $path ) -replace '\.server$', ''
			$file = $path.Substring( $Root.Length + 1 ).Replace( '\', '/' )
			if ( $name.EndsWith( 'Tests' ) ) { $tests.Add( [pscustomobject]@{ Addon = $addon; Name = $name; File = $file; Text = [IO.File]::ReadAllText( $path ); Words = $null; Why = $null; Near = $null } ) }
			else { $helpers[$file] = [BuildkitTests.Script]::Words( [IO.File]::ReadAllText( $path ) ) }
		}
	}
	foreach ( $test in $tests ) { $test.Words = [BuildkitTests.Script]::Words( $test.Text ) }
	# Subclasses, so a test that uses CircuitLamp counts as using CircuitComponent.
	$under = @{}
	foreach ( $folder in $Addons ) {
		$assets = Join-Path $Root "$folder/Assets"
		if ( -not ( Test-Path -LiteralPath $assets ) ) { continue }
		foreach ( $path in [IO.Directory]::GetFiles( $assets, '*.csx', 'AllDirectories' ) ) {
			foreach ( $match in [regex]::Matches( [IO.File]::ReadAllText( $path ), '(?m)^(?:[a-z]+\s+)*class\s+(\w+)(?:<[^>]*>)?\s*:\s*(\w+)' ) ) {
				$base = $match.Groups[2].Value
				if ( -not $under.ContainsKey( $base ) ) { $under[$base] = [Collections.Generic.List[string]]::new() }
				$under[$base].Add( $match.Groups[1].Value )
			}
		}
	}

	# --- what to look for: Type, Members ($null = any use of the type), and the words for assets
	$looks = [Collections.Generic.List[object]]::new(); $everything = @(); $noTests = [Collections.Generic.List[string]]::new()
	foreach ( $file in $changed ) {
		$folder = ( $file -split '/' )[0]
		if ( $folder -eq 'play' ) { $everything += $file; continue }
		# The stamped copies are files of their own and are looked at as such.
		if ( $folder -eq 'shared' ) { continue }
		if ( $folder -notin $Addons -or $file -notmatch '^[^/]+/(Assets|Tests)/' ) { $noTests.Add( $file ); continue }
		if ( $file -match '^[^/]+/Tests/' -and $file -notlike '*.csx' ) { $noTests.Add( $file ); continue }
		$own = $tests | Where-Object File -eq $file
		if ( $own ) { $own.Why = 'changed itself'; continue }
		$gone = $status[$file] -eq 'D'
		if ( $file -like '*.csx' ) {
			$now = if ( $gone ) { @( Read-Git show "${Commit}:$file" ) } else { [IO.File]::ReadAllLines( ( Join-Path $Root $file ) ) }
			$members = [BuildkitTests.Script]::Members( $now )
			if ( $status[$file] -ne 'M' -or $file -match '/Tests/' ) {
				foreach ( $type in $members | Where-Object Name -eq '' ) { $looks.Add( @{ File = $file; Type = $type.Type; Members = $null; Hidden = @() } ) }
				continue
			}
			$before = $null; $hit = @{}
			foreach ( $edit in $hunks[$file] ) {
				if ( $edit.Text -match '^\s*(//.*)?$' ) { continue }
				if ( $edit.Old -and -not $before ) { $before = [BuildkitTests.Script]::Members( @( Read-Git show "${Commit}:$file" ) ) }
				foreach ( $one in $( if ( $edit.Old ) { $before } else { $members } ) ) {
					if ( $edit.At -lt $one.From -or $edit.At -gt $one.To ) { continue }
					if ( -not $hit.ContainsKey( $one.Type ) ) { $hit[$one.Type] = @{} }
					$hit[$one.Type][$one.Name] = $one
				}
			}
			foreach ( $type in $hit.Keys ) {
				# New, gone, or declared differently (a new base or interface): every use of it counts.
				if ( $hit[$type].ContainsKey( '' ) -or -not ( $members | Where-Object { $_.Type -eq $type } ) -or ( $before -and -not ( $before | Where-Object { $_.Type -eq $type } ) ) ) {
					$looks.Add( @{ File = $file; Type = $type; Members = $null; Hidden = @() } ); continue
				}
				# From what changed to the public members a test can name. What only the engine calls has no such name.
				$names = @{}; $hidden = @(); $seen = @{}; $next = [Collections.Generic.Queue[object]]::new()
				foreach ( $one in $hit[$type].Values ) { $next.Enqueue( $one ) }
				while ( $next.Count ) {
					$one = $next.Dequeue()
					if ( $seen.ContainsKey( $one.Name ) ) { continue }
					$seen[$one.Name] = $true
					if ( $one.Open ) { $names[$one.Name] = $true; continue }
					$users = @( $members | Where-Object { $_.Type -eq $type -and $_.Name -and $_.Name -ne $one.Name -and [BuildkitTests.Script]::Words( ( $now[$_.From..$_.To] -join "`n" ) ).Contains( $one.Name ) } )
					if ( $one.Engine -or -not $users.Count ) { $hidden += $one.Name }
					if ( -not $one.Engine ) { foreach ( $user in $users ) { $next.Enqueue( $user ) } }
				}
				$looks.Add( @{ File = $file; Type = $type; Members = @( $names.Keys | Sort-Object ); Hidden = @( $hidden | Sort-Object -Unique ) } )
			}
		}
		else {
			$words = @( [IO.Path]::GetFileName( $file ) )
			if ( $file -like '*.lang' ) {
				# A line may hold only one language of a phrase ("en": ...): the phrase is then the nearest key above it.
				$now = if ( $gone ) { @() } else { [IO.File]::ReadAllLines( ( Join-Path $Root $file ) ) }
				$before = @( if ( $hunks[$file] | Where-Object { $_.Old } ) { Read-Git show "${Commit}:$file" } )
				# Code names a phrase with the file's "@prefix" in front.
				$prefix = if ( ( @( $now ) + $before ) -join ' ' -match '"@prefix"\s*:\s*"([^"]+)"' ) { $Matches[1] + '.' } else { '' }
				$words = @( foreach ( $edit in $hunks[$file] ) {
					$lines = if ( $edit.Old ) { $before } else { $now }
					for ( $i = $edit.At; $i -ge 0 -and $i -lt $lines.Count; $i-- ) { if ( $lines[$i] -match '^\s*"([^"@]+)"\s*:\s*\{' ) { $prefix + $Matches[1]; break } }
				} ) | Sort-Object -Unique
			}
			$looks.Add( @{ File = $file; Words = @( $words ) } )
		}
	}

	# --- a helper that uses a changed helper counts as changed too
	$more = $true
	while ( $more ) {
		$more = $false
		foreach ( $file in $helpers.Keys ) {
			if ( $looks | Where-Object { $_.File -eq $file } ) { continue }
			$from = $looks | Where-Object { $_.File -match '/Tests/' -and $helpers[$file].Contains( $_.Type ) } | Select-Object -First 1
			if ( -not $from ) { continue }
			foreach ( $type in [BuildkitTests.Script]::Members( [IO.File]::ReadAllLines( ( Join-Path $Root $file ) ) ) | Where-Object Name -eq '' ) { $looks.Add( @{ File = $file; Type = $type.Type; Members = $null; Hidden = @() } ); $more = $true }
		}
	}

	# --- which tests
	$covered = @{}
	foreach ( $look in $looks ) {
		$family = @()
		if ( $look.Type ) {
			$queue = [Collections.Generic.Queue[string]]::new(); $queue.Enqueue( $look.Type )
			while ( $queue.Count ) { $type = $queue.Dequeue(); if ( $family -ccontains $type ) { continue }; $family += $type; if ( $under.ContainsKey( $type ) ) { foreach ( $sub in $under[$type] ) { $queue.Enqueue( $sub ) } } }
		}
		foreach ( $test in $tests ) {
			$why = $null
			if ( $look.Words ) {
				$word = $look.Words | Where-Object { $test.Text.IndexOf( $_, [StringComparison]::Ordinal ) -ge 0 -and $test.Text -cmatch ( '(?<![\w.])' + [regex]::Escape( $_ ) + '(?![\w.])' ) } | Select-Object -First 1
				if ( $word ) { $why = "names $word" }
			}
			elseif ( $test.Name.StartsWith( $look.Type, [StringComparison]::Ordinal ) -and $test.Name.Substring( $look.Type.Length ) -cmatch '^[A-Z]' ) { $why = "is called after $( $look.Type )" }
			else {
				$type = $null
				foreach ( $one in $family ) { if ( $test.Words.Contains( $one ) ) { $type = $one; break } }
				if ( -not $type ) { continue }
				if ( $null -eq $look.Members ) { $why = "uses $( $look.Type )$( if ( $look.File -match '/Tests/' ) { ', a changed test helper' } )" }
				else {
					$member = $look.Members | Where-Object { $test.Words.Contains( $_ ) } | Select-Object -First 1
					if ( $member ) { $why = "uses $( $look.Type ).$member" }
					elseif ( $type -ceq $look.Type ) {
						if ( $Wide ) { $why = "names $type" } elseif ( -not $test.Near ) { $test.Near = $look.Type }
					}
				}
			}
			if ( -not $why ) { continue }
			$covered[$look.File] = $true
			if ( -not $test.Why ) { $test.Why = $why }
		}
	}
	if ( $everything.Count ) { foreach ( $test in $tests ) { if ( -not $test.Why ) { $test.Why = "play/ changed: $( $everything[0] )" } } }
	# The scale benchmarks stay opt-in here too.
	$heavy = @( $tests | Where-Object { $_.Why -and -not $Scale -and $_.Name -like 'BuildkitScale*' } )
	foreach ( $test in $heavy ) { $test.Why = $null; $test.Near = $null }
	return [pscustomobject]@{
		Heavy = $heavy; Tests = $tests; Looks = $looks; Outside = $noTests
		Uncovered = @( $looks | Where-Object { -not $covered[$_.File] } | ForEach-Object { $_.File } | Sort-Object -Unique )
		Shared = @( $changed | Where-Object { $_ -like 'shared/*' } )
	}
}

function Write-ChangedTests( $Found, [string] $Commit, [switch] $All ) {
	$picked = @( $Found.Tests | Where-Object Why )
	Write-Host "CHANGED since ${Commit}: $( $picked.Count ) of $( $Found.Tests.Count ) test classes picked"
	foreach ( $file in $Found.Shared ) { Write-Host "SHARED $file, followed through the copy in each addon that has one" }
	foreach ( $group in $Found.Tests | Group-Object Addon ) {
		$in = @( $group.Group | Where-Object Why )
		$near = @( $group.Group | Where-Object { -not $_.Why -and $_.Near } )
		$rest = @( $group.Group | Where-Object { -not $_.Why -and -not $_.Near } )
		Write-Host "$( if ( $in.Count ) { 'PICKED' } else { 'LEFT OUT' } ) $( $group.Name ): $( $in.Count ) of $( $group.Count )"
		foreach ( $test in $in ) { Write-Host "  + $( $test.Name ): $( $test.Why )" }
		foreach ( $class in $near | Group-Object Near ) { Write-Host "  - names $( $class.Name ), but nothing that changed in it ($( $class.Count )): $( $class.Group.Name -join ', ' )" }
		if ( $rest.Count ) { Write-Host "  - names nothing that changed ($( $rest.Count ))$( if ( $All ) { ": $( $rest.Name -join ', ' )" } )" }
	}
	if ( $Found.Heavy ) { Write-Host "LEFT OUT without -Scale, though they use what changed: $( $Found.Heavy.Name -join ', ' )" }
	foreach ( $look in $Found.Looks | Where-Object { $_.Hidden } ) { Write-Host "NOT NAMEABLE $( $look.Type ): $( $look.Hidden -join ', ' ) changed: private or called by the engine, so no test can name it" }
	foreach ( $file in $Found.Uncovered ) { Write-Host "NO PLAY TEST names what changed in $file" }
	foreach ( $group in $Found.Outside | Group-Object { ( $_ -split '/' )[0] } ) { Write-Host "NOT FOR PLAY TESTS $( $group.Name ): $( $group.Count ) files$( if ( $All ) { ": $( $group.Group -join ', ' )" } )" }
}
