# Finds the script text that PowerShell files send to the engine, for tools/Check-Steam.ps1: every call that ends in
# Invoke-Script or Game.Scripting.Run, with the pieces it is put together from. Nothing is run; it follows the files' own
# syntax. Text for Invoke-Code is editor C#, not a script, so only the scripts inside it count. A call in a foreach over a
# table is read once for each row, and the values a call gives for __NAME__ are put in.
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

	# What an expression stands for in the file: a table, a list, or the expression itself.
	function Read-Shape( $Ast, $Given, $Texts, [int] $Depth = 0 ) {
		if ( $Ast -isnot [Management.Automation.Language.Ast] -or $Depth -gt 12 ) { return $null }
		switch ( $Ast.GetType().Name ) {
			'VariableExpressionAst' {
				$name = $Ast.VariablePath.UserPath -replace '^script:'
				if ( $Given.ContainsKey( $name ) ) { return Read-Shape $Given[$name] $Given $Texts ( $Depth + 1 ) }
				if ( $Texts.ContainsKey( $name ) ) { return Read-Shape $Texts[$name] $Given $Texts ( $Depth + 1 ) }
				return $null
			}
			'CommandExpressionAst' { return Read-Shape $Ast.Expression $Given $Texts ( $Depth + 1 ) }
			'ParenExpressionAst' { return Read-Shape $Ast.Pipeline $Given $Texts ( $Depth + 1 ) }
			'PipelineAst' { if ( $Ast.PipelineElements.Count -eq 1 ) { return Read-Shape $Ast.PipelineElements[0] $Given $Texts ( $Depth + 1 ) }; return $null }
			'MemberExpressionAst' {
				$table = Read-Shape $Ast.Expression $Given $Texts ( $Depth + 1 )
				if ( $table -is [Management.Automation.Language.HashtableAst] ) {
					foreach ( $pair in $table.KeyValuePairs ) { if ( $pair.Item1.Value -eq $Ast.Member.Value ) { return Read-Shape $pair.Item2 $Given $Texts ( $Depth + 1 ) } }
				}
				return $null
			}
			'IndexExpressionAst' {
				$list = @( Read-Rows $Ast.Target $Given $Texts ( $Depth + 1 ) )
				if ( $Ast.Index -is [Management.Automation.Language.ConstantExpressionAst] -and $Ast.Index.Value -is [int] -and $Ast.Index.Value -ge 0 -and $Ast.Index.Value -lt $list.Count ) { return Read-Shape $list[$Ast.Index.Value] $Given $Texts ( $Depth + 1 ) }
				return $null
			}
		}
		return $Ast
	}

	# The items of a list written in the file.
	function Read-Rows( $Ast, $Given, $Texts, [int] $Depth = 0 ) {
		$list = Read-Shape $Ast $Given $Texts ( $Depth + 1 )
		if ( $list -is [Management.Automation.Language.ArrayLiteralAst] ) { return $list.Elements }
		if ( $list -isnot [Management.Automation.Language.ArrayExpressionAst] ) { return }
		foreach ( $statement in $list.SubExpression.Statements ) {
			$one = Read-Shape $statement $Given $Texts ( $Depth + 1 )
			if ( $one -is [Management.Automation.Language.ArrayLiteralAst] ) { $one.Elements } elseif ( $one ) { $one }
		}
	}

	# The values the loops around a call give it: one set for each row, or the given ones when no row can be read.
	function Read-Loops( $Call, $Given, $Texts ) {
		$loops = [Collections.Generic.List[object]]::new()
		for ( $at = $Call.Parent; $at -and $at -isnot [Management.Automation.Language.FunctionDefinitionAst]; $at = $at.Parent ) {
			if ( $at -is [Management.Automation.Language.ForEachStatementAst] ) { $loops.Insert( 0, $at ) }
		}
		$sets = @( , $Given )
		foreach ( $loop in $loops ) {
			$name = $loop.Variable.VariablePath.UserPath
			if ( -not $Call.FindAll( { param( $n ) $n -is [Management.Automation.Language.VariableExpressionAst] -and $n.VariablePath.UserPath -eq $name }, $true ) ) { continue }
			$next = @( foreach ( $set in $sets ) {
				$rows = @( Read-Rows $loop.Condition $set $Texts )
				if ( -not $rows.Count ) { $set; continue }
				foreach ( $row in $rows ) { $more = $set.Clone(); $more[$name] = $row; $more }
			} )
			$sets = $next
		}
		return $sets
	}

	# The text an expression gives, or nothing. A value only known when it runs becomes __UNKNOWN__.
	function Read-Text( $Ast, $Given, $Texts, [int] $Depth = 0 ) {
		if ( $null -eq $Ast -or $Depth -gt 20 ) { return $null }
		if ( $Ast -is [string] ) { return $Ast }
		switch ( $Ast.GetType().Name ) {
			'StringConstantExpressionAst' { return $Ast.Value }
			'ConstantExpressionAst' { return [string]::Format( [Globalization.CultureInfo]::InvariantCulture, '{0}', $Ast.Value ) }
			{ $_ -in 'MemberExpressionAst', 'IndexExpressionAst' } { return Read-Text ( Read-Shape $Ast $Given $Texts ( $Depth + 1 ) ) $Given $Texts ( $Depth + 1 ) }
			'SubExpressionAst' { if ( $Ast.SubExpression.Statements.Count -eq 1 ) { return Read-Text $Ast.SubExpression.Statements[0] $Given $Texts ( $Depth + 1 ) }; return $null }
			'CommandAst' {
				# A function that is one expression, such as the text for one tool.
				$name = $Ast.GetCommandName()
				if ( -not $name -or -not $functions.ContainsKey( $name ) ) { return $null }
				$function = $functions[$name]
				$block = $function.Body.EndBlock
				if ( $function.Body.BeginBlock -or $function.Body.ProcessBlock -or -not $block -or $block.Statements.Count -ne 1 -or $block.Statements[0] -isnot [Management.Automation.Language.PipelineAst] ) { return $null }
				return Read-Text $block.Statements[0] ( Read-Call $Ast $function $Given $Texts ) $Texts ( $Depth + 1 )
			}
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
				if ( $name -in 'true', 'false' ) { return $name.Substring( 0, 1 ).ToUpperInvariant() + $name.Substring( 1 ).ToLowerInvariant() }
				if ( $Given.ContainsKey( $name ) ) { return Read-Text $Given[$name] $Given $Texts ( $Depth + 1 ) }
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
				if ( $Ast.Member.Value -in 'ToLower', 'ToLowerInvariant' ) {
					$text = Read-Text $Ast.Expression $Given $Texts ( $Depth + 1 )
					# What is not known keeps its name.
					if ( $null -eq $text -or $text -cmatch '__[A-Z]' ) { return $text }
					return $text.ToLowerInvariant()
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
		$tables = @()
		$at = 0
		for ( $i = 1; $i -lt $Call.CommandElements.Count; $i++ ) {
			$element = $Call.CommandElements[$i]
			if ( $element -is [Management.Automation.Language.CommandParameterAst] ) {
				$named = $parameters | Where-Object { $_.Name.VariablePath.UserPath -like "$( $element.ParameterName )*" } | Select-Object -First 1
				$value = $element.Argument
				if ( -not $value -and $named -and $named.StaticType -ne [switch] ) { $i++; $value = $Call.CommandElements[$i] }
				if ( $named ) { $values[$named.Name.VariablePath.UserPath] = Read-Text $value $Given $Texts }
			}
			else {
				$value = $element
				if ( $at -lt $parameters.Count ) { $values[$parameters[$at].Name.VariablePath.UserPath] = Read-Text $element $Given $Texts; $at++ }
			}
			$table = Read-Shape $value $Given $Texts
			if ( $table -is [Management.Automation.Language.HashtableAst] ) { $tables += $table }
		}
		# Such a function puts the values of a table it is given in place of each __NAME__.
		if ( $tables -and ( $Function.Name -eq 'Invoke-Code' -or $Function.Extent.Text.Contains( '__${key}__' ) ) ) {
			foreach ( $pair in $tables.KeyValuePairs ) {
				$put = Read-Text $pair.Item2 $Given $Texts
				if ( $null -eq $put ) { continue }
				foreach ( $name in @( $values.Keys ) ) { if ( $values[$name] -is [string] ) { $values[$name] = $values[$name].Replace( "__$( $pair.Item1.Value )__", $put ) } }
			}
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
			if ( $uses -and @( $uses | Where-Object { $null -ne $values[$_.VariablePath.UserPath] } ).Count ) {
				foreach ( $set in Read-Loops $inner $values $Texts ) { Follow $inner $set $Own $Texts ( $Depth + 1 ) }
			}
		}
	}

	foreach ( $file in $trees.Keys ) {
		$one = $trees[$file]
		$seen = [Collections.Generic.HashSet[string]]::new()
		foreach ( $call in $one.Tree.FindAll( $isCall, $true ) ) {
			foreach ( $sent in @( foreach ( $set in Read-Loops $call @{} $one.Texts ) { Follow $call $set $one.Functions $one.Texts 0 } ) ) {
				if ( $null -eq $sent -or ( $null -ne $sent.Text -and -not $seen.Add( $sent.Kind + $sent.Text ) ) ) { continue }
				$found = [pscustomobject] @{ File = $file; Line = $call.Extent.StartLineNumber; Kind = $sent.Kind; Text = $sent.Text; Why = $null }
				# A name left where a statement or a type stands hides what is written there.
				if ( $null -eq $sent.Text -or $sent.Text -cmatch '(?m)(?:^|[;{}"])\s*__[A-Z][A-Z0-9_]*?__\s*(?:;|return\b|$)|\b(?:as|is|new) __[A-Z]|<__[A-Z]' ) {
					# A wrapper hands its own parameter on. Its callers give the text.
					$holder = $call.Parent
					while ( $holder -and $holder -isnot [Management.Automation.Language.FunctionDefinitionAst] ) { $holder = $holder.Parent }
					$passed = if ( $holder ) { @( if ( $holder.Parameters ) { $holder.Parameters } elseif ( $holder.Body.ParamBlock ) { $holder.Body.ParamBlock.Parameters } ) | ForEach-Object { '$' + $_.Name.VariablePath.UserPath } }
					if ( @( $passed | Where-Object { $call.Extent.Text -match [regex]::Escape( $_ ) + '\b' } ).Count ) { if ( $null -eq $sent.Text ) { continue }; $found; continue }
					$found.Why = $call.Extent.Text.Split( "`n" )[0].Trim()
				}
				$found
			}
		}
	}
}

# A control: a script put together from a table's rows must be read as it is sent, and one that can't be must be told.
function Test-ScriptSnippets( [string] $Root ) {
	$file = Join-Path ( [IO.Path]::GetTempPath() ) "buildkit-snippets-$( [guid]::NewGuid().ToString( 'N' ) ).ps1"
	[IO.File]::WriteAllText( $file, @'
$plantedHeld = '(held as __TYPE__)'
$plantedUse = 'Game.Scripting.Run<string>( "__SETUP__ return \"\";" );'
function Get-Planted( [string] $Name ) { "take $Name;" }
$plantedTries = @(
	@{ Name = 'One'; Setup = "var t = $( $plantedHeld.Replace( '__TYPE__', 'AlignTool' ) ); t.Mode = 1;" }
	@{ Name = 'Two'; Setup = ( Get-Planted 'two' ) }
)
foreach ( $try in $plantedTries ) { Invoke-Code 1 $plantedUse @{ SETUP = $try.Setup } }
Invoke-Code 1 $plantedUse @{ SETUP = ( Get-Date ) }
'@ )
	try { $read = @( Get-ScriptSnippets $Root $file | Where-Object { $_.File -eq $file } ) }
	finally { Remove-Item -LiteralPath $file }
	$texts = @( $read | Where-Object { -not $_.Why } | ForEach-Object { $_.Text } )
	foreach ( $want in 'var t = (held as AlignTool); t.Mode = 1; return', 'take two; return' ) {
		if ( -not @( $texts | Where-Object { $_.Contains( $want ) } ).Count ) { throw "blind: a script made from a table's row is not read: $want" }
	}
	if ( @( $read | Where-Object { $_.Why } ).Count -ne 1 ) { throw 'blind: a script with a part that is not known is not told' }
}

# Writes the scripts of tools/Joint for tools/SteamCheck/ScriptUses.cs, one a file, and says which can't be read.
function Export-ScriptSnippets( [string] $Root, [string] $Folder ) {
	Test-ScriptSnippets $Root
	$number = 0
	foreach ( $one in Get-ScriptSnippets $Root ( Get-ChildItem -LiteralPath ( Join-Path $Root 'tools/Joint' ) -Filter *.ps1 ).FullName ) {
		$name = $one.File.Substring( $Root.TrimEnd( '\', '/' ).Length + 1 ).Replace( '\', '/' )
		if ( $one.Why ) {
			$note = "note: $name($( $one.Line )): not read$( if ( $null -ne $one.Text ) { ' in full' } ), its text is only known when it runs: $( $one.Why )"
			if ( $note -ne $last ) { $note }
			$last = $note
			if ( $null -eq $one.Text ) { continue }
		}
		[IO.File]::WriteAllText( ( Join-Path $Folder ( '{0:d4}.txt' -f $number++ ) ), "$( $one.Kind )|$( $one.File )|$( $one.Line )|$name`n$( $one.Text )" )
	}
}
