using System.Reflection;
using System.Text.RegularExpressions;

// U1-24: "Avoid independent copies of inventory, balance, permissions or equipment data that can drift apart."
return GuardedRunner.Run( () =>
{
	var passed = 0;
	var failed = new List<string>();
	void Check( bool ok, string what )
	{
		if ( ok ) passed++;
		else { failed.Add( what ); Console.Error.WriteLine( "FAIL " + what ); }
	}

	var rp = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single( x => x.Key == "Rp" ).Value;
	var screens = Directory.EnumerateFiles( rp, "*.*", SearchOption.AllDirectories ).Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) )
		.Select( f => (Path: Path.GetRelativePath( rp, f ).Replace( '\\', '/' ), Full: f) )
		.Where( f => f.Path.StartsWith( "Client/" ) || Regex.IsMatch( f.Path, "^Modules/[^/]+/Client/" ) )
		// The loadout mirror is the shared inventory source itself.
		.Where( f => f.Path != "Modules/Loadouts/Client/DrnLoadout.cs" )
		.ToDictionary( f => f.Path, f => File.ReadAllText( f.Full ).Replace( "\r\n", "\n" ) );
	Check( screens.Count > 150, $"the screens' sources were read ({screens.Count})" );

	// ------------------------------------------------------------------ 1. every field that copies shared state
	const string State = @"DrnLayout|PlayerInventory|DrnPartyState|DrnPartyView|DrnStaffAccess|DrnMoneySnapshot|\(long\?? Cash, long\?? Bank\)";
	var declaration = new Regex( @"^(?:\t|    )(?:private|internal|public|protected)(?: readonly| static)* "
		+ $@"(?:(?:{State})\??(?:\[\])? (?<name>[a-z]\w*)(?=\s*(?:=[^>]|;|,))|long\?? (?<name>(?:cash|bank|wallet|balance|observedBank)\b(?:, \w+)*)\s*;)", RegexOptions.Multiline );
	var found = screens.SelectMany( s => declaration.Matches( s.Value ).Select( m => $"{Path.GetFileName( s.Key )}: {m.Groups["name"].Value}" ) )
		.OrderBy( x => x, StringComparer.Ordinal ).ToList();

	// Each copy and the code that stops it drifting from its source.
	var copies = new (string Field, string Guard)[]
	{
		("DrnAtmScreen.razor.cs: cash, bank, spentToday", "nextBalanceRead = now + 0.25;"),
		("DrnAtmScreen.razor.cs: observedBank", "GameManager.BankBalancesChanged += ReadBalances;"),
		("DrnBuilderWheelTools.razor: inventory", "ReferenceEquals( inventory, bag )"),
		("DrnHudMount.Weapons.cs: inventory", "!ReferenceEquals( inventory, current )"),
		("DrnInventoryPage.razor.cs: blockedLayout", "ReferenceEquals( blockedLayout, DrnLoadout.Layout )"),
		("DrnInventoryPage.razor.cs: editorLayout", "ReferenceEquals( current, editorLayout )"),
		("DrnPartyCard.razor: party", "party = current;"),
		("DrnStaffAdminAccess.cs: current", "sinceRead < 30"),
		("DrnStaffAdminPage.razor.cs: access", "seenAccess != DrnStaffAdminAccess.Revision"),
		("DrnToolAssignment.cs: layout", "generation == DrnLoadout.Generation"),
		("DrnWeaponBar.razor: bag", "!ReferenceEquals( bag, DrnLoadout.Inventory )"),
		("DrnWeaponBar.razor: layout", "!ReferenceEquals( DrnLoadout.Layout, layout )"),
	};
	var expected = copies.Select( c => c.Field ).OrderBy( x => x, StringComparer.Ordinal ).ToList();
	foreach ( var extra in found.Except( expected ) ) Check( false, $"a new copy of shared state, show how it stays current: {extra}" );
	foreach ( var gone in expected.Except( found ) ) Check( false, $"listed copy not found, update the list: {gone}" );
	foreach ( var (field, guard) in copies )
	{
		var file = field[..field.IndexOf( ':' )];
		Check( screens.Any( s => Path.GetFileName( s.Key ) == file && s.Value.Contains( guard ) ), $"{field} is no longer kept current by: {guard}" );
	}

	// ------------------------------------------------------------------ 2. balances: one source, and pages rebuild on it
	var readers = screens.Where( s => s.Value.Contains( "GameManager.LocalBankBalances" ) ).Select( s => Path.GetFileName( s.Key ) )
		.OrderBy( x => x, StringComparer.Ordinal ).ToList();
	var passThrough = new[] { "DrnDonateCard.razor.cs", "DrnPaymentsPage.razor.cs", "DrnShopPage.razor.cs", "DrnStoreScreen.razor.cs", "DrnTreatmentScreen.razor.cs" };
	Check( readers.SequenceEqual( passThrough.Concat( new[] { "DrnAtmScreen.razor.cs", "DrnMoneySnapshot.cs", "DrnPlayerHud.Economy.cs" } ).OrderBy( x => x, StringComparer.Ordinal ) ),
		"screens reading the bank balances: " + string.Join( ", ", readers ) );
	string Text( string file ) => screens.Single( s => Path.GetFileName( s.Key ) == file ).Value;
	string Hash( string file )
	{
		var text = Text( file );
		var from = text.IndexOf( "int BuildHash()", StringComparison.Ordinal );
		if ( from < 0 ) return "";
		var rest = text[from..];
		var end = Regex.Match( rest, @"\n\t\}|;\n\n" );
		return end.Success ? rest[..end.Index] : rest;
	}
	foreach ( var file in passThrough )
	{
		Check( Text( file ).Contains( "Balances => GameManager.LocalBankBalances;" ), $"{file} reads the live pair each time" );
		Check( Regex.IsMatch( Hash( file ), @"\bBalances\b" ), $"{file} rebuilds when the balances change" );
	}
	Check( Regex.IsMatch( Hash( "DrnAtmScreen.razor.cs" ), @"hash\.Add\( cash \);\s*hash\.Add\( bank \);" ), "the ATM rebuilds when its balances change" );
	var home = Text( "DrnHomePage.razor" );
	Check( Text( "DrnHomePage.razor.cs" ).Contains( "DrnMoneySnapshot.Read( economy.Wallet ).Home" ) && home.Contains( "info.Cash, info.Bank" ), "Home reads the shared money snapshot and rebuilds on it" );

	// ------------------------------------------------------------------ 3. the ATM's own copy follows the source
	var atm = new Atm();
	(long, long) Read( long? cash, long? bank )
	{
		GameManager.LocalBankBalances = (cash, bank);
		atm.Refresh();
		return (atm.cash, atm.bank);
	}
	Check( Read( 100, 800 ) == (100, 800), "ATM: takes the live balances" );
	Check( Read( 60, 840 ) == (60, 840), "ATM: a change elsewhere reaches the open screen" );
	Check( Read( null, null ) == (60, 840), "ATM: keeps the last balances while none are known" );
	// A transaction reply is newer than the push that has not arrived: it stays, then the push agrees.
	Read( 60, 840 );
	atm.bank = 900;
	Check( Read( 60, 840 ) == (60, 900), "ATM: an old push does not undo a transaction result" );
	Check( Read( 60, 900 ) == (60, 900) && Read( 60, 700 ) == (60, 700), "ATM: the next push is followed again" );
	atm.cash = 1;
	Check( Read( 60, 700 ) == (60, 700), "ATM: cash always returns to the source" );

	Console.WriteLine( $"SharedState: {passed} passed, {failed.Count} failed" );
	if ( failed.Count > 0 ) throw new Exception( $"{failed.Count} failed" );
} );

internal static class GameManager
{
	internal static (long? Cash, long? Bank) LocalBankBalances;
}
internal sealed partial class Atm
{
	internal long cash, bank;
	private long? observedBank;
	internal void Refresh() => ReadBalances();
}
