#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

/// <summary>
/// Host registry of optional item capabilities and extra equipment slots. Products without a registration
/// resolve to a compatible default, so existing products and addons need no changes. Game thread only.
/// </summary>
public static class DrnItems
{
	private static readonly Dictionary<string, DrnItemDefinition> items = new( StringComparer.Ordinal );
	private static readonly Dictionary<string, DrnEquipmentSlotDefinition> extraSlots = new( StringComparer.Ordinal );

	/// <summary>Changes whenever a registration is added or removed. Sessions reconcile on change.</summary>
	public static int Generation { get; private set; }

	/// <summary>All slots, built-in first, in presentation order.</summary>
	public static IReadOnlyList<DrnEquipmentSlotDefinition> Slots =>
		DrnEquipmentSlotDefinition.BuiltIn.Concat( extraSlots.Values ).OrderBy( s => s.Order ).ThenBy( s => s.Id, StringComparer.Ordinal ).ToArray();

	public static DrnEquipmentSlotDefinition GetSlot( string id ) =>
		id is null ? null : DrnEquipmentSlotDefinition.BuiltIn.FirstOrDefault( s => s.Id == id ) ?? extraSlots.GetValueOrDefault( id );

	/// <summary>Register one item definition. Dispose the handle on unload. Fails for a repeated ID.</summary>
	public static bool TryRegister( DrnItemDefinition item, out IDisposable registration, out string error )
	{
		registration = null;
		// An older weapon registration named a retired weapon slot: keep it as a carried weapon.
		if ( item is { WeaponPrefab.Length: > 0 } && DrnEquipmentSlotDefinition.Retired( item.Slot ) )
			item = item with { Slot = "", Actions = item.Actions & ~DrnItemActions.Equip };
		error = item is null ? "Missing item definition." : item.Validate( GetSlot );
		if ( error is not null ) return false;
		if ( !Networking.IsHost ) { error = "Item capabilities are registered on the host."; return false; }
		if ( items.ContainsKey( item.Id ) ) { error = $"Item {item.Id} is already registered."; return false; }
		var copy = item with
		{
			Jobs = item.Jobs.ToArray(),
			Resistances = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(
				item.Resistances.ToDictionary( r => r.Key, r => r.Value, StringComparer.Ordinal ) ),
		};
		items.Add( copy.Id, copy );
		Generation++;
		registration = new Handle( () => { if ( items.TryGetValue( copy.Id, out var x ) && ReferenceEquals( x, copy ) ) { items.Remove( copy.Id ); Generation++; } } );
		return true;
	}

	/// <summary>Register an additional equipment slot (for example gloves or a mask).</summary>
	public static bool TryRegisterSlot( DrnEquipmentSlotDefinition slot, out IDisposable registration, out string error )
	{
		registration = null;
		error = slot is null || !DrnEquipmentSlotDefinition.ValidId( slot.Id ) ? "Expected a lowercase slot ID." : null;
		if ( error is not null ) return false;
		if ( !Networking.IsHost ) { error = "Slots are registered on the host."; return false; }
		if ( GetSlot( slot.Id ) is not null ) { error = $"Slot {slot.Id} is already registered."; return false; }
		if ( slot.Kind == DrnSlotKind.Armor ) { error = "Only the built-in armor slot grants armor."; return false; }
		if ( slot.Kind == DrnSlotKind.Weapon || DrnEquipmentSlotDefinition.Retired( slot.Id ) )
		{ error = "Weapons are carried, not equipped: weapon slots cannot be registered."; return false; }
		extraSlots.Add( slot.Id, slot );
		Generation++;
		registration = new Handle( () =>
		{
			if ( !extraSlots.TryGetValue( slot.Id, out var x ) || !ReferenceEquals( x, slot ) ) return;
			extraSlots.Remove( slot.Id );
			Generation++;
		} );
		return true;
	}

	/// <summary>True when a definition was registered for the exact ID.</summary>
	public static bool TryGet( string id, out DrnItemDefinition item ) =>
		items.TryGetValue( id ?? "", out item );

	/// <summary>
	/// Effective capabilities. A registration wins. Otherwise approved meals become usable consumables and
	/// everything else stays a protectable, discardable miscellaneous item, matching existing behavior.
	/// </summary>
	internal static DrnItemDefinition Resolve( string id, bool meal )
	{
		if ( items.TryGetValue( id ?? "", out var item ) )
		{
			if ( item.Slot.Length == 0 || GetSlot( item.Slot ) is not null ) return item;
			// The slot was unregistered: keep the item visible but no longer equippable.
			return item with { Slot = "", Actions = item.Actions & ~DrnItemActions.Equip, ArmorPoints = 0, WeaponPrefab = "",
				Resistances = DrnItemEffects.NoResistances };
		}
		return new DrnItemDefinition
		{
			Id = id,
			Category = meal ? DrnItemCategories.Consumables : DrnItemCategories.Misc,
			Actions = DrnItemActions.Discard | DrnItemActions.Protect
				| (meal ? DrnItemActions.Use | DrnItemActions.Hotbar : DrnItemActions.None),
		};
	}

	private sealed class Handle( Action release ) : IDisposable
	{
		private Action release = release;
		public void Dispose()
		{
			var once = release;
			release = null;
			once?.Invoke();
		}
	}
}
#endif
