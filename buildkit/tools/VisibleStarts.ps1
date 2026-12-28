# Finds PowerShell code that would put an s&box editor or game on the user's screen, or that looks for its window there.
# Automated tests are never shown, so both start through Start-HarnessWindow (Harness.ps1), on a desktop of their own.
# Reads the parsed code, not its text: a comment or a process name in a filter is fine. A path put together from
# variables is followed through the assignments of the same file.
# Dot-source it, then Find-VisibleStarts <files>. Gives File, Line and Text for each.
function Find-VisibleStarts( [string[]] $Files ) {
	foreach ( $file in $Files ) {
		$ast = [Management.Automation.Language.Parser]::ParseFile( $file, [ref]$null, [ref]$null )
		foreach ( $hit in Find-VisibleStartsIn $ast ) { [pscustomobject]@{ File = $file; Line = $hit.Extent.StartLineNumber; Text = ( $hit.Extent.Text -split "`n" )[0].Trim() } }
	}
}

function Find-VisibleStartsIn( $Ast ) {
	$set = @{}
	foreach ( $one in $Ast.FindAll( { $args[0] -is [Management.Automation.Language.AssignmentStatementAst] }, $true ) ) {
		$name = ( $one.Left.Extent.Text -replace '^\[[^\]]+\]\s*' ).TrimStart( '$' ) -replace '^(script|global|local):'
		$set[$name] = "$( $set[$name] )`n$( $one.Right.Extent.Text )"
	}
	foreach ( $one in $Ast.FindAll( { $args[0] -is [Management.Automation.Language.CommandAst] -or $args[0] -is [Management.Automation.Language.MemberExpressionAst] -or $args[0] -is [Management.Automation.Language.StringConstantExpressionAst] }, $true ) ) {
		if ( $one -is [Management.Automation.Language.StringConstantExpressionAst] ) {
			# The editor's own tool, which opens a second game beside it.
			if ( $one.Value -eq ( 'network_spawn' + '_instance' ) ) { $one }
			continue
		}
		if ( $one -is [Management.Automation.Language.MemberExpressionAst] ) {
			# Both only know the user's desktop. TestWindow.ps1 finds the window on ours.
			if ( "$( $one.Member.Value )" -in 'MainWindowHandle', 'CloseMainWindow' ) { $one; continue }
			if ( "$( $one.Expression.Extent.Text )" -notmatch '^\[(System\.)?(Diagnostics\.)?Process(StartInfo)?\]$' -or "$( $one.Member.Value )" -notin 'Start', 'new' ) { continue }
			$started = $one
		}
		else {
			$name = $one.GetCommandName()
			$starts = $name -in 'Start-Process', 'saps', 'start', 'Invoke-Item', 'ii', 'cmd', 'cmd.exe' -or ( $name -eq 'New-Object' -and $one.Extent.Text -match 'ProcessStartInfo' )
			# Called by its path: only the first word is the program.
			$started = if ( $starts ) { $one } elseif ( $one.InvocationOperator -ne 'Unknown' -or $name -match 'sbox' ) { $one.CommandElements[0] } else { continue }
		}
		$text = $started.Extent.Text
		$seen = @{}
		for ( $deep = 0; $deep -lt 4; $deep++ ) {
			$more = foreach ( $used in [regex]::Matches( $text, '\$\{?(?:(?:script|global|local):)?(\w+)' ) ) { $name = $used.Groups[1].Value; if ( $set.ContainsKey( $name ) -and -not $seen[$name] ) { $seen[$name] = $true; $set[$name] } }
			if ( -not $more ) { break }
			$text += "`n" + ( $more -join "`n" )
		}
		if ( $text -match '(?i)(?<![\w-])sbox(-dev|-launcher|-server)?(\.exe\b|["'']?\s*$)|steam://(run|launch)' ) { $one }
	}
}

# Controls: each planted line must be found, and no other.
function Test-VisibleStarts {
	$bad = @(
		'Start-Process "$engine\sbox-dev.exe" -ArgumentList "-project x"'
		'$exe = Join-Path $engine "sbox.exe"; Start-Process -FilePath $exe'
		'$dir = "D:\sbox"; $exe = "sbox-dev.exe"; $path = Join-Path $dir $exe; saps $path'
		'& ( Join-Path $engine "sbox.exe" ) -joinlocal'
		'[Diagnostics.Process]::Start( "$engine\sbox.exe" )'
		'$info = New-Object Diagnostics.ProcessStartInfo "$engine\sbox-dev.exe"'
		'Start-Process "steam://run/590830"'
		'$h = ( Get-Process -Id $game ).MainWindowHandle'
		'$null = $process.CloseMainWindow()'
		'Invoke-HarnessTool "network_spawn_instance"'
	)
	$good = @(
		'Start-HarnessWindow ( Join-Path $engine "sbox.exe" ) "-joinlocal"'
		'# Start-Process sbox-dev.exe'
		'$cli = Join-Path $engine "bin\managed\sbox-cli.exe"; & $cli --connect 1'
		'Get-CimInstance Win32_Process -Filter "Name = ''sbox-dev.exe''"'
		'Start-Process powershell -NoNewWindow'
		'$run = "Sandbox.Test.Engine.exe"; Start-Process $run -NoNewWindow'
	)
	foreach ( $line in $bad + $good ) {
		$hits = @( Find-VisibleStartsIn ( [Management.Automation.Language.Parser]::ParseInput( $line, [ref]$null, [ref]$null ) ) ).Count
		if ( ( $hits -gt 0 ) -ne ( $line -in $bad ) ) { $line }
	}
}
