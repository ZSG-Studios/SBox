using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext
{
	/// <summary>State bits on one inventory browse row. All are host projections, never permissions.</summary>
	[Flags]
	public enum DrnItemFlags
	{
		None = 0,
		/// <summary>The player enabled session discard protection.</summary>
		Protected = 1,
		/// <summary>Server policy forbids discarding this product.</summary>
		ServerProtected = 2,
		/// <summary>The product is absent from the current approved catalog. Ownership is unchanged.</summary>
		Delisted = 4,
		/// <summary>The current job or permissions block equip and activation.</summary>
		Restricted = 8,
		/// <summary>The existing use path accepts this item now.</summary>
		Usable = 16,
		/// <summary>The player marked this product as a favourite. Saved with the account (GameManager.RequestItemFavorite).</summary>
		Favorite = 32,
	}

	/// <summary>One owned stack in a browse reply. Quantity includes equipped units.</summary>
	public sealed record DrnInventoryRow( string Id, int Quantity, int Equipped, string Name, string Category,
		DrnItemActions Actions, string Slot, DrnItemFlags Flags, int MaxStack, string Icon, string Effects = "", string Weapon = "" )
	{
		// Weapon: the weapon prefab path a weapon item gives (e.g. "weapons/colt1911/colt1911.prefab"), or "". Presentation only.
		/// <summary>Units that can be discarded or given (not equipped).</summary>
		public int Free => Math.Max( 0, Quantity - Equipped );
	}

	/// <summary>One equipment slot in an equipment reply. Instance is empty when the slot is free.</summary>
	public sealed record DrnEquipmentSlotView( string Slot, DrnSlotKind Kind, bool Visible, Guid Instance,
		string Product, int Condition, int MaxCondition, string Name, bool Restricted, string Effects = "" );

	/// <summary>A tracked owned unit that keeps its own condition while unequipped.</summary>
	public sealed record DrnTrackedUnitView( Guid Instance, string Product, int Condition, int MaxCondition );

	/// <summary>Browse sort orders.</summary>
	public enum DrnInventorySort { Name = 0, QuantityDescending = 1, Category = 2, Id = 3 }

	/// <summary>Compact private wire format. Field and row separators are removed from free text.</summary>
	public static class DrnInventoryWire
	{
		internal const char Field = '\u001f', Row = '\u001e';
		public const int MaxPage = 64;

		internal static string Clean( string text, int limit = 64 )
		{
			if ( string.IsNullOrEmpty( text ) ) return "";
			var plain = new string( text.Where( c => !char.IsControl( c ) ).Take( limit ).ToArray() );
			return plain.Trim();
		}

		internal static string EncodeRows( IEnumerable<DrnInventoryRow> rows ) => string.Join( Row, rows.Select( r =>
			string.Join( Field, r.Id, r.Quantity, r.Equipped, Clean( r.Name ), r.Category, (int)r.Actions, r.Slot,
				(int)r.Flags, r.MaxStack, Clean( r.Icon, 256 ), Clean( r.Effects, 256 ), Clean( r.Weapon, 128 ) ) ) );

		/// <summary>Decode rows. Any malformed row rejects the whole page (null).</summary>
		public static IReadOnlyList<DrnInventoryRow> DecodeRows( string raw )
		{
			if ( raw is null || raw.Length > 32768 ) return null;
			if ( raw.Length == 0 ) return Array.Empty<DrnInventoryRow>();
			var list = new List<DrnInventoryRow>();
			foreach ( var line in raw.Split( Row ) )
			{
				var f = line.Split( Field );
				// Ten fields is the first release; the eleventh carries the effect list, the twelfth the weapon prefab.
				if ( f.Length is not (10 or 11 or 12) || !AddonMetadata.ValidId( f[0] ) || !int.TryParse( f[1], out var qty ) || qty <= 0
					|| !int.TryParse( f[2], out var equipped ) || equipped < 0 || equipped > qty
					|| !DrnItemCategories.Valid( f[4] ) || !int.TryParse( f[5], out var actions ) || actions < 0
					|| (f[6].Length > 0 && !DrnEquipmentSlotDefinition.ValidId( f[6] ))
					|| !int.TryParse( f[7], out var flags ) || flags < 0 || !int.TryParse( f[8], out var max ) || max < 0 )
					return null;
				list.Add( new DrnInventoryRow( f[0], qty, equipped, f[3], f[4], (DrnItemActions)actions, f[6],
					(DrnItemFlags)flags, max, f[9], f.Length > 10 ? f[10] : "", f.Length > 11 ? f[11] : "" ) );
				if ( list.Count > MaxPage ) return null;
			}
			return list;
		}

		internal static string EncodeSlots( IEnumerable<DrnEquipmentSlotView> slots ) => string.Join( Row, slots.Select( s =>
			string.Join( Field, s.Slot, (int)s.Kind, s.Visible ? 1 : 0, s.Instance == Guid.Empty ? "" : s.Instance.ToString( "N" ),
				s.Product ?? "", s.Condition, s.MaxCondition, Clean( s.Name ), s.Restricted ? 1 : 0, Clean( s.Effects, 256 ) ) ) );

		public static IReadOnlyList<DrnEquipmentSlotView> DecodeSlots( string raw )
		{
			if ( raw is null || raw.Length > 16384 ) return null;
			if ( raw.Length == 0 ) return Array.Empty<DrnEquipmentSlotView>();
			var list = new List<DrnEquipmentSlotView>();
			foreach ( var line in raw.Split( Row ) )
			{
				var f = line.Split( Field );
				if ( f.Length is not (9 or 10) || !DrnEquipmentSlotDefinition.ValidId( f[0] ) || !int.TryParse( f[1], out var kind )
					|| !Enum.IsDefined( typeof( DrnSlotKind ), kind ) || f[2] is not ("0" or "1") ) return null;
				var instance = Guid.Empty;
				if ( f[3].Length > 0 && (!Guid.TryParseExact( f[3], "N", out instance ) || !AddonMetadata.ValidId( f[4] )) ) return null;
				if ( !int.TryParse( f[5], out var condition ) || !int.TryParse( f[6], out var max ) || condition < 0 || max < 0 ) return null;
				list.Add( new DrnEquipmentSlotView( f[0], (DrnSlotKind)kind, f[2] == "1", instance, f[4], condition, max, f[7], f[8] == "1",
					f.Length > 9 ? f[9] : "" ) );
			}
			return list;
		}

		/// <summary>Only a unique, empty armor slot confirms Unarmored. Missing or unrated is unknown.</summary>
		internal static string ArmorTier( IReadOnlyList<DrnEquipmentSlotView> slots )
		{
			DrnEquipmentSlotView armor = null;
			foreach ( var slot in slots )
			{
				if ( slot.Slot != DrnEquipmentSlotDefinition.Armor ) continue;
				if ( armor is not null || slot.Kind != DrnSlotKind.Armor || slot.Restricted ) return null;
				armor = slot;
			}
			if ( armor is null ) return null;
			if ( armor.Instance == Guid.Empty ) return string.IsNullOrEmpty( armor.Product ) ? "Unarmored" : null;
			if ( string.IsNullOrEmpty( armor.Product ) || string.IsNullOrEmpty( armor.Effects ) ) return null;
			string tier = null;
			foreach ( var part in armor.Effects.Split( ',' ) )
			{
				if ( !part.StartsWith( "tier:", StringComparison.Ordinal ) ) continue;
				if ( tier is not null ) return null;
				tier = part[5..];
			}
			return DrnItemEffects.KnownArmorTier( tier );
		}

		internal static string EncodeUnits( IEnumerable<DrnTrackedUnitView> units ) => string.Join( Row, units.Select( u =>
			string.Join( Field, u.Instance.ToString( "N" ), u.Product, u.Condition, u.MaxCondition ) ) );

		public static IReadOnlyList<DrnTrackedUnitView> DecodeUnits( string raw )
		{
			if ( raw is null || raw.Length > 16384 ) return null;
			if ( raw.Length == 0 ) return Array.Empty<DrnTrackedUnitView>();
			var list = new List<DrnTrackedUnitView>();
			foreach ( var line in raw.Split( Row ) )
			{
				var f = line.Split( Field );
				if ( f.Length != 4 || !Guid.TryParseExact( f[0], "N", out var id ) || !AddonMetadata.ValidId( f[1] )
					|| !int.TryParse( f[2], out var condition ) || !int.TryParse( f[3], out var max ) || condition < 0 || max < 0 )
					return null;
				list.Add( new DrnTrackedUnitView( id, f[1], condition, max ) );
			}
			return list;
		}

		/// <summary>Category IDs present in the complete inventory, comma separated, in presentation order.</summary>
		public static IReadOnlyList<string> DecodeCategories( string raw ) =>
			string.IsNullOrEmpty( raw ) ? Array.Empty<string>()
				: raw.Split( ',' ).Where( DrnItemCategories.Valid ).Distinct( StringComparer.Ordinal ).ToArray();
	}
}
