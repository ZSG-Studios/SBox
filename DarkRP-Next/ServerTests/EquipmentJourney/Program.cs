// U5-28: equip armor, take damage, change it, die, reconnect. The record matches, and nothing is copied or lost.
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}

	void Define( string id, string slot, string category, int armor, string weapon = "" ) => DrnItems.Defined[id] = new()
	{
		Id = id, Slot = slot, Category = category, ArmorPoints = armor, WeaponPrefab = weapon,
		Actions = slot.Length > 0 ? DrnItemActions.Equip | DrnItemActions.Hotbar : DrnItemActions.Discard,
		Resistances = DrnItemEffects.NoResistances,
	};
	Define( "qa.vest", "armor", DrnItemCategories.Armor, 50 );
	Define( "qa.plate", "armor", DrnItemCategories.Armor, 80 );
	Define( "qa.pistol", "", DrnItemCategories.Weapons, 0, "weapons/pistol.prefab" );

	const long account = 76561198000000007;
	var profile = new Profile { Account = account };
	profile.Inventory["qa.vest"] = 1;
	profile.Inventory["qa.plate"] = 1;
	profile.Inventory["qa.pistol"] = 1;
	var owned = new Dictionary<string, int>( profile.Inventory );

	var game = new GameManager();
	var (me, pawn) = game.Join( account, profile );

	DrnEquipmentState Saved() => DrnEquipmentState.Decode( DrnEquipmentStore.Records[account].Raw );
	// The saved record against what the player should have: which armor is on, and each tracked unit's condition.
	void Record( string worn, int? vest, int? plate, string when )
	{
		var state = Saved();
		Check( state.InSlot( "armor" )?.Product == worn, $"{when}: {worn ?? "nothing"} is worn" );
		foreach ( var (product, condition) in new[] { ("qa.vest", vest), ("qa.plate", plate) } )
		{
			var units = state.Units.Where( u => u.Product == product ).ToArray();
			Check( units.Length <= 1, $"{when}: {product} is not copied" );
			if ( condition is { } expected )
				Check( (units.Length == 1 ? units[0].Condition : DrnItems.Resolve( product, false ).ArmorPoints) == expected, $"{when}: {product} has condition {expected}" );
		}
		Check( state.Units.All( u => u.Product != "qa.pistol" ), $"{when}: the weapon takes no equipment slot" );
		Check( profile.Inventory.Count == owned.Count && owned.All( p => profile.Inventory.GetValueOrDefault( p.Key ) == p.Value ),
			$"{when}: the inventory still holds one of each, weapon included" );
	}

	// ---- Equip, and take damage ----
	Check( game.Send( me, "equip", product: "qa.vest" ) == "Equipped" && pawn.Armour == 50, "the vest goes on" );
	Record( "qa.vest", 50, 80, "after equipping" );
	Check( game.Send( me, "equip", product: "qa.vest" ) == "" || game.LastStatus == "Equipped", "equipping it again is harmless" );
	Record( "qa.vest", 50, 80, "after equipping twice" );
	pawn.Armour = 32;

	// ---- Change while damaged ----
	Check( game.Send( me, "equip", product: "qa.plate" ) == "Equipped" && pawn.Armour == 80, "the plate replaces the vest" );
	Record( "qa.plate", 32, 80, "after changing" );
	pawn.Armour = 65;

	// ---- Reconnect ----
	game.Leave( me );
	(me, pawn) = game.Join( account, profile );
	Check( pawn.Armour == 65, "the new pawn wears the plate at what was left" );
	Record( "qa.plate", 32, 65, "after reconnecting" );
	Check( game.Send( me, "equip", product: "qa.vest" ) == "Equipped" && pawn.Armour == 32, "the stored vest comes back worn" );
	Record( "qa.vest", 32, 65, "after changing back" );

	// ---- Death keeps the record, the next life wears it ----
	pawn.Armour = 10;
	game.Die( pawn );
	Record( "qa.vest", 10, 65, "after death" );
	pawn = game.Spawn( me );
	Check( pawn.Armour == 10, "respawning gives the same damaged vest, not a fresh one" );
	Record( "qa.vest", 10, 65, "after respawn" );

	// ---- Off, reconnect with nothing on, on again ----
	Check( game.Send( me, "unequip" ) == "Unequipped" && pawn.Armour == 0, "the vest comes off" );
	game.Leave( me );
	(me, pawn) = game.Join( account, profile );
	Check( pawn.Armour == 0, "reconnecting does not put it back on" );
	Record( null, 10, 65, "after reconnecting unequipped" );

	// ---- Leaving while storage fails: the damage is not forgiven, and nothing is duplicated ----
	Check( game.Send( me, "equip", product: "qa.plate" ) == "Equipped" && pawn.Armour == 65, "the plate goes on" );
	pawn.Armour = 40;
	DrnEquipmentStore.Fail = true;
	game.Leave( me );
	DrnEquipmentStore.Fail = false;
	(me, pawn) = game.Join( account, profile );
	Check( pawn.Armour == 40, "rejoining applies the loss the failed save held back" );
	game.Leave( me );
	(me, pawn) = game.Join( account, profile );
	Check( pawn.Armour == 40, "and it was saved" );
	Record( "qa.plate", 10, 40, "after the failed save and two reconnects" );

	Console.WriteLine( $"EquipmentJourney passed {checks} checks" );
} );
