using DarkRPNext;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Host side of item dropping (GameManager.ItemDrops.cs). A drop debits single units through the journal's version 4
/// row (receipts derived from the request, so a retry never debits twice), then shows one <see cref="DrnItemDrop"/> with the
/// units actually removed. A pickup claims the drop first, then credits the units in one version 8 row whose receipt is
/// derived from the drop id, so an account is credited for a drop at most once. Every drop is saved (DrnItemReturnStore)
/// until its units are in a profile: a despawned or removed drop goes back to the dropper at once when they are ready,
/// and one lost to a restart or map change, or whose dropper has left, goes back on their next join.
/// Weapons need no extra step: Equipment's weapon sync takes a dropped weapon item out of the hands and gives a picked-up one.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>Seconds between drop or pickup requests from one player.</summary>
	private const double ItemDropInterval = 0.5;
	/// <summary>Most of one player's drops on the ground at once.</summary>
	private const int ItemDropsPerPlayer = 8;
	/// <summary>Most player drops on the ground on the server.</summary>
	private const int ItemDropsServer = 256;
	/// <summary>Most of one account's drop records saved at once (a record fits about 40).</summary>
	private const int ItemDropsSaved = 32;
	/// <summary>How far in front of the eyes a drop lands, and how close a pickup must be.</summary>
	private const float ItemDropReach = 64f, ItemPickupReach = 150f;

	private readonly Dictionary<Guid, double> itemDropNext = new();
	private static bool itemDropHooked;

	private static Guid ItemReceipt( string kind, long account, Guid id, int index = 0 ) =>
		new( SHA256.HashData( Encoding.UTF8.GetBytes( $"{kind}/{account:X16}/{id:N}/{index}" ) )[..16] );

	// Server owners can turn dropping off with the module switch "ItemDrops" (unknown to an older config: on).
	private static bool ItemDropsOn( RpSettings settings ) => settings is not null && settings.Enabled( "Characters" )
		&& settings.Enabled( "Inventory" ) && (!settings.TryGetModule( "ItemDrops", out var on ) || on);

	private bool BeginItemDropRequest( Connection caller, out Session session, out Player pawn, out DrnItemDropRefusal refusal )
	{
		session = null;
		pawn = null;
		refusal = DrnItemDropRefusal.Unavailable;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || caller is null || !ProfileReady( caller )
			|| !sessions.TryGetValue( caller.Id, out session ) ) return false;
		HookItemDrops();
		var now = Time.NowDouble;
		if ( itemDropNext.TryGetValue( caller.Id, out var next ) && now < next ) { refusal = DrnItemDropRefusal.Busy; return false; }
		itemDropNext[caller.Id] = now + ItemDropInterval;
		if ( !RpConfig.EnsureLoaded() || !ItemDropsOn( RpConfig.Current ) ) { refusal = DrnItemDropRefusal.Disabled; return false; }
		pawn = LivePawn( caller );
		if ( pawn is null ) { refusal = DrnItemDropRefusal.NoRoom; return false; }
		refusal = DrnItemDropRefusal.None;
		return true;
	}

	private void HookItemDrops()
	{
		if ( itemDropHooked ) return;
		itemDropHooked = true;
		DrnItemDrop.Expired += ( drop, reason ) => Current?.ReturnExpiredDrop( drop, reason );
		DrnItemDrop.Removed += drop => Current?.ReturnRemovedDrop( drop );
	}

	partial void LogItemDrop( Connection caller, DrnItemDropRefusal code, string product, int quantity );
	private void SendItemDropResult( Connection caller, Guid request, DrnItemDropRefusal code, string product, int quantity )
	{
		if ( caller is null || !caller.IsActive ) return;
		LogItemDrop( caller, code, product, quantity );
		using ( Rpc.FilterInclude( caller ) )
			ReceiveItemDropResult( caller.Id, request, (int)code, product ?? "", quantity );
	}

	private void HandleItemDrop( Connection caller, Guid request, string product, int quantity, bool held )
	{
		if ( request == Guid.Empty ) return;
		if ( !BeginItemDropRequest( caller, out var session, out var pawn, out var refusal ) )
		{
			if ( refusal != DrnItemDropRefusal.Unavailable ) SendItemDropResult( caller, request, refusal, product, 0 );
			return;
		}
		var settings = RpConfig.Current;
		var profile = Accounts.Get( caller.Id );

		// The drop key names no product: the held weapon must be one this player's owned item gave them.
		if ( held )
		{
			var active = pawn.GetComponent<PlayerInventory>()?.ActiveWeapon;
			product = active.IsValid() ? session.GrantedWeapons?.FirstOrDefault( x => ReferenceEquals( x.Value, active ) ).Key : null;
			quantity = 1;
			if ( product is null ) { SendItemDropResult( caller, request, DrnItemDropRefusal.NotDroppable, "", 0 ); return; }
		}

		refusal = DropRefusal( caller, session, profile, settings, product, quantity );
		var position = refusal == DrnItemDropRefusal.None ? DropPoint( pawn ) : null;
		if ( refusal == DrnItemDropRefusal.None && position is null ) refusal = DrnItemDropRefusal.NoRoom;
		if ( refusal != DrnItemDropRefusal.None ) { SendItemDropResult( caller, request, refusal, product, 0 ); return; }

		ProductCatalog products = null;
		try { ShopStartup.Get( Scene )?.TryGetApprovedProducts( out products ); } catch ( Exception ) { products = null; }
		var item = ItemFor( session, profile, product );
		var drop = DrnItemDrop.Create( Scene, position.Value, product, ItemName( product, products ),
			item.Model.Length > 0 ? item.Model : DrnItemModels.Held( item.WeaponPrefab ), profile.Account, caller.Id );
		if ( drop is null ) { SendItemDropResult( caller, request, DrnItemDropRefusal.Unavailable, product, 0 ); return; }

		var removed = 0;
		try
		{
			for ( var i = 0; i < quantity; i++ )
			{
				var before = Accounts.Get( caller.Id );
				if ( Accounts is not IInventoryDebitSession debits || before is null ) break;
				if ( debits.TryDebitItem( caller.Id, before, product, ItemReceipt( "drop", before.Account, request, i ) ) <= 0 ) break;
				removed++;
			}
		}
		catch ( Exception )
		{
			Log.Error( "Item drop interrupted. Profile recovery required." );
			// Units already debited are shown, never lost; the profile reloads on reconnect.
			if ( removed > 0 ) SaveAndPublish( drop, profile.Account, product, removed ); else drop.GameObject.Destroy();
			ProfileUnavailable( caller );
			return;
		}

		if ( removed == 0 )
		{
			drop.GameObject.Destroy();
			SendItemDropResult( caller, request, DrnItemDropRefusal.Unavailable, product, 0 );
			return;
		}
		SaveAndPublish( drop, profile.Account, product, removed );
		Log.Info( $"[drn.items] {profile.Account} dropped {product} x{removed} as {drop.DropId:N}" );
		ReconcileEquipment( caller, session, false );
		SendItemDropResult( caller, request, DrnItemDropRefusal.None, product, removed );
	}

	// Saved before it is shown: from here on nothing that destroys the drop loses the units.
	private static void SaveAndPublish( DrnItemDrop drop, long account, string product, int quantity )
	{
		if ( !DrnItemReturnStore.Add( account, new( drop.DropId, product, quantity ) ) )
			Log.Error( $"Item drop {drop.DropId:N} ({product} x{quantity}, from {account}) could not be saved." );
		drop.Publish( quantity );
	}

	private DrnItemDropRefusal DropRefusal( Connection caller, Session session, Profile profile, RpSettings settings, string product, int quantity )
	{
		if ( profile is null ) return DrnItemDropRefusal.Unavailable;
		if ( quantity is < 1 or > ItemDropMaxQuantity || !Purchase.ValidProduct( product ) || !AddonMetadata.ValidId( product ) )
			return DrnItemDropRefusal.NotOwned;
		var heldUnits = profile.Inventory.GetValueOrDefault( product );
		if ( heldUnits < quantity || heldUnits - EquippedUnits( caller, product ) < quantity ) return DrnItemDropRefusal.NotOwned;
		var item = ItemFor( session, profile, product );
		// Per-item block: items that can't be discarded (job gear) can't be dropped either; same for the server's list
		// and the player's own discard lock.
		if ( (item.Actions & DrnItemActions.Discard) == 0 || !settings.CanDiscardProduct( product )
			|| session.ProtectedDiscards?.Contains( product ) == true ) return DrnItemDropRefusal.NotDroppable;
		var mine = 0;
		var all = 0;
		foreach ( var other in Scene.GetAll<DrnItemDrop>() )
		{
			if ( !other.IsValid() || other.Taken ) continue;
			all++;
			if ( other.Source == profile.Account ) mine++;
		}
		if ( mine >= ItemDropsPerPlayer || all >= ItemDropsServer ) return DrnItemDropRefusal.TooMany;
		// A drop must be saved to be made, and what is already owed must be paid before the list grows without end.
		if ( !DrnItemReturnStore.TryFor( profile.Account, out var saved ) ) return DrnItemDropRefusal.Unavailable;
		if ( saved.Count >= ItemDropsSaved ) return DrnItemDropRefusal.TooMany;
		return DrnItemDropRefusal.None;
	}

	// In front of the eyes, short of any wall; null when the eyes are inside something.
	private Vector3? DropPoint( Player pawn )
	{
		var eye = pawn.EyeTransform;
		if ( !(eye.Position.Distance( pawn.WorldPosition ) <= 100) ) return null;
		var forward = eye.Forward.WithZ( 0 );
		forward = forward.Length < 0.1f ? pawn.WorldRotation.Forward : forward.Normal;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + forward * ItemDropReach )
			.IgnoreGameObjectHierarchy( pawn.GameObject ).WithoutTags( "player", DrnWorldPickups.PickupTag, DrnWorldPickups.GhostTag ).Run();
		if ( hit.StartedSolid ) return null;
		return hit.Hit ? hit.HitPosition - forward * 12f : eye.Position + forward * ItemDropReach;
	}

	partial void LogItemPickup( Connection caller, long from, string product, int quantity, Vector3 at );

	private void HandleItemPickup( Connection caller, Guid dropId )
	{
		if ( dropId == Guid.Empty ) return;
		void Send( DrnItemDropRefusal code, string product, int quantity )
		{
			if ( caller is null || !caller.IsActive ) return;
			using ( Rpc.FilterInclude( caller ) ) ReceiveItemPickupResult( caller.Id, dropId, (int)code, product ?? "", quantity );
		}
		if ( !BeginItemDropRequest( caller, out var session, out var pawn, out var refusal ) )
		{
			if ( refusal != DrnItemDropRefusal.Unavailable ) Send( refusal, "", 0 );
			return;
		}
		var drop = DrnItemDrop.Find( Scene, dropId );
		if ( drop is null || !(pawn.WorldPosition.Distance( drop.WorldPosition ) <= ItemPickupReach) )
		{
			Send( DrnItemDropRefusal.Gone, drop?.Product, 0 );
			return;
		}
		var product = drop.Product;
		var quantity = drop.Quantity;
		var before = Accounts.Get( caller.Id );
		if ( Accounts is not IInventoryCreditSession credits || before is null || !Purchase.ValidProduct( product )
			|| quantity is < 1 or > ProfileJournal.MaxItemCredit )
		{
			Send( DrnItemDropRefusal.Unavailable, product, 0 );
			return;
		}

		if ( !DrnInventoryRoom.Fits( before, RpConfig.Current, product, quantity ) )
		{
			Send( DrnItemDropRefusal.InventoryFull, product, 0 );
			return;
		}

		drop.Taken = true;
		var owed = new DrnItemReturnStore.Owed( dropId, product, quantity );
		// Saved first, so a restart or a cut-off write leaves the units owed to the player picking them up.
		if ( !HandOver( drop.Source, before.Account, owed ) )
		{
			drop.Taken = false;
			Send( DrnItemDropRefusal.Unavailable, product, 0 );
			return;
		}
		int sequence;
		try { sequence = credits.TryCreditItem( caller.Id, before, product, quantity, ItemReceipt( "pickup", 0, dropId ), dropId ); }
		catch ( Exception )
		{
			// The credit may have committed: keep the claim, remove the drop, recover the profile.
			Log.Error( $"Item pickup of {dropId:N} interrupted. Profile recovery required." );
			drop.GameObject.Destroy();
			ProfileUnavailable( caller );
			return;
		}
		if ( sequence <= 0 )
		{
			if ( HandBack( drop.Source, before.Account, dropId ) ) drop.Taken = false;
			// The picker is still recorded as owed, so the drop can't stay for someone else to take.
			else drop.GameObject.Destroy();
			Send( DrnItemDropRefusal.Unavailable, product, 0 );
			return;
		}
		Settle( drop.Source, before.Account, dropId );
		Log.Info( $"[drn.items] {before.Account} picked up {product} x{quantity} from {dropId:N} (dropped by {drop.Source})" );
		LogItemPickup( caller, drop.Source, product, quantity, drop.WorldPosition );
		drop.GameObject.Destroy();
		ReconcileEquipment( caller, session, false );
		Send( DrnItemDropRefusal.None, product, quantity );
	}

	// The record of a drop in hand moves to the picker: mark the dropper's first, so only one of them can be paid.
	private bool HandOver( long source, long picker, DrnItemReturnStore.Owed owed )
	{
		// A dev-session drop came from no account.
		if ( source <= 0 || source == picker ) return true;
		if ( !DrnItemReturnStore.Claim( source, owed.Drop, picker ) ) return false;
		if ( DrnItemReturnStore.Add( picker, owed ) ) return true;
		DrnItemReturnStore.Claim( source, owed.Drop, 0 );
		return false;
	}

	// The pickup was refused: the drop is the dropper's again. False when the picker's record can't be taken back.
	private bool HandBack( long source, long picker, Guid drop )
	{
		if ( source <= 0 || source == picker ) return true;
		if ( !DrnItemReturnStore.Remove( picker, drop ) ) return false;
		DrnItemReturnStore.Claim( source, drop, 0 );
		return true;
	}

	private void Settle( long source, long picker, Guid drop )
	{
		if ( source <= 0 ) return;
		DrnItemReturnStore.Remove( picker, drop );
		if ( source != picker ) DrnItemReturnStore.Remove( source, drop );
	}

	// Pickup handling is about to despawn the drop.
	private void ReturnExpiredDrop( DrnItemDrop drop, string reason )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || !drop.IsValid() || drop.Taken ) return;
		drop.Taken = true;
		ReturnToDropper( drop.Source, new( drop.DropId, drop.Product, drop.Quantity ), reason );
	}

	// Something else destroyed it (remover, admin cleanup). A scene being torn down keeps the record for the next join.
	private void ReturnRemovedDrop( DrnItemDrop drop )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || drop.Taken ) return;
		drop.Taken = true;
		ReturnToDropper( drop.Source, new( drop.DropId, drop.Product, drop.Quantity ), "removed" );
	}

	// The record stays saved until the units are in a profile, so a dropper who has left gets them on their next join.
	private void ReturnToDropper( long source, DrnItemReturnStore.Owed owed, string reason )
	{
		if ( source <= 0 ) return;
		if ( !DrnItemReturnStore.Add( source, owed ) )
			Log.Error( $"Item drop {owed.Drop:N} ({owed.Product} x{owed.Quantity}, from {source}) is gone and could not be saved as owed." );
		Log.Info( $"[drn.items] item drop {owed.Drop:N} ({owed.Product} x{owed.Quantity}) is owed to {source}: {reason}" );
		PayOnline( source, owed );
	}

	// By account, not by the session that dropped it: the player may have reconnected since.
	private void PayOnline( long account, DrnItemReturnStore.Owed owed )
	{
		var owner = Connection.All.FirstOrDefault( x => x.IsActive && x.SteamId.Value == account && ProfileReady( x ) );
		if ( owner is not null && CreditItemReturn( owner, owed ) && sessions.TryGetValue( owner.Id, out var session ) )
			ReconcileEquipment( owner, session, false );
	}

	// Pay what this player's earlier drops still owe them. Spawning reconciles equipment afterwards.
	partial void JoinItemDrops( Connection owner )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( owner ) ) return;
		var account = owner.SteamId.Value;
		var lying = Scene.GetAll<DrnItemDrop>().Where( x => x.IsValid() && !x.Taken ).Select( x => x.DropId ).ToHashSet();
		foreach ( var owed in DrnItemReturnStore.For( account ) )
		{
			if ( !ProfileReady( owner ) ) return;
			// Still on the ground: not owed yet.
			if ( lying.Contains( owed.Drop ) ) continue;
			if ( owed.Claimant == 0 || owed.Claimant == account )
			{
				CreditItemReturn( owner, owed );
				continue;
			}
			// A pickup was cut off: the units are the picker's.
			var theirs = owed with { Claimant = 0 };
			if ( !DrnItemReturnStore.Add( owed.Claimant, theirs ) ) continue;
			DrnItemReturnStore.Remove( account, owed.Drop );
			PayOnline( owed.Claimant, theirs );
		}
	}

	// One receipt per drop, the same as its pickup's, so an account is credited for a drop at most once.
	private bool CreditItemReturn( Connection owner, DrnItemReturnStore.Owed owed )
	{
		var before = Accounts.Get( owner.Id );
		if ( before is null || Accounts is not IInventoryCreditSession credits ) return false;
		try
		{
			var receipt = ItemReceipt( "pickup", 0, owed.Drop );
			// Over the owner's limits the units stay owed for a later join. Units already written are still cleared.
			if ( RpConfig.EnsureLoaded() && !DrnInventoryRoom.Fits( before, RpConfig.Current, owed.Product, owed.Quantity ) )
			{
				if ( credits.HoldsItemReceipt( owner.Id, before, receipt ) ) DrnItemReturnStore.Remove( before.Account, owed.Drop );
				return false;
			}
			if ( credits.TryCreditItem( owner.Id, before, owed.Product, owed.Quantity, receipt, owed.Drop ) <= 0 )
			{
				// Written before, by a pickup or return that was cut off: nothing is owed any more.
				if ( credits.HoldsItemReceipt( owner.Id, before, receipt ) ) DrnItemReturnStore.Remove( before.Account, owed.Drop );
				else Log.Info( $"[drn.items] item drop {owed.Drop:N} ({owed.Product} x{owed.Quantity}) not credited to {before.Account}" );
				return false;
			}
		}
		catch ( Exception )
		{
			Log.Error( $"Item drop return of {owed.Drop:N} interrupted. Profile recovery required." );
			ProfileUnavailable( owner );
			return false;
		}
		DrnItemReturnStore.Remove( before.Account, owed.Drop );
		Log.Info( $"[drn.items] item drop {owed.Drop:N} ({owed.Product} x{owed.Quantity}) returned to {before.Account}" );
		return true;
	}
}
