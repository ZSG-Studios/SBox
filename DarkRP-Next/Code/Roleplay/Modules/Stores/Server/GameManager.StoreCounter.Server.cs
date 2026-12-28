using DarkRPNext;

// B-13 / D-24: a player-founded store gets its counter. The owner looks at the floor inside their building and runs
// rp_store_counter. The counter is an ordinary site in the map's store file, with the business id as its site id, so
// Register finds the founded business and also puts its duty site back after a restart. Running it again moves it.
public sealed partial class GameManager
{
	/// <summary>How far the counter may stand from a door of the owner's building.</summary>
	private const float StoreCounterReach = 600f;

	/// <summary>No building bounds are authored, so "inside" means a ceiling over the spot and, from it, a clear line to
	/// one of the owner's doors: that rules out the street and the building next door.</summary>
	private bool CounterUnderRoof( Vector3 floor, Player pawn )
	{
		var from = floor + new Vector3( 0, 0, 8 );
		var roof = Scene.Trace.Ray( from, from + new Vector3( 0, 0, 1000 ) ).IgnoreGameObjectHierarchy( pawn.GameObject )
			// A spawned prop or a player overhead is not a roof.
			.IgnoreDynamic().IgnoreKeyframed().WithoutTags( "player", "removable", "trigger" ).Run();
		return roof.Hit && !roof.HasTag( "sky" );
	}

	private bool CounterSeesDoor( Vector3 floor, Vector3 door, Player pawn )
	{
		var from = floor + new Vector3( 0, 0, 40 );
		var to = door.WithZ( from.z );
		var sight = Scene.Trace.Ray( from, to ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		// A closed door or its frame stops the line just short of the door itself.
		return !sight.Hit || sight.HitPosition.Distance( to ) <= 64f;
	}

	private void StoreCounterOnHost( Connection caller )
	{
		var refusal = StoreActor( caller, out var pawn, out _, out _ );
		if ( refusal != DrnStoreRefusal.None ) { StoreSayReason( caller, refusal ); return; }
		if ( storeMap is null || !EnsureBusinesses() ) { StoreSayReason( caller, DrnStoreRefusal.Unavailable ); return; }
		var eye = pawn.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 300f ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( !hit.Hit || hit.StartedSolid || hit.Normal.z < 0.7f ) { StoreSay( caller, "counterFloor" ); return; }
		if ( !CounterUnderRoof( hit.HitPosition, pawn ) ) { StoreSay( caller, "counterIndoors" ); return; }

		var account = (long)caller.SteamId.Value;
		BusinessRecord business = null;
		DrnStoreKind kind = default;
		var unseen = false;
		string at = null;
		foreach ( var marker in Scene.GetAllComponents<PropertyDoorMarker>() )
		{
			if ( !marker.IsValid() || !marker.Active || marker.WorldPosition.Distance( hit.HitPosition ) > StoreCounterReach
				|| !TryOwnedBusinessPremises( marker.GameObject, account, out var premises ) ) continue;
			if ( !CounterSeesDoor( hit.HitPosition, marker.WorldPosition, pawn ) ) { unseen = true; continue; }
			foreach ( var record in businessBook.All.Where( r => r.Founded && r.Owner == account && (r.Premises == premises || r.Premises is "") ) )
				foreach ( var each in Enum.GetValues<DrnStoreKind>() )
					// The store already in this building wins over one waiting to move in.
					if ( StoreBusiness.TypeId( each ) == record.Type && (business is null || record.Premises == premises) )
						(business, kind, at) = (record, each, premises);
			if ( business is not null && business.Premises == at ) break;
		}
		if ( business is null ) { StoreSay( caller, unseen ? "counterIndoors" : "counterNotYours" ); return; }

		// Its old unit became part of a building: placing the counter moves the business in.
		if ( business.Premises is "" )
		{
			if ( !businessBook.MoveIn( business.Id, account, at ) ) { StoreSay( caller, "counterNotYours" ); return; }
			business = businessBook.Get( business.Id );
		}

		var old = storeConfig.Sites.FirstOrDefault( x => x.Id == business.Id );
		if ( old is null && storeConfig.Sites.Count >= StoreSites.MaxSites ) { StoreSay( caller, "counterFull" ); return; }
		var toward = (pawn.WorldPosition - hit.HitPosition).WithZ( 0 );
		var yaw = toward.Length > 1f ? Rotation.LookAt( toward.Normal ).Yaw() : eye.Rotation.Yaw() + 180f;
		var title = AddonMetadata.Plain( business.Name, 48 ) ? business.Name : DrnStoreRules.KindName( kind );
		var spec = old is null
			? new StoreSiteSpec( business.Id, kind, title, hit.HitPosition, yaw, business.Premises, Array.Empty<string>() )
			: old with { Position = hit.HitPosition, Yaw = yaw, Group = business.Premises };
		var sites = storeConfig.Sites.Where( x => x.Id != business.Id ).Append( spec ).ToArray();
		if ( !TrySaveStoreSites( sites, out var error ) )
		{
			Log.Warning( $"[drn.stores] counter for {business.Id} not saved: {error}" );
			StoreSayReason( caller, DrnStoreRefusal.Unavailable );
			return;
		}
		Log.Info( $"[drn.stores] {caller.SteamId.Value}: placed the counter of {business.Id}" );
		LogStoreEdit( caller, "counter", business.Id );
		StoreSay( caller, "counterPlaced" );
	}
}
