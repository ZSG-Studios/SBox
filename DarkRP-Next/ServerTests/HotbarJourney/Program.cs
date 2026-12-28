// U5-29: three different bars, Alt+1/2/3 between them, slot 0, the wheel both ways, and typing in chat.
using DarkRPNext;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	Connection.Local = new Connection { SteamId = new SteamIdValue { Value = 76561198000000005 } };
	var scene = Game.ActiveScene = new Scene();
	var bag = new PlayerInventory();
	BaseCombatWeapon Give( BaseCombatWeapon weapon, string name )
	{
		weapon.Key = "w:" + name;
		weapon.Inventory = bag;
		bag.Weapons.Add( weapon );
		return weapon;
	}
	var phys = Give( new(), "physgun" );
	var tool = Give( new Toolgun(), "toolgun" );
	var pistol = Give( new(), "pistol" );
	var rifle = Give( new(), "rifle" );
	var bat = Give( new(), "bat" );
	var hands = Give( new(), "hands" );
	bag.ActiveWeapon = phys;
	var hotbar = new Hotbar { Scene = scene, inventory = bag };

	// Three layouts, each with two usable shortcuts, a tenth slot and empty slots between them.
	var layouts = new[]
	{
		new Dictionary<int, string> { [0] = phys.Key, [2] = tool.Key, [9] = hands.Key },
		new Dictionary<int, string> { [0] = pistol.Key, [3] = rifle.Key, [9] = "i:apple" },
		new Dictionary<int, string> { [1] = bat.Key, [4] = phys.Key, [9] = pistol.Key },
	};
	for ( var bar = 0; bar < 3; bar++ )
		foreach ( var (slot, key) in layouts[bar] )
			DrnLoadout.Send( "assign", bar * 10 + slot, 0, key );

	void Frame( params string[] keys )
	{
		Input.Held.Clear();
		Input.Fresh.Clear();
		foreach ( var key in keys ) { Input.Held.Add( key ); Input.Fresh.Add( key ); }
		hotbar.Frame();
	}
	// The keys as the player has them: digits from Input.config, the wheel on SlotPrev and SlotNext.
	string Digit( int slot ) => Input.GetButtonOrigin( DrnLayout.Key( slot ) );
	var next = Input.GetButtonOrigin( "SlotNext" );
	var previous = Input.GetButtonOrigin( "SlotPrev" );
	Check( Digit( 9 ) == "0", "slot ten is on the 0 key" );
	Check( next != "" && previous != "" && next != previous, "the wheel has a key each way" );

	void Switch( int bar )
	{
		var (held, switches, uses) = (bag.ActiveWeapon, bag.Switches, DrnLoadout.Used.Count);
		Frame( "ALT", (bar + 1).ToString() );
		Check( DrnLoadout.Layout.Active == bar, $"Alt+{bar + 1} shows bar {bar + 1}" );
		Check( bag.ActiveWeapon == held && bag.Switches == switches && DrnLoadout.Used.Count == uses, $"switching to bar {bar + 1} equips and uses nothing" );
		for ( var slot = 0; slot < 10; slot++ )
			Check( DrnLoadout.Layout[bar * 10 + slot] == (layouts[bar].TryGetValue( slot, out var key ) ? key : ""), $"bar {bar + 1} slot {slot + 1} is its own layout" );
	}

	foreach ( var bar in new[] { 1, 2, 0 } )
	{
		// A toolgun in the hands keeps Alt for construction, so the journey switches with another item out.
		bag.ActiveWeapon = hands;
		Switch( bar );
		foreach ( var (slot, key) in layouts[bar].OrderBy( p => p.Key ) )
		{
			bag.ActiveWeapon = null;
			var uses = DrnLoadout.Used.Count;
			Frame( Digit( slot ) );
			if ( key.StartsWith( "i:" ) ) Check( DrnLoadout.Used.Count == uses + 1 && DrnLoadout.Used[^1] == $"{bar * 10 + slot} {key}", $"bar {bar + 1} key {Digit( slot )} uses {key}" );
			else Check( bag.ActiveWeapon?.Key == key, $"bar {bar + 1} key {Digit( slot )} equips {key}" );
		}

		// An empty slot does nothing.
		var empty = Enumerable.Range( 0, 10 ).First( slot => !layouts[bar].ContainsKey( slot ) );
		bag.ActiveWeapon = hands;
		var before = (bag.Switches, DrnLoadout.Used.Count);
		Frame( Digit( empty ) );
		Check( (bag.Switches, DrnLoadout.Used.Count) == before && bag.ActiveWeapon == hands, $"bar {bar + 1} empty slot {empty + 1} does nothing" );

		// The wheel: every weapon on this bar once in slot order, wrapping, over the gaps and the item; back the same way.
		var round = layouts[bar].OrderBy( p => p.Key ).Where( p => p.Value.StartsWith( "w:" ) ).Select( p => p.Value ).ToArray();
		bag.ActiveWeapon = null;
		foreach ( var expected in round.Append( round[0] ) )
		{
			Frame( next );
			Check( bag.ActiveWeapon.Key == expected, $"bar {bar + 1} wheel forward reaches {expected}" );
		}
		foreach ( var expected in round.Reverse() )
		{
			Frame( previous );
			Check( bag.ActiveWeapon.Key == expected, $"bar {bar + 1} wheel back reaches {expected}" );
		}
	}

	// Alt with a digit that is no bar never falls through to the slot under that digit.
	Switch( 0 );
	bag.ActiveWeapon = pistol; // not on bar 1, whose tenth slot is filled
	foreach ( var digit in new[] { "4", "5", "6", "7", "8", "9", "0" } )
	{
		Frame( "ALT", digit );
		Check( bag.ActiveWeapon == pistol && DrnLoadout.Layout.Active == 0, $"Alt+{digit} equips nothing" );
	}

	// Slot 0 on the first bar, then chat: every key of the journey, with a text field focused, about to focus, or the chat key.
	Switch( 0 );
	foreach ( var (name, open) in new (string, Action)[]
	{
		("chat focused", () => InputFocus.Current = new TextEntry()),
		("chat about to focus", () => InputFocus.Next = new TextEntry()),
		("an input that already took the keys", () => Input.Suppressed = true),
	} )
	{
		bag.ActiveWeapon = pistol;
		open();
		var state = (DrnLoadout.Layout.Encode(), bag.Switches, DrnLoadout.Used.Count);
		var presses = Enumerable.Range( 0, 10 ).Select( slot => new[] { Digit( slot ) } )
			.Concat( Enumerable.Range( 1, 3 ).Select( n => new[] { "ALT", n.ToString() } ) )
			.Append( new[] { next } ).Append( new[] { previous } );
		foreach ( var press in presses )
		{
			Frame( press );
			Check( (DrnLoadout.Layout.Encode(), bag.Switches, DrnLoadout.Used.Count) == state && bag.ActiveWeapon == pistol,
				$"{name}: {string.Join( "+", press )} leaves the bar and the weapon alone" );
		}
		InputFocus.Current = InputFocus.Next = null;
		Input.Suppressed = false;
	}
	bag.ActiveWeapon = pistol;
	Frame( Input.GetButtonOrigin( "Chat" ), Digit( 0 ) );
	Check( bag.ActiveWeapon == pistol, "the frame chat opens takes no slot" );
	Frame( Digit( 0 ) );
	Check( bag.ActiveWeapon == phys, "with chat closed the same key works again" );

	// Held buttons keep the wheel and digits for what is in the hands (physgun distance, a shot being fired).
	foreach ( var action in new[] { "attack1", "attack2", "use" } )
	{
		bag.ActiveWeapon = phys;
		Input.Held.Clear();
		Input.Fresh.Clear();
		Input.Held.Add( Input.GetButtonOrigin( action ) );
		Input.Held.Add( next );
		Input.Fresh.Add( next );
		hotbar.Frame();
		Check( bag.ActiveWeapon == phys, $"while {action} is held the wheel changes nothing" );
	}

	bag.ActiveWeapon = tool;
	Frame( "ALT", "2" );
	Check( DrnLoadout.Layout.Active == 0, "with the toolgun out Alt belongs to construction: bars switch by clicking their markers" );

	Console.WriteLine( $"HotbarJourney passed {checks} checks" );
} );
