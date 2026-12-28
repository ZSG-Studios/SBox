#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

/// <summary>
/// Immutable per-account equipment record. A tracked unit is one owned unit of a stacked product that has
/// its own identity: it is equipped (Slot set) or stored with a remaining condition. Untracked units of
/// the same product are pristine. Tracked units never exceed the owned quantity, so equipping cannot
/// create a copy and the profile stack stays the single ownership record.
/// </summary>
internal sealed class DrnEquipmentState
{
	internal const int MaxUnits = 32;
	internal sealed record Unit( Guid Id, string Product, int Condition, string Slot )
	{
		internal bool Equipped => Slot.Length > 0;
	}

	internal static readonly DrnEquipmentState Empty = new( Array.Empty<Unit>() );
	internal IReadOnlyList<Unit> Units { get; }

	private DrnEquipmentState( IReadOnlyList<Unit> units ) => Units = units;

	internal Unit InSlot( string slot ) => Units.FirstOrDefault( u => u.Slot == slot );
	internal Unit Find( Guid id ) => Units.FirstOrDefault( u => u.Id == id );
	internal int Tracked( string product ) => Units.Count( u => u.Product == product );
	internal int EquippedUnits( string product ) => Units.Count( u => u.Equipped && u.Product == product );

	// Version line, then one line per unit: id|product|condition|slot.
	internal string Encode() => "E1" + string.Concat( Units.Select( u =>
		$"\n{u.Id:N}|{u.Product}|{u.Condition}|{u.Slot}" ) );

	internal static DrnEquipmentState Decode( string raw )
	{
		if ( raw is null || raw.Length > 4096 ) return null;
		if ( raw.Length == 0 ) return Empty;
		var lines = raw.Split( '\n' );
		if ( lines[0] != "E1" || lines.Length - 1 > MaxUnits ) return null;
		var units = new List<Unit>();
		for ( int i = 1; i < lines.Length; i++ )
		{
			var f = lines[i].Split( '|' );
			if ( f.Length != 4 || !Guid.TryParseExact( f[0], "N", out var id ) || id == Guid.Empty
				|| !AddonMetadata.ValidId( f[1] ) || !int.TryParse( f[2], out var condition )
				|| condition is < 0 or > DrnItemDefinition.MaxArmorPoints || f[2] != condition.ToString()
				|| (f[3].Length > 0 && !DrnEquipmentSlotDefinition.ValidId( f[3] )) ) return null;
			units.Add( new Unit( id, f[1], condition, f[3] ) );
		}
		var state = new DrnEquipmentState( units );
		return state.Canonical() ? state : null;
	}

	private bool Canonical() => Units.Count <= MaxUnits
		&& Units.Select( u => u.Id ).Distinct().Count() == Units.Count
		&& Units.Where( u => u.Equipped ).Select( u => u.Slot ).Distinct( StringComparer.Ordinal ).Count()
			== Units.Count( u => u.Equipped );

	private DrnEquipmentState With( IEnumerable<Unit> units )
	{
		var next = new DrnEquipmentState( units.ToArray() );
		return next.Canonical() ? next : null;
	}

	/// <summary>
	/// Equip one owned unit into a slot. A specific stored unit can be named; otherwise the best available unit
	/// is chosen (a pristine unit before a worn one). The previous occupant is stored with its condition.
	/// Null means the request cannot be satisfied.
	/// </summary>
	internal DrnEquipmentState Equip( string slot, string product, Guid unit, int held, Func<string, int> fullConditions,
		Func<Guid> newId, out Unit equipped )
	{
		equipped = null;
		var fullCondition = fullConditions?.Invoke( product ) ?? -1;
		if ( !DrnEquipmentSlotDefinition.ValidId( slot ) || !AddonMetadata.ValidId( product ) || held <= 0
			|| fullCondition is < 0 or > DrnItemDefinition.MaxArmorPoints || newId is null ) return null;
		var list = Units.ToList();
		Unit chosen;
		if ( unit != Guid.Empty )
		{
			chosen = list.FirstOrDefault( u => u.Id == unit );
			if ( chosen is null || chosen.Product != product || (chosen.Equipped && chosen.Slot != slot) ) return null;
			if ( chosen.Slot == slot ) { equipped = chosen; return this; }
		}
		else
		{
			var current = InSlot( slot );
			if ( current?.Product == product ) { equipped = current; return this; }
			var stored = list.Where( u => u.Product == product && !u.Equipped )
				.OrderByDescending( u => u.Condition ).ThenBy( u => u.Id ).FirstOrDefault();
			var pristine = held - Tracked( product ) > 0;
			if ( pristine && (stored is null || stored.Condition < fullCondition) )
			{
				chosen = new Unit( newId(), product, fullCondition, "" );
				if ( chosen.Id == Guid.Empty || list.Any( u => u.Id == chosen.Id ) ) return null;
				list.Add( chosen );
			}
			else chosen = stored;
			if ( chosen is null ) return null;
		}
		if ( list.Count( u => u.Product == product ) > held ) return null;

		var previous = list.FirstOrDefault( u => u.Slot == slot );
		if ( previous is not null ) list[list.IndexOf( previous )] = previous with { Slot = "" };
		equipped = chosen with { Slot = slot };
		list[list.IndexOf( chosen )] = equipped;
		if ( list.Count > MaxUnits ) return null;
		return With( Normalize( list, fullConditions ) );
	}

	/// <summary>Store the slot's unit. Returns this state when the slot is already empty.</summary>
	internal DrnEquipmentState Unequip( string slot, Func<string, int> fullCondition, out Unit removed )
	{
		removed = InSlot( slot );
		if ( removed is null ) return this;
		var target = removed;
		return With( Normalize( Units.Select( u => u == target ? u with { Slot = "" } : u ), fullCondition ) );
	}

	/// <summary>Lower an equipped unit's condition. Condition never increases through this path.</summary>
	internal DrnEquipmentState Wear( string slot, int condition ) =>
		InSlot( slot ) is { } unit ? WearUnit( unit.Id, condition ) : this;

	/// <summary>Lower one unit's condition. Unknown units and increases leave the state unchanged.</summary>
	internal DrnEquipmentState WearUnit( Guid id, int condition )
	{
		var unit = Find( id );
		if ( unit is null || condition < 0 || condition >= unit.Condition ) return this;
		return With( Units.Select( u => u == unit ? u with { Condition = condition } : u ) );
	}

	/// <summary>Which unit sits where. Condition changes do not alter the shape.</summary>
	internal string Shape => string.Join( ",", Units.Select( u => $"{u.Id:N}:{u.Slot}" ) );

	/// <summary>
	/// Match tracked units to the owned quantities. Stored units go first, best condition first, so a loss never
	/// leaves a fresher unit behind than the player had. Equipped units go only when nothing else is left.
	/// Units whose definition no longer equips into their slot are stored.
	/// </summary>
	internal DrnEquipmentState Reconcile( IReadOnlyDictionary<string, int> owned, Func<Unit, bool> stillEquippable,
		Func<string, int> fullCondition, out List<Unit> unequipped )
	{
		unequipped = new List<Unit>();
		var list = Units.ToList();
		foreach ( var group in list.GroupBy( u => u.Product ).ToArray() )
		{
			var held = owned is not null && owned.TryGetValue( group.Key, out var n ) ? Math.Max( 0, n ) : 0;
			var excess = group.Count() - held;
			if ( excess <= 0 ) continue;
			foreach ( var drop in group.OrderBy( u => u.Equipped ).ThenByDescending( u => u.Condition ).ThenBy( u => u.Id ).Take( excess ) )
			{
				if ( drop.Equipped ) unequipped.Add( drop );
				list.Remove( drop );
			}
		}
		for ( int i = 0; i < list.Count; i++ )
		{
			if ( !list[i].Equipped || stillEquippable is null || stillEquippable( list[i] ) ) continue;
			unequipped.Add( list[i] );
			list[i] = list[i] with { Slot = "" };
		}
		var next = With( Normalize( list, fullCondition ) );
		return next is not null && next.Encode() == Encode() ? this : next;
	}

	// A stored unit at full condition is indistinguishable from a pristine one, so stop tracking it.
	private static IEnumerable<Unit> Normalize( IEnumerable<Unit> units, Func<string, int> fullCondition ) =>
		fullCondition is null ? units
			: units.Where( u => u.Equipped || u.Condition < fullCondition( u.Product ) );
}
#endif
