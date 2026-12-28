using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext
{
	/// <summary>Actions an owned item supports. The host rechecks ownership, job and permission at use.</summary>
	[Flags]
	public enum DrnItemActions
	{
		None = 0,
		/// <summary>Has an existing reviewed use path (for example a meal offer).</summary>
		Use = 1,
		/// <summary>Can occupy the slot named by <see cref="DrnItemDefinition.Slot"/>.</summary>
		Equip = 2,
		/// <summary>Can be assigned to a hotbar shortcut.</summary>
		Hotbar = 4,
		/// <summary>Players may toggle session discard protection.</summary>
		Protect = 8,
		/// <summary>Players may discard units that are not equipped.</summary>
		Discard = 16,
	}

	/// <summary>Stable category IDs. The client hides categories the host does not report.</summary>
	public static class DrnItemCategories
	{
		public const string Weapons = "weapons", Tools = "tools", Consumables = "consumables", Armor = "armor",
			Gear = "gear", Materials = "materials", Misc = "misc";

		/// <summary>Presentation order.</summary>
		public static IReadOnlyList<string> All { get; } =
			new[] { Weapons, Tools, Consumables, Armor, Gear, Materials, Misc };

		public static bool Valid( string id ) => id is not null && All.Contains( id, StringComparer.Ordinal );
	}

	/// <summary>
	/// Browse filters for <c>GameManager.BrowseInventoryRange</c>: "" (all), a <see cref="DrnItemCategories"/> ID,
	/// <see cref="Equipped"/>, <see cref="Favorites"/>, <see cref="Equippable"/> (any item with a slot) or
	/// <see cref="SlotPrefix"/> + slot ID (items that fit that slot). Restricted rows are kept and carry
	/// <see cref="DrnItemFlags.Restricted"/>.
	/// </summary>
	public static class DrnInventoryFilters
	{
		public const string Equipped = "equipped", Favorites = "favorites", Equippable = "equippable", SlotPrefix = "slot:";

		/// <summary>Longest accepted filter: the slot prefix and a 24-character slot ID.</summary>
		public const int MaxLength = 29;

		/// <summary>Builds the filter for one slot.</summary>
		public static string ForSlot( string slot ) => SlotPrefix + slot;

		/// <summary>True when the filter is one the host understands.</summary>
		public static bool Valid( string filter ) => filter is not null && (filter is "" or Equipped or Favorites or Equippable
			|| DrnItemCategories.Valid( filter )
			|| (filter.StartsWith( SlotPrefix, StringComparison.Ordinal ) && DrnEquipmentSlotDefinition.ValidId( filter[SlotPrefix.Length..] )));

		/// <summary>Whether one row passes a valid filter.</summary>
		public static bool Matches( DrnInventoryRow row, string filter ) => filter switch
		{
			"" => true,
			Equipped => row.Equipped > 0,
			Favorites => (row.Flags & DrnItemFlags.Favorite) != 0,
			Equippable => row.Slot.Length > 0 && (row.Actions & DrnItemActions.Equip) != 0,
			_ when filter.StartsWith( SlotPrefix, StringComparison.Ordinal ) =>
				(row.Actions & DrnItemActions.Equip) != 0 && string.Equals( row.Slot, filter[SlotPrefix.Length..], StringComparison.Ordinal ),
			_ => row.Category == filter,
		};
	}

	/// <summary>
	/// Optional DarkRP Next capabilities for a saved product ID. Display name and description stay with the
	/// product definition or inventory labels. Products without a registration keep their old behavior.
	/// </summary>
	public sealed record DrnItemDefinition
	{
		public const int Schema = 1;
		public const int MaxArmorPoints = 100;

		/// <summary>Saved product ID, pack.product.</summary>
		public string Id { get; init; }
		public string Category { get; init; } = DrnItemCategories.Misc;
		/// <summary>Largest stack the UI should present. Zero follows the configured shop limit.</summary>
		public int MaxStack { get; init; }
		public DrnItemActions Actions { get; init; } = DrnItemActions.Discard | DrnItemActions.Protect;
		/// <summary>Equipment slot ID, or empty when the item cannot be equipped.</summary>
		public string Slot { get; init; } = "";
		/// <summary>Canonical job IDs allowed to equip or activate the item. Empty allows every job.</summary>
		public IReadOnlyList<string> Jobs { get; init; } = Array.Empty<string>();
		/// <summary>Staff capability required to equip or activate the item, or empty.</summary>
		public string Capability { get; init; } = "";
		/// <summary>Armor points granted while equipped in the armor slot, 0–100. Damage depletes them.</summary>
		public int ArmorPoints { get; init; }
		/// <summary>Optional game display tier. Independent of armor points, wear and combat rules.</summary>
		public string ArmorTier { get; init; }
		/// <summary>
		/// Environmental protection while equipped: damage tag (see <see cref="DrnItemEffects.ResistanceTags"/>) to
		/// percent reduction, 1–75. Equipped items do not add up: each tag uses the highest equipped value.
		/// </summary>
		public IReadOnlyDictionary<string, int> Resistances { get; init; } = DrnItemEffects.NoResistances;
		/// <summary>
		/// Weapon prefab the owner carries while they own the item, or empty. Weapons have no equipment slot: they
		/// live in the item grid and on the hotbars only.
		/// </summary>
		public string WeaponPrefab { get; init; } = "";
		/// <summary>Icon resource path for presentation, or empty.</summary>
		public string Icon { get; init; } = "";
		/// <summary>Approved model resource path for previews, or empty.</summary>
		public string Model { get; init; } = "";

		public bool CanEquip => (Actions & DrnItemActions.Equip) != 0 && Slot.Length > 0;
		/// <summary>True for items whose individual units keep a remaining condition.</summary>
		public bool TracksCondition => ArmorPoints > 0;

		/// <summary>Validate the definition against the registered slot set. Null means valid.</summary>
		public string Validate( Func<string, DrnEquipmentSlotDefinition> slots )
		{
			if ( !AddonMetadata.ValidId( Id ) ) return "Expected an item ID of the form pack.product.";
			if ( !DrnItemCategories.Valid( Category ) ) return $"Unknown category for {Id}.";
			if ( MaxStack is < 0 or > 9999 ) return $"Maximum stack for {Id} must be 0–9999.";
			if ( Jobs is null || Jobs.Any( j => string.IsNullOrWhiteSpace( j ) || j.Length > 64 ) )
				return $"Invalid job list for {Id}.";
			if ( Capability is null || Capability.Length > 64 ) return $"Invalid capability for {Id}.";
			if ( Slot is null || Icon is null || Model is null || WeaponPrefab is null
				|| Icon.Length > 256 || Model.Length > 256 || WeaponPrefab.Length > 120 ) return $"Invalid paths for {Id}.";
			if ( ArmorPoints is < 0 or > MaxArmorPoints ) return $"Armor points for {Id} must be 0–{MaxArmorPoints}.";
			if ( ((Actions & DrnItemActions.Equip) != 0) != (Slot.Length > 0) )
				return $"{Id} must name a slot exactly when it can be equipped.";
			if ( Resistances is null || Resistances.Any( r => !DrnItemEffects.ResistanceTags.Contains( r.Key, StringComparer.Ordinal )
				|| r.Value is < DrnItemEffects.MinResistance or > DrnItemEffects.MaxResistance ) )
				return $"Resistances for {Id} must use {string.Join( ", ", DrnItemEffects.ResistanceTags )} at {DrnItemEffects.MinResistance}–{DrnItemEffects.MaxResistance}%.";
			if ( WeaponPrefab.Length > 0 && (!WeaponPrefab.EndsWith( ".prefab", StringComparison.Ordinal )
				|| WeaponPrefab.Contains( ".." ) || WeaponPrefab.Any( c => char.IsControl( c ) || c is '|' or '\\' )) )
				return $"Weapon prefab for {Id} needs a .prefab path.";
			if ( WeaponPrefab.Length > 0 && Slot.Length > 0 ) return $"{Id} is a weapon: weapons are carried, not equipped.";
			if ( Slot.Length == 0 ) return ArmorPoints == 0 && Resistances.Count == 0
				? null : $"{Id} has effects without a slot.";
			var slot = slots?.Invoke( Slot );
			if ( slot is null ) return $"Unknown equipment slot {Slot} for {Id}.";
			if ( ArmorPoints > 0 && slot.Kind != DrnSlotKind.Armor ) return $"Armor points for {Id} need an armor slot.";
			return null;
		}
	}

	/// <summary>
	/// Approved equipment effects and their wire form. Only effects with a working host integration exist here:
	/// armor (Player.Armour), environmental resistances (host pre-damage event) and weapon grants. Movement,
	/// job and utility bonuses are not offered: movement is simulated by the owning client and cannot be
	/// enforced by the host.
	/// </summary>
	public static class DrnItemEffects
	{
		public const int MinResistance = 1, MaxResistance = 75;
		internal static string KnownArmorTier( string tier ) => tier is "HG1" or "HG2" or "RF1" or "RF2" or "RF3" ? tier : null;

		public const string Armor = "armor", Weapon = "weapon", ResistPrefix = "resist.";

		/// <summary>Damage tags that environmental protection may reduce. Combat damage is left to armor.</summary>
		public static IReadOnlyList<string> ResistanceTags { get; } = new[] { "fall", "explosion", "shock", "crush" };

		public static IReadOnlyDictionary<string, int> NoResistances { get; } =
			new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>( new Dictionary<string, int>() );

		/// <summary>Effect list for display, e.g. "armor:50,resist.fall:50,weapon:1". Exact host values.</summary>
		public static string Encode( DrnItemDefinition item )
		{
			if ( item is null ) return "";
			var parts = new List<string>();
			if ( item.ArmorPoints > 0 ) parts.Add( $"{Armor}:{item.ArmorPoints}" );
			if ( item.Slot == DrnEquipmentSlotDefinition.Armor && KnownArmorTier( item.ArmorTier ) is { } tier )
				parts.Add( $"tier:{tier}" );
			foreach ( var tag in ResistanceTags )
				if ( item.Resistances.TryGetValue( tag, out var percent ) ) parts.Add( $"{ResistPrefix}{tag}:{percent}" );
			if ( item.WeaponPrefab.Length > 0 ) parts.Add( $"{Weapon}:1" );
			return string.Join( ",", parts );
		}

		/// <summary>Parse an effect list. Unknown or malformed entries are skipped.</summary>
		public static IReadOnlyList<(string Kind, int Value)> Parse( string raw )
		{
			var list = new List<(string, int)>();
			if ( string.IsNullOrEmpty( raw ) || raw.Length > 256 ) return list;
			foreach ( var part in raw.Split( ',' ) )
			{
				var colon = part.IndexOf( ':' );
				if ( colon <= 0 || !int.TryParse( part[(colon + 1)..], out var value ) || value < 0 ) continue;
				var kind = part[..colon];
				if ( kind is Armor or Weapon || kind.StartsWith( ResistPrefix, StringComparison.Ordinal )
					&& ResistanceTags.Contains( kind[ResistPrefix.Length..], StringComparer.Ordinal ) )
					list.Add( (kind, value) );
			}
			return list;
		}

		/// <summary>English description of one parsed effect, for tooltips and the details panel.</summary>
		public static string Describe( string kind, int value ) => kind switch
		{
			Armor => $"Armor {value}",
			Weapon => "Carried while owned",
			_ when kind.StartsWith( ResistPrefix, StringComparison.Ordinal ) =>
				$"{value}% less {kind[ResistPrefix.Length..]} damage",
			_ => "",
		};

		/// <summary>Highest equipped resistance for a tag, 0–75. Items do not stack.</summary>
		public static int Resistance( IEnumerable<DrnItemDefinition> equipped, string tag )
		{
			var best = 0;
			foreach ( var item in equipped ?? Array.Empty<DrnItemDefinition>() )
				if ( item?.Resistances is { } r && r.TryGetValue( tag, out var percent ) ) best = Math.Max( best, percent );
			return Math.Clamp( best, 0, MaxResistance );
		}
	}

	/// <summary>Slot kinds. Weapon is retired (no slot of that kind can exist); kept only for wire compatibility.</summary>
	public enum DrnSlotKind { Weapon, Armor, Gear, Job }

	/// <summary>An equipment position. Built-in slots are always registered.</summary>
	public sealed record DrnEquipmentSlotDefinition( string Id, int Order, DrnSlotKind Kind, bool AlwaysVisible )
	{
		public const string Armor = "armor", Special = "special", Job = "job";

		/// <summary>
		/// Retired weapon slots (design decision 2026-12-18: no weapon equipment slots). Kept only to recognise old saves
		/// and old registrations: anything saved in them returns to the owner's inventory on the next load.
		/// </summary>
		public const string Primary = "primary", Secondary = "secondary", Melee = "melee";

		/// <summary>True for a retired weapon slot ID. Equipping into one or registering one is refused.</summary>
		public static bool Retired( string id ) => id is Primary or Secondary or Melee;

		/// <summary>Status sent when an equip names a retired weapon slot or a weapon item.</summary>
		public const string WeaponsCarried = "Weapons are carried, not equipped";

		public static IReadOnlyList<DrnEquipmentSlotDefinition> BuiltIn { get; } = new[]
		{
			new DrnEquipmentSlotDefinition( Armor, 40, DrnSlotKind.Armor, true ),
			// Shown only when the host reports eligible owned equipment.
			new DrnEquipmentSlotDefinition( Special, 50, DrnSlotKind.Gear, false ),
			new DrnEquipmentSlotDefinition( Job, 60, DrnSlotKind.Job, false ),
		};

		public static bool ValidId( string id ) => id is { Length: >= 1 and <= 24 } && id[0] is >= 'a' and <= 'z'
			&& id.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' );
	}
}
