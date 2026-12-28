using DarkRPNext;

// Equipment module (Modules/Equipment). Pure state, definitions and wire format are exercised directly.
// The RPC handlers need the engine, so their validation order, stale-revision refusal and paging are
// pinned as ordered source contracts on GameManager.Equipment.Server.cs.
internal static class EquipmentChecks
{
	const string Vest = "city.vest", Vest2 = "city.vest2", Badge = "city.badge", Pistol = "city.pistol";
	static int Full( string p ) => p switch { Vest => 50, Vest2 => 80, _ => 0 };

	internal static void Run( Action<bool, string> check, Func<string, string> source )
	{
		int n = 0;
		Guid NewId() => new( ++n, 0, 0, new byte[8] );
		State( check, NewId );
		OneSlotPerUnit( check, NewId );
		TrackedNeverExceedsOwned( check );
		Definitions( check );
		RetiredWeaponSlots( check );
		Wire( check );
		Contracts( check, source( "GameManager.Equipment.Server" ), source( "GameManager.Equipment" ) );
		RetiredSlotContracts( check, source( "GameManager.Equipment.Server" ), source( "DrnItems.Server" ) );
		WearRecovery( check, source( "GameManager.Equipment.Server" ), source( "DrnEquipmentSystem.Server" ) );
		DropContracts( check, source( "GameManager.ItemDrops.Server" ) );
	}

	// D-13: dropping and picking up are host decisions, and each drop is credited at most once.
	static void DropContracts( Action<bool, string> check, string host )
	{
		host = host.ReplaceLineEndings( "\n" );
		string Body( string signature )
		{
			var at = host.IndexOf( signature, StringComparison.Ordinal );
			return at < 0 ? "" : host[at..host.IndexOf( "\n\t}", at, StringComparison.Ordinal )];
		}
		bool InOrder( string text, params string[] steps )
		{
			var from = 0;
			foreach ( var step in steps )
			{
				var at = text.IndexOf( step, from, StringComparison.Ordinal );
				if ( at < 0 ) return false;
				from = at + step.Length;
			}
			return true;
		}
		check( InOrder( Body( "private void HandleItemPickup(" ), "BeginItemDropRequest( caller", "pawn.WorldPosition.Distance( drop.WorldPosition ) <= ItemPickupReach",
				"drop.Taken = true;", "ItemReceipt( \"pickup\", 0, dropId )", "catch ( Exception )", "drop.GameObject.Destroy();", "if ( sequence <= 0 )", "drop.Taken = false;" ),
			"pickup: actor, reach, claim, then one credit keyed by the drop for anyone; an uncertain write removes the drop" );
		check( InOrder( Body( "private void HandleItemDrop(" ), "BeginItemDropRequest( caller", "DropRefusal( caller", "DropPoint( pawn )", "DrnItemDrop.Create(",
				"ItemReceipt( \"drop\", before.Account, request, i )", "removed++;", "SaveAndPublish( drop" ),
			"drop: validated, then only the units the journal debited are shown" );
		var refusal = Body( "private DrnItemDropRefusal DropRefusal(" );
		check( refusal.Contains( "heldUnits - EquippedUnits( caller, product ) < quantity" ) && refusal.Contains( "!settings.CanDiscardProduct( product )" )
			&& refusal.Contains( "ProtectedDiscards?.Contains( product )" ) && refusal.Contains( "mine >= ItemDropsPerPlayer || all >= ItemDropsServer" ),
			"drop refusals: equipped units, server-blocked and locked items, and the per-player and server caps" );
	}

	// U2-24: a loss storage never accepted must not be dropped, or the armor comes back better after a restart.
	static void WearRecovery( Action<bool, string> check, string host, string system )
	{
		host = host.ReplaceLineEndings( "\n" );
		check( host.Contains( "if ( TryStoreWear( account, pending.Floor ) ) disconnectedWear.Remove( account );\n\t\telse wearRetries.AddLast( node );" )
			&& !host.Contains( "AttemptsLeft" ), "a waiting loss is retried until storage takes it" );
		var shutdown = host[host.IndexOf( "internal void SaveWearOnShutdown()", StringComparison.Ordinal )..];
		shutdown = shutdown[..shutdown.IndexOf( "\n\t}", StringComparison.Ordinal )];
		check( shutdown.Contains( "SampleWear( session, session.EquipmentPawn, true );" ) && shutdown.Contains( "session.WearFloor is { Count: > 0 } floor" )
			&& shutdown.Contains( "foreach ( var (account, pending) in disconnectedWear )" ) && !shutdown.Contains( "CommitEquipment" )
			&& system.Contains( "served?.SaveWearOnShutdown();" ),
			"when the scene goes away, live and waiting losses get a last lower-only write" );
	}

	// User decision 180aac3: Primary, Secondary and Melee are gone. A profile saved before it still loads, and the
	// host's reconcile stores each unit sitting in a retired slot. Ownership is the profile stack, which the state
	// never changes, so each weapon is back in the grid exactly once: nothing lost, nothing copied, and a second
	// load is a no-op.
	static void RetiredWeaponSlots( Action<bool, string> check )
	{
		const string Knife = "city.knife", Rifle = "city.rifle";
		DrnItemDefinition Item( string p ) => p == Vest
			? new DrnItemDefinition { Id = Vest, Category = DrnItemCategories.Armor, Actions = DrnItemActions.Equip, Slot = "armor", ArmorPoints = 50 }
			: new DrnItemDefinition { Id = p, Category = DrnItemCategories.Weapons, WeaponPrefab = "weapons/x/x.prefab" };
		// The host's predicate (ReconcileChanged, pinned below): the definition still equips into this live slot.
		bool StillEquippable( DrnEquipmentState.Unit u ) => Item( u.Product ) is { CanEquip: true } d && d.Slot == u.Slot
			&& DrnEquipmentSlotDefinition.BuiltIn.Any( s => s.Id == u.Slot );
		Guid pistolUnit = new( 1, 0, 0, new byte[8] ), knifeUnit = new( 2, 0, 0, new byte[8] ), rifleUnit = new( 3, 0, 0, new byte[8] ), vestUnit = new( 4, 0, 0, new byte[8] );
		var old = DrnEquipmentState.Decode( $"E1\n{pistolUnit:N}|{Pistol}|0|primary\n{rifleUnit:N}|{Rifle}|0|secondary\n{knifeUnit:N}|{Knife}|0|melee\n{vestUnit:N}|{Vest}|30|armor" );
		check( old is { Units.Count: 4 }, "a profile saved with weapons in primary, secondary and melee still loads" );
		if ( old is null ) return;
		var owned = new Dictionary<string, int> { [Pistol] = 2, [Rifle] = 1, [Knife] = 1, [Vest] = 1 };
		var before = new Dictionary<string, int>( owned );
		var next = old.Reconcile( owned, StillEquippable, Full, out var removed );
		check( next is not null && next.Units.All( u => !DrnEquipmentSlotDefinition.Retired( u.Slot ) ),
			"after the first load no unit sits in a retired slot" );
		if ( next is null ) return;
		check( removed.Select( u => u.Id ).OrderBy( x => x ).SequenceEqual( new[] { pistolUnit, knifeUnit, rifleUnit } ),
			"each unit in a retired slot is taken out exactly once, and only those" );
		check( owned.SequenceEqual( before ) && new[] { Pistol, Rifle, Knife }.All( p => next.Tracked( p ) == 0 && next.EquippedUnits( p ) == 0 ),
			"each old-slot weapon returns to its stack: the owned count is unchanged (nothing lost) and no unit stays tracked to copy it" );
		check( next.InSlot( "armor" ) is { Id: var v, Condition: 30 } && v == vestUnit, "armour in the live armor slot stays equipped with its condition" );
		check( ReferenceEquals( next.Reconcile( owned, StillEquippable, Full, out var again ), next ) && again.Count == 0,
			"the migration is idempotent: a second reconcile changes nothing and removes nothing" );
		var reloaded = DrnEquipmentState.Decode( next.Encode() );
		check( reloaded is not null && reloaded.Encode() == next.Encode()
			&& ReferenceEquals( reloaded.Reconcile( owned, StillEquippable, Full, out var afterReload ), reloaded ) && afterReload.Count == 0,
			"the migrated record saves and loads back unchanged; a second load removes nothing" );
		var lost = old.Reconcile( new Dictionary<string, int> { [Vest] = 1 }, StillEquippable, Full, out var gone );
		check( lost is not null && lost.Units.Count == 1 && gone.Count == 3, "a saved weapon no longer owned is dropped once, never recreated" );
	}

	static void RetiredSlotContracts( Action<bool, string> check, string server, string items )
	{
		server = server.ReplaceLineEndings( "\n" );
		items = items.ReplaceLineEndings( "\n" );
		check( DrnEquipmentSlotDefinition.WeaponsCarried == "Weapons are carried, not equipped",
			"the refusal sent for a retired slot or a weapon item is one short English reason" );
		InOrder( check, Body( server, "private string ChangeEquipment(" ),
			"an equip or unequip naming a retired slot is refused with WeaponsCarried before any slot lookup or change; a weapon item is refused before the fit check",
			"if ( profile is null || pawn is null ) return \"Not available right now\";",
			"if ( DrnEquipmentSlotDefinition.Retired( slot ) ) return DrnEquipmentSlotDefinition.WeaponsCarried;",
			"if ( DrnItems.GetSlot( slot ) is null ) return \"Unknown equipment slot\";",
			"if ( item.WeaponPrefab.Length > 0 ) return DrnEquipmentSlotDefinition.WeaponsCarried;",
			"if ( !item.CanEquip || item.Slot != slot ) return \"Item does not fit this slot\";",
			"session.Equipment.Equip( slot, product, unit, held, FullCondition, Guid.NewGuid, out _ );" );
		check( Body( server, "private void ReconcileChanged(" ).Contains( "return item.CanEquip && item.Slot == unit.Slot && DrnItems.GetSlot( unit.Slot ) is not null" ),
			"the host's reconcile stores units whose slot is no longer registered (the migration path)" );
		InOrder( check, items, "an old weapon registration naming a retired slot becomes a carried weapon before validation",
			"public static bool TryRegister(",
			"if ( item is { WeaponPrefab.Length: > 0 } && DrnEquipmentSlotDefinition.Retired( item.Slot ) )",
			"item = item with { Slot = \"\", Actions = item.Actions & ~DrnItemActions.Equip };",
			"error = item is null ? \"Missing item definition.\" : item.Validate( GetSlot );" );
		check( items.Contains( "if ( slot.Kind == DrnSlotKind.Weapon || DrnEquipmentSlotDefinition.Retired( slot.Id ) )" ),
			"no addon can register a weapon slot or reuse a retired slot ID" );
	}

	// Ported from Server's scratch checks (drn-server-equipment.md).
	static void State( Action<bool, string> check, Func<Guid> newId )
	{
		var s = DrnEquipmentState.Empty.Equip( "armor", Vest, Guid.Empty, 1, Full, newId, out var u1 );
		check( s is not null && u1.Condition == 50 && s.EquippedUnits( Vest ) == 1, "equip pristine armor at full condition" );
		s = s.Wear( "armor", 20 );
		check( s.InSlot( "armor" ).Condition == 20, "wear lowers condition" );
		check( ReferenceEquals( s.Wear( "armor", 40 ), s ), "wear never raises condition" );
		s = s.Unequip( "armor", Full, out var removed );
		check( removed is not null && s.Units.Count == 1 && !s.Units[0].Equipped && s.Units[0].Condition == 20, "unequip stores the worn unit" );
		check( ReferenceEquals( s.Unequip( "armor", Full, out var none ), s ) && none is null, "unequip of an empty slot changes nothing" );
		var again = s.Equip( "armor", Vest, Guid.Empty, 1, Full, newId, out var u2 );
		check( again is not null && u2.Condition == 20 && u2.Id == u1.Id, "re-equip uses the same worn unit, not a fresh one" );

		var two = s.Equip( "armor", Vest, Guid.Empty, 2, Full, newId, out var u3 );
		check( two is not null && u3.Condition == 50 && two.Units.Count == 2, "pristine unit preferred when one is free" );
		var swapped = two.Equip( "armor", Vest, u1.Id, 2, Full, newId, out var u4 );
		check( swapped is not null && u4.Id == u1.Id && swapped.Units.Count == 1, "named worn unit replaces; full stored unit stops being tracked" );
		check( ReferenceEquals( swapped.Equip( "armor", Vest, Guid.Empty, 2, Full, newId, out _ ), swapped ), "equipping the same product in place is a no-op" );

		var worn = DrnEquipmentState.Empty.Equip( "armor", Vest, Guid.Empty, 1, Full, newId, out _ ).Wear( "armor", 10 );
		check( worn.Equip( "armor", Vest2, Guid.Empty, 1, Full, newId, out _ ) is { } r
			&& r.Units.Count == 2 && r.Units.Single( x => x.Product == Vest ) is { Condition: 10, Equipped: false },
			"replacement keeps the previous unit's condition" );

		var many = DrnEquipmentState.Empty.Equip( "armor", Vest, Guid.Empty, 3, Full, newId, out _ ).Wear( "armor", 5 );
		many = many.Unequip( "armor", Full, out _ );
		many = many.Equip( "armor", Vest, Guid.Empty, 3, Full, newId, out _ ).Wear( "armor", 30 );
		var rec = many.Reconcile( new Dictionary<string, int> { [Vest] = 1 }, _ => true, Full, out var lost );
		check( rec.Units.Count == 1 && rec.Units[0] is { Equipped: true, Condition: 30 } && lost.Count == 0, "reconcile drops stored units before equipped" );
		var gone = many.Reconcile( new Dictionary<string, int>(), _ => true, Full, out lost );
		check( gone.Units.Count == 0 && lost.Count == 1, "item no longer owned is unequipped and untracked" );
		var negative = many.Reconcile( new Dictionary<string, int> { [Vest] = -4 }, _ => true, Full, out _ );
		check( negative.Units.Count == 0, "negative owned count counts as none" );
		var restricted = many.Reconcile( new Dictionary<string, int> { [Vest] = 3 }, _ => false, Full, out lost );
		check( restricted.Units.All( x => !x.Equipped ) && lost.Count == 1 && restricted.Units.Any( x => x.Condition == 30 ),
			"ineligible equipment is stored with its condition" );
		check( ReferenceEquals( many.Reconcile( new Dictionary<string, int> { [Vest] = 3 }, _ => true, Full, out _ ), many ), "reconcile is stable" );

		var g = DrnEquipmentState.Empty.Equip( "job", Badge, Guid.Empty, 1, Full, newId, out _ );
		check( g.Unequip( "job", Full, out _ ).Units.Count == 0, "stored gear without condition reverts to the stack" );

		var enc = two.Encode();
		var dec = DrnEquipmentState.Decode( enc );
		check( dec is not null && dec.Encode() == enc, "codec round-trip" );
		check( DrnEquipmentState.Decode( "" ) == DrnEquipmentState.Empty, "empty record" );
		check( DrnEquipmentState.Decode( "E2" ) is null && DrnEquipmentState.Decode( enc.Replace( "|armor", "|ARMOR" ) ) is null,
			"unknown version or slot rejected" );
		check( DrnEquipmentState.Decode( null ) is null && DrnEquipmentState.Decode( new string( 'x', 4097 ) ) is null, "null and oversized record rejected" );
		check( DrnEquipmentState.Decode( $"E1\n{Guid.NewGuid():N}|{Vest}|101|armor" ) is null
			&& DrnEquipmentState.Decode( $"E1\n{Guid.NewGuid():N}|{Vest}|05|armor" ) is null
			&& DrnEquipmentState.Decode( $"E1\n{Guid.Empty:N}|{Vest}|5|armor" ) is null, "condition bounds, canonical numbers and empty IDs enforced" );
		var tooMany = "E1" + string.Concat( Enumerable.Range( 0, DrnEquipmentState.MaxUnits + 1 ).Select( _ => $"\n{Guid.NewGuid():N}|{Vest}|5|" ) );
		check( DrnEquipmentState.Decode( tooMany ) is null, "more than MaxUnits tracked units rejected" );
		check( two.WearUnit( u1.Id, 3 ).Find( u1.Id ).Condition == 3, "wear floor applies to stored unit" );
		check( ReferenceEquals( two.WearUnit( Guid.NewGuid(), 1 ), two ) && ReferenceEquals( two.WearUnit( u1.Id, -1 ), two ),
			"wear of unknown units or below zero is ignored" );

		// Shape is what the host's ShapeRevision follows: occupancy, not condition.
		check( two.Shape != swapped.Shape && two.Wear( "armor", 1 ).Shape == two.Shape, "shape ignores condition" );
		var stored = two.Unequip( "armor", Full, out _ );
		check( stored.Shape != two.Shape, "unequip changes shape" );
	}

	static void OneSlotPerUnit( Action<bool, string> check, Func<Guid> newId )
	{
		var one = DrnEquipmentState.Empty.Equip( "armor", Vest, Guid.Empty, 1, Full, newId, out var unit );
		check( one.Equip( "special", Vest, Guid.Empty, 1, Full, newId, out _ ) is null, "second slot cannot take the only owned unit" );
		check( one.Equip( "special", Vest, unit.Id, 2, Full, newId, out _ ) is null, "a named equipped unit cannot move into a second slot" );
		check( one.Equip( "armor", Vest2, unit.Id, 1, Full, newId, out _ ) is null, "a named unit must match the product" );
		check( one.Equip( "armor", Vest, Guid.NewGuid(), 1, Full, newId, out _ ) is null, "an unknown named unit is refused" );
		var both = one.Equip( "special", Vest, Guid.Empty, 2, Full, newId, out var second );
		check( both is not null && second.Id != unit.Id && both.InSlot( "armor" ).Id == unit.Id && both.InSlot( "special" ).Id == second.Id,
			"a second owned unit can fill a second slot" );
		check( DrnEquipmentState.Decode( $"E1\n{unit.Id:N}|{Vest}|5|armor\n{unit.Id:N}|{Vest}|5|special" ) is null, "one unit ID cannot appear twice" );
		check( DrnEquipmentState.Decode( $"E1\n{Guid.NewGuid():N}|{Vest}|5|armor\n{Guid.NewGuid():N}|{Vest2}|5|armor" ) is null, "two units in one slot rejected" );
		check( one.Equip( "armor", Vest, Guid.Empty, 0, Full, newId, out _ ) is null && one.Equip( "Armor", Vest, Guid.Empty, 1, Full, newId, out _ ) is null
			&& one.Equip( "armor", "bad id", Guid.Empty, 1, Full, newId, out _ ) is null && one.Equip( "armor", Vest, Guid.Empty, 1, _ => 101, newId, out _ ) is null
			&& one.Equip( "armor", Vest, Guid.Empty, 1, Full, null, out _ ) is null, "equip rejects zero held, bad slot, bad product, bad condition and missing ID source" );
		// Ownership dropped without a reconcile yet: two tracked units, one held. No equip may proceed.
		var stale = one.Wear( "armor", 10 ).Unequip( "armor", Full, out var storedUnit )
			.Equip( "armor", Vest, Guid.Empty, 2, Full, newId, out _ ).Wear( "armor", 20 );
		check( stale.Tracked( Vest ) == 2 && stale.Equip( "armor", Vest, storedUnit.Id, 1, Full, newId, out _ ) is null
			&& stale.Equip( "special", Vest, storedUnit.Id, 1, Full, newId, out _ ) is null,
			"equip refuses when tracked units already exceed the held quantity" );
		var dup = one.Wear( "armor", 10 ).Unequip( "armor", Full, out _ );
		check( dup.Units.Count == 1 && dup.Equip( "special", Vest, Guid.Empty, 2, Full, () => unit.Id, out _ ) is null,
			"a colliding new unit ID is refused instead of duplicating a tracked unit" );
	}

	// Seeded random operations shaped like the host: ownership changes are reconciled before the next edit.
	static void TrackedNeverExceedsOwned( Action<bool, string> check )
	{
		string[] products = [Vest, Vest2, Badge, Pistol];
		string[] slots = ["armor", "special", "job"];
		var violations = new List<string>();
		int steps = 0, accepted = 0;
		for ( int seed = 1; seed <= 40; seed++ )
		{
			var random = new Random( seed );
			int next = 0;
			Guid NewId() => new( seed, (short)0, (short)0, BitConverter.GetBytes( (long)++next ) );
			var owned = products.ToDictionary( p => p, _ => random.Next( 0, 4 ) );
			var state = DrnEquipmentState.Empty;
			var lowest = new Dictionary<Guid, int>();
			for ( int i = 0; i < 250; i++, steps++ )
			{
				var product = products[random.Next( products.Length )];
				var slot = slots[random.Next( slots.Length )];
				DrnEquipmentState result;
				switch ( random.Next( 6 ) )
				{
					case 0:
					case 1:
						var named = random.Next( 3 ) == 0 && state.Units.Count > 0 ? state.Units[random.Next( state.Units.Count )].Id : Guid.Empty;
						result = state.Equip( slot, product, named, owned[product], Full, NewId, out _ );
						break;
					case 2: result = state.Unequip( slot, Full, out _ ); break;
					case 3: result = state.Wear( slot, random.Next( 0, 60 ) ); break;
					default:
						owned[product] = Math.Max( 0, owned[product] + random.Next( -2, 3 ) );
						result = state.Reconcile( owned, _ => random.Next( 8 ) > 0, Full, out _ );
						if ( result is null ) violations.Add( $"seed {seed} step {i}: reconcile returned null" );
						break;
				}
				if ( result is null ) continue;
				accepted++;
				state = result;
				foreach ( var p in products )
					if ( state.Tracked( p ) > owned[p] ) violations.Add( $"seed {seed} step {i}: {state.Tracked( p )} tracked {p} > {owned[p]} owned" );
				if ( state.Units.Where( u => u.Equipped ).GroupBy( u => u.Slot ).Any( x => x.Count() > 1 )
					|| state.Units.GroupBy( u => u.Id ).Any( x => x.Count() > 1 ) )
					violations.Add( $"seed {seed} step {i}: slot or unit duplicated" );
				if ( DrnEquipmentState.Decode( state.Encode() )?.Encode() != state.Encode() )
					violations.Add( $"seed {seed} step {i}: state does not round-trip" );
				foreach ( var u in state.Units )
				{
					if ( lowest.TryGetValue( u.Id, out var floor ) && u.Condition > floor )
						violations.Add( $"seed {seed} step {i}: unit condition rose {floor} -> {u.Condition}" );
					lowest[u.Id] = u.Condition;
				}
				foreach ( var id in lowest.Keys.Where( id => state.Find( id ) is null ).ToArray() ) lowest.Remove( id );
			}
		}
		foreach ( var v in violations.Take( 3 ) ) Console.Error.WriteLine( v );
		check( violations.Count == 0 && accepted > steps / 4,
			$"tracked units never exceed owned quantity across {steps} random operations ({accepted} accepted)" );
	}

	static void Definitions( Action<bool, string> check )
	{
		DrnEquipmentSlotDefinition Slot( string id ) => DrnEquipmentSlotDefinition.BuiltIn.FirstOrDefault( x => x.Id == id );
		var armor = new DrnItemDefinition { Id = Vest, Category = DrnItemCategories.Armor, Actions = DrnItemActions.Equip | DrnItemActions.Discard, Slot = "armor", ArmorPoints = 50 };
		check( armor.Validate( Slot ) is null && armor.CanEquip && armor.TracksCondition, "armor definition valid" );
		check( (armor with { Slot = "special" }).Validate( Slot ) is not null, "armor points need the armor slot" );
		check( (armor with { Actions = DrnItemActions.Discard }).Validate( Slot ) is not null, "slot without Equip rejected" );
		check( (armor with { Slot = "backpack" }).Validate( Slot ) is not null, "unknown slot rejected" );
		check( (armor with { ArmorPoints = 101 }).Validate( Slot ) is not null, "armor points capped at 100" );
		// User decision 180aac3: weapons are carried (item grid and hotbars), never equipped.
		var weapon = new DrnItemDefinition { Id = Pistol, Category = DrnItemCategories.Weapons, WeaponPrefab = "weapons/pistol/pistol.prefab" };
		check( weapon.Validate( Slot ) is null && !weapon.CanEquip, "a carried weapon definition (no slot) is valid and cannot be equipped" );
		check( (weapon with { Actions = DrnItemActions.Equip, Slot = "special" }).Validate( Slot ) is { } wslot && wslot.Contains( "carried, not equipped" )
			&& (weapon with { Actions = DrnItemActions.Equip, Slot = "secondary" }).Validate( Slot ) is not null,
			"a weapon that names any slot is rejected, a live one or a retired one" );
		check( (weapon with { WeaponPrefab = "../x.prefab" }).Validate( Slot ) is not null && (weapon with { WeaponPrefab = "weapons/x.vmdl" }).Validate( Slot ) is not null,
			"weapon path traversal and non-prefab paths rejected" );
		check( new DrnItemDefinition { Id = Pistol, ArmorPoints = 5 }.Validate( Slot ) is not null, "effects without a slot rejected" );
		check( new DrnItemDefinition { Id = "Bad Id" }.Validate( Slot ) is not null, "bad ID rejected" );
		check( DrnEquipmentSlotDefinition.BuiltIn.Select( s => s.Id ).SequenceEqual( new[] { "armor", "special", "job" } )
			&& DrnEquipmentSlotDefinition.BuiltIn.Where( s => !s.AlwaysVisible ).Select( s => s.Id ).SequenceEqual( new[] { "special", "job" } )
			&& DrnEquipmentSlotDefinition.BuiltIn.All( s => s.Kind != DrnSlotKind.Weapon ),
			"built-in slots are armor, special and job, no weapon slot; special and job hidden until eligible" );
		check( new[] { "primary", "secondary", "melee" }.All( DrnEquipmentSlotDefinition.Retired )
			&& !new[] { "armor", "special", "job", "Primary", "", null }.Any( DrnEquipmentSlotDefinition.Retired )
			&& new[] { "primary", "secondary", "melee" }.All( id => Slot( id ) is null ),
			"exactly primary, secondary and melee are retired, and none of them is a registered slot" );
	}

	static void Wire( Action<bool, string> check )
	{
		DrnInventoryRow Row( int i ) => new( $"city.item{i}", 3, 1, $"Item {i}", "misc", DrnItemActions.Discard, "", DrnItemFlags.None, 0, "" );
		var rows = new[] { new DrnInventoryRow( Vest, 3, 1, "Kevlar\u001fvest", "armor", DrnItemActions.Equip, "armor", DrnItemFlags.Protected, 5, "" ) };
		var wire = DrnInventoryWire.EncodeRows( rows );
		var back = DrnInventoryWire.DecodeRows( wire );
		check( back is { Count: 1 } && back[0].Name == "Kevlarvest" && back[0].Free == 2 && back[0].Flags == DrnItemFlags.Protected,
			"inventory rows round-trip, separators stripped" );
		check( DrnInventoryWire.DecodeRows( wire.Replace( "|", "" ).Replace( Vest, "bad id" ) ) is null, "malformed row rejects page" );
		check( DrnInventoryWire.DecodeRows( DrnInventoryWire.EncodeRows( [rows[0] with { Equipped = 4 }] ) ) is null,
			"a row cannot report more equipped than owned" );
		check( DrnInventoryWire.DecodeRows( DrnInventoryWire.EncodeRows( Enumerable.Range( 0, DrnInventoryWire.MaxPage ).Select( Row ) ) )?.Count == DrnInventoryWire.MaxPage
			&& DrnInventoryWire.DecodeRows( DrnInventoryWire.EncodeRows( Enumerable.Range( 0, DrnInventoryWire.MaxPage + 1 ).Select( Row ) ) ) is null
			&& DrnInventoryWire.DecodeRows( "" )?.Count == 0, "a page holds at most MaxPage rows; empty page is valid" );
		var id = Guid.NewGuid();
		var slots = new[] { new DrnEquipmentSlotView( "armor", DrnSlotKind.Armor, true, id, Vest, 20, 50, "Vest", false ),
			new DrnEquipmentSlotView( "special", DrnSlotKind.Gear, false, Guid.Empty, "", 0, 0, "", false ) };
		var sb = DrnInventoryWire.DecodeSlots( DrnInventoryWire.EncodeSlots( slots ) );
		check( sb is { Count: 2 } && sb[0].Instance == id && sb[0].Condition == 20 && !sb[1].Visible, "slot views round-trip" );
		var ub = DrnInventoryWire.DecodeUnits( DrnInventoryWire.EncodeUnits( [new DrnTrackedUnitView( id, Vest, 20, 50 )] ) );
		check( ub is { Count: 1 } && ub[0].Condition == 20, "tracked units round-trip" );
		check( DrnInventoryWire.DecodeCategories( "armor,bogus,misc,armor" ).SequenceEqual( new[] { "armor", "misc" } ), "categories filtered" );
	}

	static void InOrder( Action<bool, string> check, string text, string label, params string[] steps )
	{
		int at = 0;
		foreach ( var step in steps )
		{
			var index = text.IndexOf( step, at, StringComparison.Ordinal );
			if ( index < 0 ) { check( false, $"{label}: missing or out of order: {step}" ); return; }
			at = index + step.Length;
		}
		check( true, label );
	}

	static string Body( string text, string signature )
	{
		var start = text.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var next = text.IndexOf( "\n\tprivate ", start + signature.Length, StringComparison.Ordinal );
		return next < 0 ? text[start..] : text[start..next];
	}

	static void Contracts( Action<bool, string> check, string server, string shared )
	{
		server = server.ReplaceLineEndings( "\n" );
		var handle = Body( server, "private void HandleEquipment(" );
		InOrder( check, handle, "equipment requests: caller, dedupe and rate limit, availability, reconcile, then stale revision before any change",
			"!ProfileReady( owner ) || request == Guid.Empty",
			"session.EquipmentRequestId == request || now < session.EquipmentNext",
			"if ( !EquipmentEnabled() )",
			"if ( !LoadEquipment( owner, session ) )",
			"ReconcileEquipment( owner, session, false );",
			"if ( session.Equipment is null )",
			"if ( operation == \"read\" ) { Reply( \"\" ); return; }",
			"if ( expected != session.ShapeRevision ) { Reply( \"Equipment changed · Review and try again\" ); return; }",
			"Reply( ChangeEquipment( owner, session, operation, slot, product, unit ) );" );
		check( handle.Split( "ChangeEquipment(" ).Length == 2, "the only change path in a request follows the revision check" );

		var change = Body( server, "private string ChangeEquipment(" );
		InOrder( check, change, "equip validation order: own live pawn, slot, product, ownership, fit, restriction, then state change and commit",
			"var pawn = LivePawn( owner );",
			"if ( profile is null || pawn is null ) return \"Not available right now\";",
			"if ( DrnItems.GetSlot( slot ) is null ) return \"Unknown equipment slot\";",
			"if ( operation == \"unequip\" )",
			"if ( !AddonMetadata.ValidId( product ) ) return \"Choose an owned item\";",
			"if ( held <= 0 ) return \"Item not owned\";",
			"if ( !item.CanEquip || item.Slot != slot ) return \"Item does not fit this slot\";",
			"if ( ItemRestricted( owner, session, profile, item ) ) return \"Restricted for your job or permissions\";",
			"session.Equipment.Equip( slot, product, unit, held, FullCondition, Guid.NewGuid, out _ );",
			"if ( !CommitEquipment( owner, session, next ) ) return \"Save unconfirmed · Reload before editing\";" );
		InOrder( check, Body( server, "private Player LivePawn(" ), "changes apply only to the caller's own live pawn in this scene",
			"pawn.Scene == Scene && pawn.Health > 0 && ReferenceEquals( pawn.Network.Owner, owner )" );
		InOrder( check, Body( server, "private bool CommitEquipment(" ), "revision moves only with occupancy; an unconfirmed save makes every expected revision stale",
			"if ( next.Shape != session.Equipment.Shape ) session.ShapeRevision = saved;",
			"session.Equipment = null;", "session.ShapeRevision = -1;" );
		InOrder( check, shared.ReplaceLineEndings( "\n" ), "clients cannot send a negative expected revision",
			"private static bool SendEquipment(", "request == Guid.Empty || expected < 0" );

		var browse = Body( server, "private void HandleInventoryBrowse(" );
		InOrder( check, browse, "browse pages: clamp range, total counts every match after filters, page is a slice of the sorted matches",
			"offset = Math.Max( 0, offset );",
			"count = Math.Clamp( count, 1, InventoryBrowseMax );",
			"if ( filtered is null ) { Reply( profile.Sequence, offset, 0, \"\", categories, \"Unknown category\" ); return; }",
			"var matches = ordered.ToList();",
			"var page = matches.Skip( offset ).Take( count );",
			"Reply( profile.Sequence, offset, matches.Count, DrnInventoryWire.EncodeRows( page ), categories, status );" );
		check( browse.Contains( "var equipped = Math.Min( quantity, session.Equipment?.EquippedUnits( id ) ?? 0 );" )
			&& browse.Contains( "var present = DrnItemCategories.All.Where( c => all.Any( r => r.Category == c ) );" ),
			"browse rows never report more equipped than owned; categories come from the whole inventory, not the page" );
		check( shared.Contains( "public const int InventoryBrowseMax = DrnInventoryWire.MaxPage;" ), "browse page size equals the wire page limit" );
	}
}
