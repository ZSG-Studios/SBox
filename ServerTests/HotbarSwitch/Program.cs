// U2-26: switching hotbars never equips. The layout edit moves only the active bar, and the equip calls sit only on
// the slot-use paths. The keys (Alt+1/2/3, rebinding) are UiHud's and HotbarKeys'.
using System.Reflection;
using System.Text.RegularExpressions;
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	// ---- The real edit, from every bar to every bar, on a full layout ----
	var full = DrnLayout.Decode( "1|0|" + string.Join( "|", Enumerable.Range( 0, DrnLayout.Size ).Select( i => $"w:item{i}" ) ) );
	Check( full != null, "a full layout decodes" );
	for ( var from = 0; from < DrnLayout.Bars; from++ )
	{
		var start = full.Edit( "select", from, 0, "", _ => false );
		for ( var to = 0; to < DrnLayout.Bars; to++ )
		{
			// Nothing is eligible here: a bar switch must not ask about, let alone use, any item.
			var next = start.Edit( "select", to, 0, "", _ => throw new Exception( "a bar switch asked about an item" ) );
			Check( next != null && next.Active == to
				&& Enumerable.Range( 0, DrnLayout.Size ).All( i => next[i] == full[i] ), $"bar {from + 1} to {to + 1} changes only the active bar" );
		}
	}

	// ---- Where an equip can happen ----
	var rp = typeof( Program ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First( a => a.Key == "Rp" ).Value;
	string Read( string path ) => File.ReadAllText( Path.Combine( rp, path ) );
	const string equip = @"\b(SwitchWeapon|DeployWeapon|SetToolMode|HostSetToolMode)\s*\(";

	// The body of a method: from its signature to the brace that closes it.
	string Body( string source, string signature )
	{
		var at = source.IndexOf( signature, StringComparison.Ordinal );
		if ( at < 0 ) throw new Exception( $"not found: {signature}" );
		var open = source.IndexOf( '{', at );
		for ( int i = open, depth = 0; i < source.Length; i++ )
		{
			if ( source[i] == '{' ) depth++;
			else if ( source[i] == '}' && --depth == 0 ) return source[open..(i + 1)];
		}
		throw new Exception( $"unclosed: {signature}" );
	}

	var hud = Read( "Client/Interface/HUD/DrnHudMount.Weapons.cs" );
	var request = Body( hud, "private bool TryRequestWeapon(" );
	Check( Regex.Matches( hud, equip ).Count == 1 && Regex.IsMatch( request, equip ), "the HUD equips in one place only" );
	// Only a slot and "previous weapon" ask for an equip.
	Check( Regex.Matches( hud, @"\bTryRequestWeapon\s*\(" ).Count == 3
		&& Body( hud, "private void Choose(" ).Contains( "TryRequestWeapon(" )
		&& Body( hud, "private void SelectPreviousWeapon(" ).Contains( "TryRequestWeapon(" ), "only a slot or the previous-item key asks to equip" );
	var pick = Body( hud, "private void PickBar(" );
	Check( pick.Contains( "\"select\"" ) && !pick.Contains( "Choose(" ) && !pick.Contains( "Weapon(" ), "a clicked bar marker only selects the bar" );
	var shortcut = Body( hud, "private void ReadShortcut(" );
	var chords = Body( shortcut, "for(int b=0;b<DrnLayout.Bars;b++)" );
	Check( chords.Contains( "Send(\"select\",b)" ) && chords.Contains( "return;" ) && !chords.Contains( "Choose(" ), "a bar chord selects and stops there" );
	// A new active bar arriving from the host only redraws.
	Check( Regex.Matches( hud, @"displayedBar != DrnLoadout\.Layout\.Active \)\s*RevealBar\(\);" ).Count == 1, "a changed active bar only reveals the hotbar" );
	Check( !Regex.IsMatch( Read( "Modules/Loadouts/Client/DrnLoadout.cs" ), equip ), "receiving a layout equips nothing" );
	Check( !Regex.IsMatch( Read( "Client/Interface/Loadouts/DrnInventoryPage.razor" ) + Read( "Client/Interface/Loadouts/DrnInventoryPage.razor.cs" ), equip ),
		"the Inventory page's bar tabs equip nothing" );

	// The host: equipping belongs to "use"; "select" goes on to the plain layout edit.
	foreach ( var path in new[] { "Modules/Loadouts/Server/GameManager.Loadouts.Server.cs", "Core/Shared/GameManager.DevSession.cs" } )
	{
		var host = Read( path );
		var use = Regex.Match( host, @"if\s*\(\s*operation\s*==\s*""use""\s*\)\s*\{" );
		Check( use.Success, $"{path} has its use branch" );
		var branch = Body( host.Substring( use.Index ), "if" );
		Check( Regex.Matches( branch, equip ).Count == Regex.Matches( host, equip ).Count && Regex.Matches( branch, equip ).Count > 0,
			$"{path} equips only for a used slot" );
	}

	Console.WriteLine( $"HotbarSwitch: {checks} checks passed" );
} );
