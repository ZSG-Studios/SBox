using System.Text.RegularExpressions;
using DarkRPNext;

var checks = 0;
var failures = 0;
void Is( string expected, string actual, string what )
{
	checks++;
	if ( expected == actual ) return;
	failures++;
	Console.WriteLine( $"FAIL {what}: expected {expected}, got {actual}" );
}

foreach ( var (amount, text) in new (long, string)[]
{
	(0, "$0"), (1, "$1"), (950, "$950"), (999, "$999"), (1_000, "$1K"), (1_049, "$1K"), (1_099, "$1K"), (1_200, "$1.2K"),
	(1_299, "$1.2K"), (25_000, "$25K"), (25_500, "$25.5K"), (999_999, "$999.9K"), (1_000_000, "$1M"), (3_450_000, "$3.4M"),
	(999_999_999, "$999.9M"), (1_000_000_000, "$1B"), (2_500_000_000_000, "$2.5T"), (long.MaxValue, "$9,223,372T"),
	(-1, "-$1"), (-999, "-$999"), (-1_299, "-$1.2K"), (-3_450_000, "-$3.4M"), (long.MinValue, "-$9,223,372T"),
} )
	Is( text, DrnMoney.Text( amount ), $"Text {amount}" );

Is( "$1,299", DrnMoney.Exact( 1_299 ), "Exact" );
Is( "$950", DrnMoney.Exact( 950 ), "Exact small" );
Is( "-$9,223,372,036,854,775,808", DrnMoney.Exact( long.MinValue ), "Exact lowest" );
Is( "1.2K", DrnMoney.Number( 1_250 ), "Number" );
Is( "-40", DrnMoney.Number( -40 ), "Number negative" );
Is( "+$1.5K", DrnMoney.Change( 1_500 ), "Change gain" );
Is( "-$40", DrnMoney.Change( -40 ), "Change cost" );
Is( "$0", DrnMoney.Change( 0 ), "Change none" );

Is( "Cut $12.5K to the city", DrnMoney.InText( "Cut $12500 to the city" ), "InText" );
Is( "You get $12.5K.", DrnMoney.InText( "You get $12,500." ), "InText grouped, end of sentence" );
Is( "$1.2K → $950 per pay", DrnMoney.InText( "$1200 → $950 per pay" ), "InText twice" );
Is( "$1.2K already", DrnMoney.InText( "$1.2K already" ), "InText leaves short amounts" );
Is( "No money here, 12500.", DrnMoney.InText( "No money here, 12500." ), "InText needs a dollar sign" );
Is( null, DrnMoney.InText( null ), "InText null" );

// Never more than the player has.
var random = new Random( 7 );
for ( var i = 0; i < 20_000; i++ )
{
	var amount = random.NextInt64( 0, 5_000_000_000 );
	var text = DrnMoney.Number( amount );
	var scale = text[^1] switch { 'K' => 1_000m, 'M' => 1_000_000m, 'B' => 1_000_000_000m, _ => 1m };
	var shown = decimal.Parse( scale == 1m ? text : text[..^1], System.Globalization.CultureInfo.InvariantCulture ) * scale;
	checks++;
	if ( shown <= amount && amount - shown < Math.Max( 1m, scale / 10 ) ) continue;
	failures++;
	Console.WriteLine( $"FAIL {amount} shows as {text}" );
}

// No player text writes an amount itself: "${x}" in an interpolated string, or "{x} $". Logs and stored records stay exact.
var root = Path.Combine( AppContext.BaseDirectory, "rp" );
var sources = Directory.GetFiles( root, "*.*", SearchOption.AllDirectories )
	.Where( f => !Regex.IsMatch( f.Replace( '\\', '/' ), "/(Theme|Logging|ActivityLog)/|DrnMenuShell.Theme|ProfileJournal|BusinessBook|DrnMoney" ) )
	.ToList();
checks++;
if ( sources.Count < 200 ) { failures++; Console.WriteLine( $"FAIL only {sources.Count} sources scanned" ); }
foreach ( var file in sources )
{
	var number = 0;
	foreach ( var line in File.ReadLines( file ) )
	{
		number++;
		if ( !line.Contains( "$\"" ) || Regex.IsMatch( line, @"\bLog\.(Info|Warning|Error)|LogRoom|Audit|DrnAdminLog|[Bb]ook\.Log\(|Log\.Insert|var summary = \$""Tax" ) ) continue;
		checks++;
		if ( !Regex.IsMatch( line, @"\$\{(?!Money\b|note\})[A-Za-z_(]|(?<![$\{])\{[A-Za-z_][\w.]*\} \$(?![{@\d""])" ) ) continue;
		if ( line.Contains( "balance ${ledger" ) ) continue; // console diagnostics, continued from a Log line
		failures++;
		Console.WriteLine( $"FAIL raw amount {Path.GetRelativePath( root, file )}:{number} {line.Trim()}" );
	}
}

Console.WriteLine( failures == 0 ? $"Money passed {checks} checks" : $"Money FAILED {failures} of {checks}" );
return failures == 0 ? 0 : 1;
