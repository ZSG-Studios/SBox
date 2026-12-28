using DarkRPNext;
using System;
using System.Collections.Generic;
using System.Linq;

// Editor-only stand-in for the dedicated host (see DrnDevSession). Compiled only into non-SERVER builds and
// inert unless DrnDevSession.Active. It answers the host's own requests through the same reply RPCs, codecs
// and client receivers, from a throwaway profile held in memory. Nothing here reads or writes storage.
public sealed partial class GameManager
{
#if !SERVER
	private sealed class DevProfile
	{
		internal readonly Dictionary<string, int> Inventory = new( StringComparer.Ordinal );
		internal readonly Dictionary<string, string> Equipped = new( StringComparer.Ordinal );
		internal long Wallet = 2500, Gross = 150;
		internal int Interval = 300;
		internal string JobEnglish = "Citizen", JobFrench = "Citoyen", JobId = "drn.citizen";
		internal long RoleChange;
		internal readonly Guid Ticket = Guid.NewGuid();
		internal double NextRequest;
		internal DevQuote PurchaseQuote;
		internal DevPaymentQuote PaymentQuote;
		internal long InventoryRevision = 1, EquipmentRevision = 1, LayoutRevision;
		internal readonly HashSet<string> ProtectedItems = new( StringComparer.Ordinal );
		internal DrnLayout Layout;
		internal Guid LastLayoutRequest;
		internal Guid PushedPawn;
		internal long Notice;
	}

	// Test catalogue. Real product IDs so presentation names and icons resolve as they would on a server.
	[SkipHotload]
	private static readonly DrnItemDefinition[] devItems =
	{
		new() { Id = "goods.apple", Category = DrnItemCategories.Consumables, Actions = DrnItemActions.Use | DrnItemActions.Hotbar | DrnItemActions.Discard },
		new() { Id = "goods.water_large", Category = DrnItemCategories.Consumables, Actions = DrnItemActions.Use | DrnItemActions.Hotbar | DrnItemActions.Discard },
		new() { Id = "drn.coffee", Category = DrnItemCategories.Consumables, Actions = DrnItemActions.Use | DrnItemActions.Hotbar | DrnItemActions.Discard },
		new() { Id = "goods.bread", Category = DrnItemCategories.Consumables, Actions = DrnItemActions.Use | DrnItemActions.Hotbar | DrnItemActions.Discard },
		new() { Id = "goods.notebook", Category = DrnItemCategories.Misc, Actions = DrnItemActions.Discard | DrnItemActions.Protect },
		new() { Id = "goods.medkit", Category = DrnItemCategories.Misc, Actions = DrnItemActions.Discard | DrnItemActions.Protect },
		new() { Id = "dev.vest", Category = DrnItemCategories.Armor, Actions = DrnItemActions.Equip | DrnItemActions.Hotbar | DrnItemActions.Discard, Slot = DrnEquipmentSlotDefinition.Armor, ArmorPoints = 50, ArmorTier = "HG1" },
		new() { Id = "dev.mask", Category = DrnItemCategories.Gear, Actions = DrnItemActions.Equip | DrnItemActions.Hotbar | DrnItemActions.Discard, Slot = "special",
			Resistances = new Dictionary<string, int> { ["explosion"] = 40 } },
		// Job gear (project rule): fills the Job equipment slot so it can be seen in the editor.
		new() { Id = "dev.badge", Category = DrnItemCategories.Gear, Actions = DrnItemActions.Equip | DrnItemActions.Hotbar | DrnItemActions.Discard,
			Slot = DrnEquipmentSlotDefinition.Job },
		// Bought weapons are carried, never equipped (no weapon slots): the editor player picks each one up once
		// (DevCarry) and it goes on the hotbar as a w: weapon key.
		new() { Id = "dev.pistol", Category = DrnItemCategories.Weapons, Actions = DrnItemActions.Hotbar | DrnItemActions.Discard,
			WeaponPrefab = "weapons/colt1911/colt1911.prefab" },
		new() { Id = "dev.crowbar", Category = DrnItemCategories.Weapons, Actions = DrnItemActions.Hotbar | DrnItemActions.Discard,
			WeaponPrefab = "weapons/crowbar/crowbar.prefab" },
	};

	private DevProfile devProfile;

	static partial void DevSessionActive( ref bool active ) => active = DrnDevSession.Active;

	private static DrnItemDefinition DevItem( string id ) => devItems.FirstOrDefault( x => x.Id == id );

	// The actor is always the editor's own connection. Any other caller is ignored.
	private DevProfile DevSessionFor( Connection caller )
	{
		if ( !DrnDevSession.Active || !ReferenceEquals( caller ?? Connection.Local, Connection.Local ) || Current != this
			|| !Scene.IsValid() || Scene.IsEditor ) return null;
		if ( devProfile is null )
		{
			devProfile = new DevProfile();
			foreach ( var (id, count) in new[] { ("goods.apple", 5), ("goods.water_large", 2), ("goods.bread", 3),
				("goods.notebook", 1), ("goods.medkit", 2), ("dev.vest", 1), ("dev.mask", 1), ("dev.badge", 1) } )
				devProfile.Inventory[id] = count;
		}
		return devProfile;
	}

	private int DevOwned( DevProfile dev, string id ) => dev.Inventory.TryGetValue( id, out var n ) ? n : 0;
	private bool DevFood( DevProfile dev, string id ) => DevOwned( dev, id ) > 0
		&& (DevItem( id )?.Category == DrnItemCategories.Consumables || DrnConsumables.TryGet( id, out _ ));
	private bool DevGear( DevProfile dev, string id ) => DevOwned( dev, id ) > 0 && DevItem( id ) is { Slot.Length: > 0 };

	/// <summary>Per frame: send the job title, wallet and bank balances once for each new local pawn.</summary>
	internal void DevSessionTick()
	{
		if ( DevSessionFor( Connection.Local ) is not { } dev ) return;
		DevProcessTick( dev );
		var pawn = Player.FindLocalPlayer();
		var account = Connection.Local.SteamId.Value;
		if ( !pawn.IsValid() || pawn.GameObject.Id == dev.PushedPawn || account <= 0 ) return;
		dev.PushedPawn = pawn.GameObject.Id;
		DevBankPush( dev );
		DevApplyArmor( dev, pawn );
		DevSendEquipment( dev, Guid.Empty, "" );
	}

	/// <summary>Sends the job title, wallet and public job for the current dev job, as a host does after spawn or a job change.</summary>
	private void DevPushJob( DevProfile dev, Player pawn )
	{
		var account = Connection.Local.SteamId.Value;
		if ( !pawn.IsValid() || account <= 0 ) return;
		var title = ++dev.Notice;
		var recipient = Connection.Local.Id;
		using ( Rpc.FilterInclude( Connection.Local ) )
		{
			ReceiveOrderedJobTitle( recipient, account, pawn.GameObject.Id, title, dev.RoleChange, dev.JobEnglish, dev.JobFrench );
			ReceiveOrderedHudEconomy( recipient, account, pawn.GameObject.Id, ++dev.Notice, title, dev.Wallet, dev.Gross, dev.Interval );
		}
		pawn.PlayerData?.SetPublicJob( dev.JobId, dev.JobEnglish, dev.JobFrench );
	}

	private static void DevApplyArmor( DevProfile dev, Player pawn )
	{
		if ( !pawn.IsValid() ) return;
		var points = dev.Equipped.TryGetValue( DrnEquipmentSlotDefinition.Armor, out var id ) ? DevItem( id )?.ArmorPoints ?? 0 : 0;
		pawn.Armour = Math.Min( points, pawn.MaxArmour );
	}

	// Owned dev weapon items are carried: pick each prefab up once into the editor player's own bag.
	private void DevCarry( DevProfile dev, PlayerInventory bag )
	{
		foreach ( var item in devItems.Where( x => x.WeaponPrefab.Length > 0 && DevOwned( dev, x.Id ) > 0 ) )
			if ( !DrnShortcuts.Owned( bag, "w:" + item.WeaponPrefab ).IsValid() ) bag.Pickup( item.WeaponPrefab, false );
	}

	private void DevLayout( Connection caller, Guid request, long expected, string operation, int a, int b, string id )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty || id is null || id.Length > 128
			|| operation is not ("read" or "assign" or "clear" or "swap" or "select" or "reset" or "reset-all" or "use")
			|| dev.LastLayoutRequest == request ) return;
		dev.LastLayoutRequest = request;
		var player = Player.FindLocalPlayer();
		var bag = player.IsValid() ? player.GetComponent<PlayerInventory>() : null;
		if ( !bag.IsValid() ) return;
		DevCarry( dev, bag );

		bool Tool( string key ) => bag.HasWeapon<Toolgun>() && DrnShortcuts.Tool( key ) != null;
		bool Eligible( string key ) => key.StartsWith( "w:", StringComparison.Ordinal ) ? DrnShortcuts.Owned( bag, key ).IsValid() :
			key.StartsWith( "i:", StringComparison.Ordinal ) ? DevFood( dev, key[2..] ) :
			key.StartsWith( "g:", StringComparison.Ordinal ) ? DevGear( dev, key[2..] ) : Tool( key );

		if ( dev.Layout is null )
		{
			// Bar 1: held weapons, as a dedicated host seeds a first layout. Bar 2: test items. Bar 3: empty.
			var layout = new DrnLayout();
			var column = 0;
			foreach ( var weapon in bag.Weapons )
			{
				var key = DrnShortcuts.Weapon( weapon );
				if ( key == "" || !Eligible( key ) ) continue;
				layout = layout.Edit( "assign", column, 0, key, Eligible ) ?? layout;
				if ( ++column >= DrnLayout.Width ) break;
			}
			var slot = DrnLayout.Width;
			foreach ( var key in new[] { "i:goods.apple", "i:goods.water_large", "i:goods.bread", "g:dev.vest", "g:dev.mask" } )
				layout = layout.Edit( "assign", slot++, 0, key, Eligible ) ?? layout;
			dev.Layout = layout;
			dev.LayoutRevision = 1;
		}

		void Send( string status )
		{
			var state = dev.Layout;
			var page = ""; var start = 0; var total = 0;
			if ( operation == "read" && b is >= 0 and <= 3 )
			{
				(page, start, total) = DrnBagPage.Read( dev.Inventory, a, id, b, x => DevFood( dev, x ) );
				if ( status == "" && page == "" && start == 0 && total == 0 ) status = "Inventory page empty";
			}
			// Sent with or without a toolgun, as the host does: selecting a tool is how a player gets one.
			var tools = string.Join( "|", Game.TypeLibrary.GetTypes<ToolMode>().Select( t => t.TargetType.Name ).Where( DrnToolPolicy.Allows )
					.GroupBy( n => n, StringComparer.Ordinal ).Where( g => g.Count() == 1 ).Select( g => g.Key ).OrderBy( n => n, StringComparer.Ordinal ) );
			var stock = DrnShortcutStock.Project( state, dev.Inventory, x => DevFood( dev, x ) );
			using ( Rpc.FilterInclude( Connection.Local ) )
				ReceiveLayout( Connection.Local.Id, request, dev.LayoutRevision, state.Encode(), status, page, start, total, tools, stock,
					DevAvailability( dev, bag, state, Tool ) );
		}

		if ( operation == "read" ) { Send( "" ); return; }
		if ( expected != dev.LayoutRevision ) { Send( "Layout changed on another device" ); return; }
		if ( operation == "use" )
		{
			if ( !DrnLayout.Valid( a ) || a / DrnLayout.Width != dev.Layout.Active || dev.Layout[a] != id || !Eligible( id ) )
			{ Send( "Shortcut unavailable" ); return; }
			if ( id.StartsWith( "t:", StringComparison.Ordinal ) && bag.GetWeapon<Toolgun>() is { } gun && gun.IsValid() )
			{
				bag.SwitchWeapon( gun );
				if ( ReferenceEquals( bag.ActiveWeapon, gun ) ) gun.SetToolMode( DrnShortcuts.Tool( id ) );
			}
			if ( id.StartsWith( "i:", StringComparison.Ordinal ) )
			{
				// Survival's dev consume: takes one unit and restores food, water or stamina in memory.
				DevSurvivalConsume( Connection.Local, Guid.NewGuid(), id[2..] );
			}
			if ( id.StartsWith( "g:", StringComparison.Ordinal ) )
			{
				var item = DevItem( id[2..] );
				var status = DevToggle( dev, item.Slot, item.Id, out _ );
				Send( status );
				DevSendEquipment( dev, Guid.Empty, "" );
				return;
			}
			Send( "" ); return;
		}
		var edited = dev.Layout.Edit( operation, a, b, id, Eligible );
		if ( edited is null ) { Send( "Choose an available shortcut" ); return; }
		if ( edited.Encode() == dev.Layout.Encode() ) { Send( "" ); return; }
		dev.Layout = edited;
		dev.LayoutRevision++;
		Send( "Saved" );
	}

	private string DevAvailability( DevProfile dev, PlayerInventory bag, DrnLayout layout, Func<string, bool> tool )
	{
		var chars = new char[DrnLayout.Size];
		for ( var i = 0; i < DrnLayout.Size; i++ )
		{
			var key = layout[i];
			chars[i] = key == "" ? '.'
				: key.StartsWith( "w:", StringComparison.Ordinal ) ? (DrnShortcuts.Owned( bag, key ).IsValid() ? '+' : '-')
				: key.StartsWith( "i:", StringComparison.Ordinal ) ? (DevFood( dev, key[2..] ) ? '+' : '-')
				: key.StartsWith( "g:", StringComparison.Ordinal ) ? (DevItem( key[2..] ) is null ? '?'
					: dev.Equipped.ContainsValue( key[2..] ) ? 'e' : DevGear( dev, key[2..] ) ? '+' : '-')
				: tool( key ) ? '+' : '-';
		}
		return new string( chars );
	}

	// Equip when the slot is free or holds another item; unequip when it already holds this one.
	private string DevToggle( DevProfile dev, string slot, string product, out bool changed )
	{
		changed = false;
		if ( dev.Equipped.TryGetValue( slot, out var current ) && current == product ) return DevUnequip( dev, slot, out changed );
		return DevEquip( dev, slot, product, out changed );
	}

	private string DevEquip( DevProfile dev, string slot, string product, out bool changed )
	{
		changed = false;
		if ( DrnEquipmentSlotDefinition.Retired( slot ) ) return DrnEquipmentSlotDefinition.WeaponsCarried;
		if ( DrnEquipmentSlotDefinition.BuiltIn.All( x => x.Id != slot ) ) return "Unknown equipment slot";
		if ( DevOwned( dev, product ) <= 0 ) return "Item not owned";
		if ( DevItem( product ) is { WeaponPrefab.Length: > 0 } ) return DrnEquipmentSlotDefinition.WeaponsCarried;
		if ( DevItem( product ) is not { } item || item.Slot != slot ) return "Item does not fit this slot";
		foreach ( var other in dev.Equipped.Where( x => x.Value == product && x.Key != slot ).Select( x => x.Key ).ToArray() )
			dev.Equipped.Remove( other );
		dev.Equipped[slot] = product;
		changed = true;
		dev.EquipmentRevision++;
		dev.InventoryRevision++;
		DevApplyArmor( dev, Player.FindLocalPlayer() );
		return "Equipped";
	}

	private string DevUnequip( DevProfile dev, string slot, out bool changed )
	{
		changed = dev.Equipped.Remove( slot );
		if ( !changed ) return "";
		dev.EquipmentRevision++;
		dev.InventoryRevision++;
		DevApplyArmor( dev, Player.FindLocalPlayer() );
		return "Unequipped";
	}

	private void DevBrowse( Connection caller, Guid request, int offset, int count, string query, string category, int sort )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty || offset < 0 ) return;
		count = Math.Clamp( count, 1, InventoryBrowseMax );
		DrnInventoryRow Row( KeyValuePair<string, int> pair )
		{
			var item = DevItem( pair.Key );
			var equipped = dev.Equipped.ContainsValue( pair.Key ) ? 1 : 0;
			return new DrnInventoryRow( pair.Key, pair.Value, equipped,
				devProducts.FirstOrDefault( p => p.Id == pair.Key )?.English ?? "", item?.Category ?? DrnItemCategories.Misc,
				item?.Actions ?? (DrnItemActions.Discard | DrnItemActions.Protect), item?.Slot ?? "",
				(DevFood( dev, pair.Key ) ? DrnItemFlags.Usable : DrnItemFlags.None) | (DevFavorites.Contains( pair.Key ) ? DrnItemFlags.Favorite : DrnItemFlags.None) |
					(dev.ProtectedItems.Contains( pair.Key ) ? DrnItemFlags.Protected : DrnItemFlags.None), 0, "", DrnItemEffects.Encode( item ), item?.WeaponPrefab ?? "" );
		}
		var all = dev.Inventory.Where( x => x.Value > 0 ).Select( Row ).ToArray();
		var term = query?.Trim() ?? "";
		IEnumerable<DrnInventoryRow> rows = all.Where( r => term == "" || r.Id.Contains( term, StringComparison.OrdinalIgnoreCase )
			|| r.Id.Replace( '_', ' ' ).Contains( term, StringComparison.OrdinalIgnoreCase )
			|| r.Name.Contains( term, StringComparison.OrdinalIgnoreCase ) );
		var categories = string.Join( ",", DrnItemCategories.All.Where( c => all.Any( r => r.Category == c ) ) );
		if ( !DrnInventoryFilters.Valid( category ) )
		{
			using ( Rpc.FilterInclude( Connection.Local ) )
				ReceiveInventoryBrowse( Connection.Local.Id, request, dev.InventoryRevision, offset, 0, "", categories, "Unknown category" );
			return;
		}
		rows = rows.Where( r => DrnInventoryFilters.Matches( r, category ) );
		// Same order as the host (HandleInventoryBrowse): display name, then id.
		static string SortName( DrnInventoryRow r ) => r.Name.Length > 0 ? r.Name : r.Id[(r.Id.IndexOf( '.' ) + 1)..].Replace( '_', ' ' );
		rows = (DrnInventorySort)sort switch
		{
			DrnInventorySort.QuantityDescending => rows.OrderByDescending( r => r.Quantity ).ThenBy( r => r.Id, StringComparer.Ordinal ),
			DrnInventorySort.Category => rows.OrderBy( r => DrnItemCategories.All.ToList().IndexOf( r.Category ) )
				.ThenBy( SortName, StringComparer.OrdinalIgnoreCase ).ThenBy( r => r.Id, StringComparer.Ordinal ),
			DrnInventorySort.Id => rows.OrderBy( r => r.Id, StringComparer.Ordinal ),
			_ => rows.OrderBy( SortName, StringComparer.OrdinalIgnoreCase ).ThenBy( r => r.Id, StringComparer.Ordinal ),
		};
		var list = rows.ToArray();
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveInventoryBrowse( Connection.Local.Id, request, dev.InventoryRevision, offset, list.Length,
				DrnInventoryWire.EncodeRows( list.Skip( offset ).Take( count ) ), categories, "" );
	}

	private void DevEquipment( Connection caller, Guid request, long expected, string operation, string slot, string product )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;
		var status = "";
		if ( operation is not ("read" or "equip" or "unequip") ) return;
		var changed = false;
		var alreadyEquipped = operation == "equip" && dev.Equipped.ContainsValue( product );
		if ( operation != "read" && expected != dev.EquipmentRevision ) status = "Equipment changed · Review and try again";
		else if ( operation == "equip" ) status = DevEquip( dev, slot, product, out changed );
		else if ( operation == "unequip" ) status = DevUnequip( dev, slot, out changed );
		DevSendEquipment( dev, request, status );
		if ( !changed || alreadyEquipped || dev.Layout is null ) return;
		var player = Player.FindLocalPlayer();
		var bag = player.IsValid() ? player.GetComponent<PlayerInventory>() : null;
		if ( !bag.IsValid() ) return;
		bool Tool( string key ) => bag.HasWeapon<Toolgun>() && DrnShortcuts.Tool( key ) != null;
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveLayoutAvailability( Connection.Local.Id, dev.LayoutRevision, DevAvailability( dev, bag, dev.Layout, Tool ) );
	}

	private void DevSendEquipment( DevProfile dev, Guid request, string status )
	{
		var slots = DrnEquipmentSlotDefinition.BuiltIn.OrderBy( s => s.Order ).Select( s =>
		{
			var product = dev.Equipped.TryGetValue( s.Id, out var p ) ? p : "";
			var item = product == "" ? null : DevItem( product );
			var eligible = s.AlwaysVisible || dev.Inventory.Keys.Any( k => DevItem( k )?.Slot == s.Id );
			var max = item?.ArmorPoints ?? 0;
			return new DrnEquipmentSlotView( s.Id, s.Kind, eligible, item is null ? Guid.Empty : DevUnit( product ), product,
				max, max, "", false, DrnItemEffects.Encode( item ) );
		} ).ToArray();
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveEquipment( Connection.Local.Id, request, dev.EquipmentRevision, DrnInventoryWire.EncodeSlots( slots ), "", status );
	}

	// A stable unit identity per test product, so the UI sees the same instance across replies.
	private static Guid DevUnit( string product )
	{
		var bytes = new byte[16];
		var hash = product.GetHashCode( StringComparison.Ordinal );
		BitConverter.GetBytes( hash ).CopyTo( bytes, 0 );
		BitConverter.GetBytes( product.Length ).CopyTo( bytes, 4 );
		bytes[15] = 0xD5;
		return new Guid( bytes );
	}
#endif
}

#if !SERVER
namespace DarkRPNext
{
	/// <summary>Drives the editor dev session's per-frame pushes. Does nothing unless DrnDevSession.Active.</summary>
	internal sealed class DrnDevSessionSystem : GameObjectSystem
	{
		public DrnDevSessionSystem( Scene scene ) : base( scene ) =>
			Listen( Stage.StartUpdate, 0, Tick, "DarkRP Next dev session" );

		private void Tick()
		{
			if ( !DrnDevSession.Active || Scene.IsEditor ) return;
			try { GameManager.Current?.DevSessionTick(); }
			catch ( Exception error ) { Log.Warning( $"Dev session: {error.Message}" ); }
		}
	}
}
#endif
