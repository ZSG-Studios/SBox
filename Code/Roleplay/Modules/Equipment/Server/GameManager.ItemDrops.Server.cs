using DarkRPNext;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Host side of item dropping (GameManager.ItemDrops.cs). A drop debits single units through the journal's version 4
/// row (receipts derived from the request, so a retry never debits twice), then shows one <see cref="DrnItemDrop"/> with the
/// units actually removed. A pickup claims the drop first, then credits the units in one version 8 row whose receipt is
/// derived from the drop id, so a drop is credited at most once. A despawned drop goes back to the dropper's ready session
/// (same rule); when they are gone the units are logged and lost with the pickup, as with dropped cash.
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
	}

	private void SendItemDropResult( Connection caller, Guid request, DrnItemDropRefusal code, string product, int quantity )
	{
		if ( caller is null || !caller.IsActive ) return;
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
		var drop = DrnItemDrop.Create( Scene, position.Value, product, ItemName( product, products ), item.Model, profile.Account, caller.Id );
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
			if ( removed > 0 ) drop.Publish( removed ); else drop.GameObject.Destroy();
			ProfileUnavailable( caller );
			return;
		}

		if ( removed == 0 )
		{
			drop.GameObject.Destroy();
			SendItemDropResult( caller, request, DrnItemDropRefusal.Unavailable, product, 0 );
			return;
		}
		drop.Publish( removed );
		Log.Info( $"[drn.items] {profile.Account} dropped {product} x{removed} as {drop.DropId:N}" );
		ReconcileEquipment( caller, session, false );
		SendItemDropResult( caller, request, DrnItemDropRefusal.None, product, removed );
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
			.IgnoreGameObjectHierarchy( pawn.GameObject ).WithoutTags( "player", DrnPhysicsSafety.PickupTag, DrnPhysicsSafety.GhostTag ).Run();
		if ( hit.StartedSolid ) return null;
		return hit.Hit ? hit.HitPosition - forward * 12f : eye.Position + forward * ItemDropReach;
	}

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

		drop.Taken = true;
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
			drop.Taken = false;
			Send( DrnItemDropRefusal.Unavailable, product, 0 );
			return;
		}
		Log.Info( $"[drn.items] {before.Account} picked up {product} x{quantity} from {dropId:N} (dropped by {drop.Source})" );
		drop.GameObject.Destroy();
		ReconcileEquipment( caller, session, false );
		Send( DrnItemDropRefusal.None, product, quantity );
	}

	// Prop safety is about to despawn the drop: give the units back to the dropper's ready session, once.
	private void ReturnExpiredDrop( DrnItemDrop drop, string reason )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || !drop.IsValid() || drop.Taken ) return;
		drop.Taken = true;
		var owner = Connection.Find( drop.SourceSession );
		var before = owner is not null && ProfileReady( owner ) ? Accounts.Get( owner.Id ) : null;
		if ( before is null || before.Account != drop.Source || Accounts is not IInventoryCreditSession credits )
		{
			Log.Info( $"[drn.items] item drop {drop.DropId:N} ({drop.Product} x{drop.Quantity}, from {drop.Source}) despawned unclaimed: {reason}" );
			return;
		}
		try
		{
			if ( credits.TryCreditItem( owner.Id, before, drop.Product, drop.Quantity, ItemReceipt( "return", before.Account, drop.DropId ), drop.DropId ) > 0 )
			{
				Log.Info( $"[drn.items] item drop {drop.DropId:N} ({drop.Product} x{drop.Quantity}) returned to {before.Account}: {reason}" );
				if ( sessions.TryGetValue( owner.Id, out var session ) ) ReconcileEquipment( owner, session, false );
			}
			else Log.Info( $"[drn.items] item drop {drop.DropId:N} ({drop.Product} x{drop.Quantity}) could not be returned to {before.Account}: {reason}" );
		}
		catch ( Exception )
		{
			Log.Error( $"Item drop return of {drop.DropId:N} interrupted. Profile recovery required." );
			ProfileUnavailable( owner );
		}
	}
}
