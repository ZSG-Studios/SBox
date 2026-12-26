# Finds the script text that PowerShell files send to the engine, for tools/Check-Steam.ps1: every call that ends in
# Invoke-Script or Game.Scripting.Run, with the pieces it is put together from. Nothing is run; it follows the files' own
# syntax. Text for Invoke-Code is editor C#, not a script, so only the scripts inside it count.
# Dot-source it, then Get-ScriptSnippets <root> <files>. Gives File, Line and Text, or Why when it can't be read.
function Get-ScriptSnippets( [string] $Root, [string[]] $Files ) {
	$functions = @{}
	$trees = [ordered]@{}
	$shared = 'tools/Workshop/Pictures.ps1', 'tools/Joint/Guest.ps1', 'tools/Joint/Hands.ps1' | ForEach-Object { Join-Path $Root $_ }
	foreach ( $file in @( $shared ) + @( $Files ) | ForEach-Object { [IO.Path]::GetFullPath( $_ ) } | Select-Object -Unique ) {
		$tokens = $null; $errors = $null
		$tree = [Management.Automation.Language.Parser]::ParseFile( $file, [ref] $tokens, [ref] $errors )
		$own = @{}
		foreach ( $f in $tree.FindAll( { param( $n ) $n -is [Management.Automation.Language.FunctionDefinitionAst] }, $true ) ) { $own[$f.Name] = $f }
		foreach ( $name in $own.Keys ) { if ( -not $functions.ContainsKey( $name ) ) { $functions[$name] = $own[$name] } }
		$texts = @{}
		foreach ( $a in $tree.FindAll( { param( $n ) $n -is [Management.Automation.Language.AssignmentStatementAst] -and $n.Left -is [Management.Automation.Language.VariableExpressionAst] }, $true ) ) {
			$name = $a.Left.VariablePath.UserPath -replace '^script:'
			if ( -not $texts.ContainsKey( $name ) ) { $texts[$name] = $a.Right }
		}
		$trees[$file] = @{ Tree = $tree; Functions = $own; Texts = $texts }
	}

	# The text an expression gives, or nothing. A value only known when it runs becomes __UNKNOWN__.
	function Read-Text( $Ast, $Given, $Texts, [int] $Depth = 0 ) {
		if ( $null -eq $Ast -or $Depth -gt 12 ) { return $null }
		switch ( $Ast.GetType().Name ) {
			'StringConstantExpressionAst' { return $Ast.Value }
			'ExpandableStringExpressionAst' {
				$text = $Ast.Value
				foreach ( $inner in @( $Ast.NestedExpressions ) | Sort-Object { $_.Extent.Text.Length } -Descending ) {
					$value = Read-Text $inner $Given $Texts ( $Depth + 1 )
					if ( $null -eq $value ) { $value = '__UNKNOWN__' }
					$text = $text.Replace( $inner.Extent.Text, $value )
				}
				return $text
			}
			'VariableExpressionAst' {
				$name = $Ast.VariablePath.UserPath -replace '^script:'
				if ( $name -eq 'BuildkitRoot' ) { return $Root }
				if ( $Given.ContainsKey( $name ) ) { return $Given[$name] }
				if ( $Texts.ContainsKey( $name ) ) { return Read-Text $Texts[$name] $Given $Texts ( $Depth + 1 ) }
				# One file may use what another set for the whole run.
				if ( $Ast.VariablePath.IsScript ) { foreach ( $other in $trees.Values ) { if ( $other.Texts.ContainsKey( $name ) ) { return Read-Text $other.Texts[$name] $Given $other.Texts ( $Depth + 1 ) } } }
				return $null
			}
			'CommandExpressionAst' { return Read-Text $Ast.Expression $Given $Texts ( $Depth + 1 ) }
			'ParenExpressionAst' { return Read-Text $Ast.Pipeline $Given $Texts ( $Depth + 1 ) }
			'PipelineAst' { if ( $Ast.PipelineElements.Count -eq 1 ) { return Read-Text $Ast.PipelineElements[0] $Given $Texts ( $Depth + 1 ) }; return $null }
			'BinaryExpressionAst' {
				if ( $Ast.Operator -ne 'Plus' ) { return $null }
				$left = Read-Text $Ast.Left $Given $Texts ( $Depth + 1 )
				$right = Read-Text $Ast.Right $Given $Texts ( $Depth + 1 )
				if ( $null -eq $left -and $null -eq $right ) { return $null }
				if ( $null -eq $left ) { $left = '__UNKNOWN__' }
				if ( $null -eq $right ) { $right = '__UNKNOWN__' }
				return $left + $right
			}
			'InvokeMemberExpressionAst' {
				if ( $Ast.Member.Value -eq 'ReadAllText' ) {
					$path = Read-Text $Ast.Arguments[0] $Given $Texts ( $Depth + 1 )
					if ( $path -and ( Test-Path -LiteralPath $path ) ) { return [IO.File]::ReadAllText( $path ) }
					return $null
				}
				if ( $Ast.Member.Value -eq 'Substring' -and $Ast.Arguments.Count -eq 1 -and $Ast.Arguments[0] -is [Management.Automation.Language.InvokeMemberExpressionAst] -and $Ast.Arguments[0].Member.Value -eq 'IndexOf' ) {
					$text = Read-Text $Ast.Expression $Given $Texts ( $Depth + 1 )
					$from = Read-Text $Ast.Arguments[0].Arguments[0] $Given $Texts ( $Depth + 1 )
					if ( $text -and $from -and $text.Contains( $from ) ) { return $text.Substring( $text.IndexOf( $from ) ) }
					return $null
				}
				if ( $Ast.Member.Value -ne 'Replace' ) { return $null }
				$text = Read-Text $Ast.Expression $Given $Texts ( $Depth + 1 )
				$from = Read-Text $Ast.Arguments[0] $Given $Texts ( $Depth + 1 )
				$to = Read-Text $Ast.Arguments[1] $Given $Texts ( $Depth + 1 )
				if ( $null -eq $text -or -not $from ) { return $text }
				if ( $null -eq $to ) { $to = '__UNKNOWN__' }
				return $text.Replace( $from, $to )
			}
		}
		return $null
	}

	# What each parameter of a function is given in a call.
	function Read-Call( $Call, $Function, $Given, $Texts ) {
		$parameters = @( if ( $Function.Parameters ) { $Function.Parameters } elseif ( $Function.Body.ParamBlock ) { $Function.Body.ParamBlock.Parameters } )
		$values = @{}
		$at = 0
		for ( $i = 1; $i -lt $Call.CommandElements.Count; $i++ ) {
			$element = $Call.CommandElements[$i]
			if ( $element -is [Management.Automation.Language.CommandParameterAst] ) {
				$named = $parameters | Where-Object { $_.Name.VariablePath.UserPath -like "$( $element.ParameterName )*" } | Select-Object -First 1
				$value = $element.Argument
				if ( -not $value -and $named -and $named.StaticType -ne [switch] ) { $i++; $value = $Call.CommandElements[$i] }
				if ( $named ) { $values[$named.Name.VariablePath.UserPath] = Read-Text $value $Given $Texts }
			}
			elseif ( $at -lt $parameters.Count ) { $values[$parameters[$at].Name.VariablePath.UserPath] = Read-Text $element $Given $Texts; $at++ }
		}
		return $values
	}

	$isCall = { param( $n ) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() }
	# Follows a call into the function it names, until the text reaches the engine.
	function Follow( $Call, $Given, $Own, $Texts, [int] $Depth ) {
		$name = $Call.GetCommandName()
		$function = if ( $Own.ContainsKey( $name ) ) { $Own[$name] } else { $functions[$name] }
		if ( -not $function -or $Depth -gt 5 ) { return }
		$values = Read-Call $Call $function $Given $Texts
		if ( $name -in 'Invoke-Script', 'Invoke-Code' ) {
			$body = @( $values.Keys | Where-Object { $_ -in 'Body', 'Code' } | ForEach-Object { $values[$_] } )[0]
			return [pscustomobject] @{ Kind = $name; Text = $body }
		}
		$parameters = @( $values.Keys )
		foreach ( $inner in $function.Body.FindAll( $isCall, $true ) ) {
			# Only what passes one of its own parameters on: the rest is found where it stands.
			$uses = $inner.FindAll( { param( $n ) $n -is [Management.Automation.Language.VariableExpressionAst] }, $true ) | Where-Object { $_.VariablePath.UserPath -in $parameters }
			if ( $uses -and @( $uses | Where-Object { $null -ne $values[$_.VariablePath.UserPath] } ).Count ) { Follow $inner $values $Own $Texts ( $Depth + 1 ) }
		}
	}

	foreach ( $file in $trees.Keys ) {
		$one = $trees[$file]
		$seen = [Collections.Generic.HashSet[string]]::new()
		foreach ( $call in $one.Tree.FindAll( $isCall, $true ) ) {
			foreach ( $sent in @( Follow $call @{} $one.Functions $one.Texts 0 ) ) {
				if ( $null -eq $sent -or ( $null -ne $sent.Text -and -not $seen.Add( $sent.Kind + $sent.Text ) ) ) { continue }
				$found = [pscustomobject] @{ File = $file; Line = $call.Extent.StartLineNumber; Kind = $sent.Kind; Text = $sent.Text; Why = $null }
				if ( $null -eq $sent.Text ) {
					# A wrapper hands its own parameter on. Its callers give the text.
					$holder = $call.Parent
					while ( $holder -and $holder -isnot [Management.Automation.Language.FunctionDefinitionAst] ) { $holder = $holder.Parent }
					$passed = if ( $holder ) { @( if ( $holder.Parameters ) { $holder.Parameters } elseif ( $holder.Body.ParamBlock ) { $holder.Body.ParamBlock.Parameters } ) | ForEach-Object { '$' + $_.Name.VariablePath.UserPath } }
					if ( @( $passed | Where-Object { $call.Extent.Text -match [regex]::Escape( $_ ) + '\b' } ).Count ) { continue }
					$found.Why = $call.Extent.Text.Split( "`n" )[0].Trim()
				}
				$found
			}
		}
	}
}

# Writes the scripts of tools/Joint for tools/SteamCheck/ScriptUses.cs, one a file, and says which can't be read.
function Export-ScriptSnippets( [string] $Root, [string] $Folder ) {
	$number = 0
	foreach ( $one in Get-ScriptSnippets $Root ( Get-ChildItem -LiteralPath ( Join-Path $Root 'tools/Joint' ) -Filter *.ps1 ).FullName ) {
		$name = $one.File.Substring( $Root.TrimEnd( '\', '/' ).Length + 1 ).Replace( '\', '/' )
		if ( $one.Why ) { "note: $name($( $one.Line )): not read, its text is only known when it runs: $( $one.Why )"; continue }
		[IO.File]::WriteAllText( ( Join-Path $Folder ( '{0:d4}.txt' -f $number++ ) ), "$( $one.Kind )|$( $one.File )|$( $one.Line )|$name`n$( $one.Text )" )
	}
}
