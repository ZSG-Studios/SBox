# Walks every component class of the other addons, so a new one can't make a copy refuse or lose things unseen.
# A Circuit part must be in Blueprint's table (or be door hardware, which a copy takes off). Every other class
# starting with "Circuit" is a helper, which BlueprintTrim takes off by itself. No other addon's component may
# declare CircuitFormat, which a paste would read as a part. Runs offline: scripts can't list types.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path ( Join-Path $PSScriptRoot '../..' )

$base = @{}
$body = @{}
foreach ( $addon in 'circuit', 'sign', 'surface', 'access', 'safeguard' ) {
	foreach ( $file in Get-ChildItem -Recurse -Filter *.csx ( Join-Path $root "$addon/Assets" ) ) {
		$text = Get-Content -Raw -LiteralPath $file.FullName
		foreach ( $m in [regex]::Matches( $text, '(?m)^[ \t]*(?:(?:public|internal|sealed|abstract|partial)\s+)+class\s+(\w+)\s*(?::\s*([\w.]+))?' ) ) {
			$name = $m.Groups[1].Value
			if ( $m.Groups[2].Value ) { $base[$name] = $m.Groups[2].Value }
			$next = [regex]::Match( $text.Substring( $m.Index + $m.Length ), '(?m)^(?:public|internal|sealed|abstract|partial)\b.*\bclass\b' )
			$body[$name] = $text.Substring( $m.Index, $(if ( $next.Success ) { $m.Length + $next.Index } else { $text.Length - $m.Index }) )
		}
	}
}

function Test-Derives( $name, $from ) {
	for ( $i = 0; $i -lt 16 -and $base.ContainsKey( $name ); $i++ ) {
		$name = $base[$name]
		if ( $name -eq $from ) { return $true }
	}
	return $false
}

$format = Get-Content -Raw -LiteralPath ( Join-Path $root 'blueprint/Assets/blueprint/Server/BlueprintCircuitFormat.server.csx' )
$listed = [regex]::Matches( $format, '\["[a-z0-9_.]+"\]\s*=\s*"(\w+)"' ) | ForEach-Object { $_.Groups[1].Value }
$parents = $base.Values | Sort-Object -Unique

$parts = @()
$helpers = @()
$failures = @()
foreach ( $name in $base.Keys | Sort-Object ) {
	$component = ( Test-Derives $name 'Component' ) -or ( Test-Derives $name 'CircuitComponent' )
	if ( -not $component ) { continue }
	if ( Test-Derives $name 'CircuitComponent' ) {
		$parts += $name
		if ( $name -notin $listed -and $name -ne 'CircuitDoorDevice' -and $name -notin $parents ) {
			$failures += "Circuit part $name is not in Blueprint's table: a copy would leave its object out."
		}
		continue
	}
	$helpers += $name
	if ( $name -ne 'CircuitComponent' -and -not $name.StartsWith( 'Circuit' ) -and $body[$name] -match '\bCircuitFormat\b' ) {
		$failures += "$name declares CircuitFormat: a paste would refuse it."
	}
}

if ( $parts.Count -lt 100 -or $helpers.Count -lt 10 ) { $failures += "Only $($parts.Count) parts and $($helpers.Count) other components found: the walk is broken." }
"Parts: $($parts.Count). Other components: $($helpers.Count)."
$helpers -join ', '
if ( $failures ) { $failures; exit 1 }
'PASS'
