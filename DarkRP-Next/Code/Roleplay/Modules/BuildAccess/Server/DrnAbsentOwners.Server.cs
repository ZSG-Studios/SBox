namespace DarkRPNext;

/// <summary>
/// Host: looks after what an owner who is not connected left behind. What a leaver owns is
/// held by the city until the account returns (BuildLedger); this adds the objects the ledger never saw, and gives the
/// city anything else whose owner can't be found, so only the host and admins reach it. Protection switched off leaves
/// these objects alone.
/// <para>
/// The physgun and hand carry only ask objects that carry a guard, so everything owned gets one (DrnBuildLifetime), and a
/// dropped item or cash is pick-up only from the moment it appears. Bought and account-kept things are never copied, and
/// cleaning up a player's objects leaves what is held for someone else.
/// </para>
/// </summary>
internal sealed class DrnAbsentOwners : GameObjectSystem<DrnAbsentOwners>, ICleanupEvents
{
	private const string OwnedCar = "drn_owned_vehicle";

	private readonly HashSet<GameObject> adopted = new();
	private RealTimeSince sinceSweep = 1000;

	public DrnAbsentOwners( Scene scene ) : base( scene )
	{
		BuildLedger.OwnedUnrecorded = Owned;
		DrnSafeguardBridge.Stored = Stored;
		DrnSafeguardBridge.Absence = Absent;
		DrnWorldPickups.Registered = root => root.GetOrAddComponent<DrnPickupOnly>();
		Listen( Stage.StartUpdate, -10, Cars, "DarkRP owned cars" );
		Listen( Stage.StartUpdate, 10, Sweep, "DarkRP absent owners" );
	}

	// Another account's build with nobody of that account connected. Staff and the host still reach it.
	private static bool Absent( Connection actor, GameObject target ) =>
		BuildLedger.Enabled && actor is { IsHost: false } && target.IsValid() && !Permissions.Has( actor, Permissions.Admin )
		&& BuildLedger.Get( target.Scene )?.OwnerAccount( target.Root ) is { } account && account != (long)actor.SteamId
		&& !Connection.All.Any( c => (long)c.SteamId == account );

	private static IEnumerable<Ownable> Owned( Connection actor )
	{
		var owned = Game.ActiveScene.GetComponentsInChildren<Ownable>( true )
			.Where( item => item.OwnedBy( actor.Id ) && !item.GameObject.FindPlayer().IsValid() ).ToArray();
		foreach ( var item in owned ) Guard( item.GameObject );
		return owned;
	}

	// The same refusal as on a spawned prop: BuildLedger.MayHandle.
	private static void Guard( GameObject go )
	{
		if ( go.IsValid() && go.Root.IsValid() && !DrnCityLock.IsCity( go.Root ) ) go.Root.GetOrAddComponent<DrnBuildLifetime>();
	}

	private static bool Stored( GameObject go ) => go.Root is { } root && (root.Tags.Has( OwnedCar )
		|| root.Components.Get<GarageVehicleMarker>( FindMode.EverythingInSelfAndDescendants ).IsValid()
		|| root.Components.Get<IDrnSafePickup>( FindMode.EverythingInSelfAndDescendants ) is not null);

	// Every frame, so a car is its owner's from the moment it is out. An owned car is not a spawned prop: on the ledger,
	// its owner's shares and hand-over apply as to any build.
	private void Cars()
	{
		if ( !Networking.IsHost || !BuildLedger.Enabled || Scene is null || Scene.IsDestroyed || Scene.IsLoading ) return;
		foreach ( var car in Scene.FindAllWithTag( OwnedCar ).ToArray() )
		{
			if ( car.GetComponent<DrnBuildLifetime>( true ) is not null || car.GetComponent<Ownable>( true ) is not { Owner: { } owner } item ) continue;
			BuildLedger.Get( Scene )?.Register( item, owner );
			Guard( car );
		}
	}

	void ICleanupEvents.OnCleaningUp( CleanupEvent e )
	{
		if ( e?.Client is not { } client || e.Objects is null || !Networking.IsHost ) return;
		var ledger = BuildLedger.Get( Scene );
		e.Objects.RemoveAll( go => go.IsValid()
			&& (adopted.Contains( go ) || ledger?.HeldForAnother( go, (long)client.SteamId ) == true) );
	}

	private void Sweep()
	{
		if ( !Networking.IsHost || sinceSweep < 1 || Scene is null || Scene.IsDestroyed || Scene.IsLoading ) return;
		sinceSweep = 0;
		if ( !BuildLedger.Enabled || Connection.Host is not { } city || Connection.Find( city.Id ) != city ) return;
		var protection = BuildLedger.Get( Scene );
		foreach ( var item in Scene.GetComponentsInChildren<Ownable>( true ).ToArray() )
		{
			if ( item.GameObject.FindPlayer().IsValid() ) continue;
			if ( item.Owner is { } owner )
			{
				// Tool-made objects and the like, which no spawn path guarded.
				if ( !owner.IsHost || protection?.OwnerAccount( item.GameObject ) is not null ) Guard( item.GameObject );
				continue;
			}
			// An unclaimed map root is the city lock's to take, with its tag and physgun guard.
			if ( item.GameObject.IsRoot && item.OwnedBy( Guid.Empty ) && DrnCityLocks.CityPlaced( item.GameObject, protection ) ) continue;
			item.Owner = city;
			adopted.Add( item.GameObject );
			Guard( item.GameObject );
		}
	}
}

/// <summary>Host: a dropped item or cash is picked up with Use. The physgun is for staff and the host.</summary>
[Hide]
public sealed class DrnPickupOnly : Component, IPhysgunEvent
{
	protected override void OnAwake()
	{
		Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned | ComponentFlags.Hidden;
	}

	void IPhysgunEvent.OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
	{
		if ( e.Cancelled || !Networking.IsHost || !BuildLedger.Enabled || e.Grabber is null || e.Grabber.IsHost ) return;
		if ( Permissions.Has( e.Grabber, Permissions.Admin ) ) return;
		e.Cancelled = true;
		DrnBuildRefusals.Send( e.Grabber, DrnBuildRefusal.CityProperty );
	}
}
