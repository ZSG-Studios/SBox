using System.Text.RegularExpressions;

return GuardedRunner.Run( Checks );

void Checks()
{
	var count = 0;
	void Check( bool ok, string name ) { count++; if ( !ok ) throw new Exception( name ); }
	var rp = Path.Combine( AppContext.BaseDirectory, "rp" );
	string Source( string path ) => File.ReadAllText( Path.Combine( rp, path ) );

	// A host with one key in cell 0 and everything that key needs, ready to be used.
	Host Ready( string key )
	{
		RpConfig.Current = new();
		ShopStartup.Current = new();
		ShopStartup.Current.Approved.Add( "food.apple" );
		var host = new Host();
		host.bag.Gun = new Toolgun();
		host.bag.Rifle = new Weapon();
		host.profile.Inventory["food.apple"] = 1;
		host.layout = host.layout.Edit( "assign", 0, 0, key, _ => true );
		return host;
	}
	bool Untouched( Host h ) => h.Consumed.Count == 0 && h.Toggled.Count == 0 && h.bag.Switches == 0 && h.bag.Gun?.Mode is null;
	void Refused( Host h, string key, string why )
	{
		h.Press( "use", 0, key );
		Check( h.Sent is ["Shortcut unavailable"] && Untouched( h ), why );
	}

	const string weapon = "w:prefabs/rifle", tool = "t:Weld", food = "i:food.apple", gear = "g:gear.vest";
	foreach ( var key in new[] { weapon, tool, food, gear } )
	{
		var h = Ready( key ); h.OwnerCurrent = false; Refused( h, key, $"{key}: a dead, gone or replaced player uses nothing" );
		Refused( Ready( key ), key + "x", $"{key}: a key that is not in that cell uses nothing" );
		h = Ready( key ); h.Press( "use", DrnLayout.Width, key );
		Check( h.Sent is ["Shortcut unavailable"] && Untouched( h ), $"{key}: a cell on a bar that is not active uses nothing" );
	}

	// Weapons (and job items such as cuffs and batons, which are weapons): the host only confirms; the client switches.
	var w = Ready( weapon ); w.Press( "use", 0, weapon );
	Check( w.Sent is [""] && Untouched( w ), "weapon: the host consumes, equips and switches nothing itself" );
	w = Ready( weapon ); w.bag.Rifle = null; Refused( w, weapon, "weapon: one no longer carried is refused" );

	var t = Ready( tool ); t.Press( "use", 0, tool );
	Check( t.bag.Switches == 1 && t.bag.Gun.Mode == "weld" && t.Consumed.Count == 0, "tool: the carried toolgun is drawn and set" );
	t = Ready( tool ); t.bag.Gun = null; Refused( t, tool, "tool: no toolgun is granted by a shortcut" );
	t = Ready( tool ); RpConfig.Current.Off.Add( "Building" ); Refused( t, tool, "tool: refused while building is off" );
	t = Ready( "t:Remover" ); Refused( t, "t:Remover", "tool: a mode the host does not allow is refused" );
	t = Ready( tool ); t.bag.SwitchWorks = false; t.Press( "use", 0, tool );
	Check( t.bag.Gun.Mode is null, "tool: no mode is set when the toolgun could not be drawn" );

	var i = Ready( food ); i.Press( "use", 0, food );
	Check( i.Consumed is ["food.apple"] && i.Sent is ["Used"] && i.Toggled.Count == 0 && i.bag.Switches == 0, "food: one request to the validated consume path" );
	i = Ready( food ); i.profile.Inventory["food.apple"] = 0; Refused( i, food, "food: none left is refused" );
	i = Ready( food ); ShopStartup.Current.Approved.Clear(); Refused( i, food, "food: an item the server has not approved is refused" );
	i = Ready( food ); i.session.Needs = null; Refused( i, food, "food: refused before the player's needs are loaded" );
	i = Ready( food ); RpConfig.Current.Off.Add( "Inventory" ); Refused( i, food, "food: refused while inventory is off" );

	var g = Ready( gear ); g.Press( "use", 0, gear );
	Check( g.Toggled is ["gear.vest"] && g.Sent is ["Equipped"] && g.Consumed.Count == 0, "gear: one request to the validated equipment path" );
	g = Ready( gear ); g.GearEligible = false; Refused( g, gear, "gear: one the player may not wear is refused" );
	g = Ready( gear ); g.EquipmentOn = false; Refused( g, gear, "gear: refused while equipment is off" );

	// "Selecting an item requiring confirmation opens its existing review process": nothing assignable asks for one.
	Check( new[] { "w:a", "i:a", "t:a", "g:a" }.All( DrnLayout.ReferenceValid )
		&& Enumerable.Range( 'a', 26 ).Select( c => (char)c ).Count( c => DrnLayout.ReferenceValid( c + ":a" ) ) == 4, "exactly four kinds of shortcut exist" );
	var declared = new Regex( @"\b(bool|record)\b[^\r\n;=(]*\b\w*(RequiresConfirm|NeedsConfirm|ConfirmUse|ConfirmBefore|RequiresReview|NeedsReview|UseReview)\w*" );
	var asking = Directory.GetFiles( rp, "*.*", SearchOption.AllDirectories ).Where( f => declared.IsMatch( File.ReadAllText( f ) ) ).Select( Path.GetFileName ).ToList();
	Check( asking.Count == 0, "no item declares that using it needs confirmation; if one now does, its shortcut must open that review: " + string.Join( ",", asking ) );
	var press = Source( "Client/Interface/HUD/DrnHudMount.Weapons.cs" );
	Check( press.Contains( "!CanChoose()" ) && press.Contains( "DrnLoadout.Send( \"use\", slot, 0, key )" ) && press.Contains( "TryRequestWeapon( WeaponAt( column ) )" ),
		"the client sends a press only through the guarded chooser" );

	Console.WriteLine( $"ShortcutSafety passed {count} checks" );
}
