using DarkRPNext;
using System;
using System.Linq;

// Editor-only market. Use the same bound groups as the page and locks. Keep the test apartment
// for standalone editor scenes without property doors.
public sealed partial class GameManager
{
#if !SERVER
	private const int DevPropertyPrice = 1000;
	private const string DevPropertyTitle = "Dev test apartment";
	private bool devPropertyOwned;
	private sealed record DevDoorTerms( Player Pawn, GameObject Target, string Key, string Group, string Title, int Price );
	private sealed record DevDoorOffer( Guid Code, double At, bool Release, DevDoorTerms Terms );
	private DevDoorOffer devDoorOffer;
	private Connection devMarketOwner;
	private Guid devMarketRecipient;
	private DevProfile devMarketProfile;
	private MapInstance devMarketMap;

	partial void DevPropertyQuoteRequest( Guid token ) => DevQuoteDoor( Rpc.Caller, token, false );
	partial void DevPropertyPurchaseRequest( Guid code ) => DevConfirmDoor( Rpc.Caller, code, false );
	partial void DevPropertyReleaseRequest( Guid token ) => DevQuoteDoor( Rpc.Caller, token, true );
	partial void DevPropertyReleaseConfirm( Guid code ) => DevConfirmDoor( Rpc.Caller, code, true );

	private DevProfile DevMarketSession( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || DevSessionFor( caller ) is not { } dev ||
			Connection.Local is not { } local || !HasLocalRecipient( local.Id ) || (long)local.SteamId <= 0 ) return null;
		var maps = Scene.GetAllComponents<MapInstance>().Where( m => m.IsValid() && m.Active ).Take( 2 ).ToArray();
		var map = maps.Length == 1 ? maps[0] : null;
		if ( !ReferenceEquals( devMarketOwner, local ) || devMarketRecipient != local.Id ||
			!ReferenceEquals( devMarketProfile, dev ) || !ReferenceEquals( devMarketMap, map ) )
		{
			devDoorOffer = null;
			devPropertyOwned = false;
			devMarketOwner = local;
			devMarketRecipient = local.Id;
			devMarketProfile = dev;
			devMarketMap = map;
		}
		return DevPaced( dev ) ? dev : null;
	}

	private PropertyMarketReason ReadDevDoor( DevProfile dev, bool release, out DevDoorTerms terms )
	{
		terms = null;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || !pawn.Active || pawn.Scene != Scene || !(pawn.Health > 0) ||
			!pawn.Controller.IsValid() || !ReferenceEquals( pawn.Network.Owner, Connection.Local ) )
			return PropertyMarketReason.Unavailable;

		var eye = pawn.EyeTransform;
		if ( !(eye.Position.Distance( pawn.WorldPosition ) <= 100) ) return PropertyMarketReason.NotForSale;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110 )
			.IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( hit.Hit && !hit.StartedSolid && hit.GameObject.IsValid() && eye.Position.Distance( hit.HitPosition ) <= 110
			&& DrnPropertyDoors.TryGetSummary( hit.GameObject, out var door ) && door is not null
			&& ReferenceEquals( door.GameObject, hit.GameObject ) && !string.IsNullOrWhiteSpace( door.DoorKey )
			&& !string.IsNullOrWhiteSpace( door.GroupId ) )
		{
			if ( door.Ownership is not (PropertyDoorOwnership.ForSale or PropertyDoorOwnership.Owned) )
				return PropertyMarketReason.NotForSale;
			if ( release && (door.Ownership != PropertyDoorOwnership.Owned || door.OwnerSteamId != (long)Connection.Local.SteamId) )
				return PropertyMarketReason.NotOwner;
			if ( !release && (door.Ownership != PropertyDoorOwnership.ForSale || door.OwnerSteamId != 0) )
				return PropertyMarketReason.Owned;
			var price = release ? DevPropertyDoors.Price( door.GroupId ) : door.Price;
			if ( price <= 0 ) return PropertyMarketReason.NoPrice;
			terms = new( pawn, door.GameObject, door.DoorKey, door.GroupId, door.PropertyTitle, price );
		}
		else
		{
			if ( Scene.GetAllComponents<PropertyDoorMarker>().Any() || Scene.GetAllComponents<PropertyDoorInteraction>().Any()
				|| Scene.GetAllComponents<MapInstance>().Any( m => m.IsValid() && (!m.IsLoaded ||
					string.Equals( m.MapName, DowntownOpenings.MapId, StringComparison.OrdinalIgnoreCase )) ) )
				return PropertyMarketReason.NotForSale;
			if ( release != devPropertyOwned ) return release ? PropertyMarketReason.NotOwner : PropertyMarketReason.Owned;
			terms = new( pawn, null, "", "", DevPropertyTitle, DevPropertyPrice );
		}
		return !release && dev.Wallet < terms.Price ? PropertyMarketReason.Funds : PropertyMarketReason.None;
	}

	private void DevQuoteDoor( Connection caller, Guid token, bool release )
	{
		if ( DevMarketSession( caller, token ) is not { } dev ) return;
		devDoorOffer = null;
		var reason = ReadDevDoor( dev, release, out var terms );
		if ( reason == PropertyMarketReason.None )
			devDoorOffer = new( Guid.NewGuid(), RealTime.NowDouble, release, terms );
		var code = devDoorOffer?.Code ?? Guid.Empty;
		using ( Rpc.FilterInclude( Connection.Local ) )
		{
			if ( release ) ReceivePropertyRelease( Connection.Local.Id, token, code, (terms?.Price ?? 0) / 2, terms?.Title ?? "", (int)reason );
			else ReceivePropertyQuote( Connection.Local.Id, token, code, terms?.Price ?? 0, terms?.Title ?? "", (int)reason );
		}
	}

	private PropertyMarketReason ApplyDevDoor( DevProfile dev, Guid code, bool release, out int refund )
	{
		refund = 0;
		if ( devDoorOffer is not { } offer || offer.Code != code || offer.Release != release )
			return PropertyMarketReason.Stale;
		devDoorOffer = null;
		if ( RealTime.NowDouble - offer.At is not (>= 0 and < 30) ) return PropertyMarketReason.Stale;

		var reason = ReadDevDoor( dev, release, out var current );
		if ( current is null || current != offer.Terms || !ReferenceEquals( current.Target, offer.Terms.Target )
			|| !ReferenceEquals( current.Pawn, offer.Terms.Pawn ) ) return PropertyMarketReason.Stale;
		if ( reason != PropertyMarketReason.None ) return reason;

		if ( current.Target is null ) devPropertyOwned = !release;
		else if ( !DevPropertyDoors.SetOwned( Scene, current.Group, !release ) ) return PropertyMarketReason.Unavailable;
		if ( release ) refund = current.Price / 2;
		dev.Wallet += release ? refund : -current.Price;
		DevPushJob( dev, current.Pawn );
		return PropertyMarketReason.None;
	}

	private void DevConfirmDoor( Connection caller, Guid code, bool release )
	{
		if ( DevMarketSession( caller, code ) is not { } dev ) return;
		var reason = ApplyDevDoor( dev, code, release, out var refund );
		using ( Rpc.FilterInclude( Connection.Local ) )
		{
			if ( release ) ReceivePropertyReleaseResult( Connection.Local.Id, code, reason == PropertyMarketReason.None, refund, (int)reason );
			else ReceivePropertyPurchase( Connection.Local.Id, code, reason == PropertyMarketReason.None, (int)reason );
		}
	}
#endif
}
