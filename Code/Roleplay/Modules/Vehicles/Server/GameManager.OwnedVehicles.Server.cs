using DarkRPNext;

/// <summary>
/// Player-owned cars. An account owns cars by journal (<see cref="OwnedVehicleBook"/>); the garage takes one out by
/// spawning its model's prefab beside the player, and stores it by removing it from the world. Granting a car goes
/// through <see cref="GrantVehicle"/> only (a dealer sale or an admin). Map-placed and admin-bound cars keep the
/// park-in-place rules in GameManager.Garage.Server.cs; both kinds appear in the same garage list.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>Most cars one account may own.</summary>
	internal const int OwnedVehicleLimit = 10;
	/// <summary>Most owned cars one player may have out at once.</summary>
	internal const int OwnedVehiclesOut = 1;
	private const float OwnedParkReach = 256f, OwnedParkSpeed = 40f;

	private readonly Dictionary<long, OwnedVehicleBook> ownedBooks = new();
	private readonly Dictionary<Guid, (long Account, Guid Connection, GameObject Root)> ownedOut = new();

	private OwnedVehicleBook OwnedBook( long account )
	{
		if ( account <= 0 ) return null;
		if ( !ownedBooks.TryGetValue( account, out var book ) ) ownedBooks[account] = book = new OwnedVehicleBook( account );
		if ( !book.Ready && !book.Load( out var error ) )
		{
			Log.Warning( $"[drn.garage] owned vehicles for {account} unreadable: {error}" );
			return null;
		}
		return book;
	}

	/// <summary>
	/// Give an account one car of <paramref name="modelId"/>. The receipt makes a retry safe: the same receipt never adds a
	/// second car. Host only. Stores' car dealer calls this after the buyer has paid.
	/// </summary>
	internal static OwnedVehicleResult GrantVehicle( long account, string modelId, Guid receipt, long actor, out Guid car )
	{
		car = Guid.Empty;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Current is not { } manager ) return OwnedVehicleResult.Failed;
		if ( OwnedVehicleModels.Find( modelId ) is null || VehicleSwitchedOff( modelId ) ) return OwnedVehicleResult.Refused;
		if ( manager.OwnedBook( account ) is not { } book ) return OwnedVehicleResult.Failed;
		// The car id is derived from the receipt, so a repeated grant names the same car.
		car = DerivedCarId( receipt );
		return book.Append( OwnedVehicleKind.Grant, car, modelId, receipt, actor, OwnedVehicleLimit );
	}

	/// <summary>
	/// Read-only check before charging: Applied when <paramref name="modelId"/> is an owned-car model and the account has room,
	/// Refused for an unknown model, Full at the car limit, Failed when the host or the account's book can't be read.
	/// GrantVehicle still decides; a buyer can fill up between the check and the grant.
	/// </summary>
	internal static OwnedVehicleResult CanGrantVehicle( long account, string modelId )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Current is not { } manager ) return OwnedVehicleResult.Failed;
		if ( OwnedVehicleModels.Find( modelId ) is null || VehicleSwitchedOff( modelId ) ) return OwnedVehicleResult.Refused;
		if ( manager.OwnedBook( account ) is not { } book ) return OwnedVehicleResult.Failed;
		return book.Cars.Count >= OwnedVehicleLimit ? OwnedVehicleResult.Full : OwnedVehicleResult.Applied;
	}

	/// <summary>The server owner listed this model in DisabledVehicles: no new grants or sales. Cars already owned stay.</summary>
	internal static bool VehicleSwitchedOff( string modelId ) => RpConfig.Current?.VehicleDisabled( modelId ) == true;

	private static Guid DerivedCarId( Guid receipt )
	{
		var bytes = receipt.ToByteArray();
		bytes[0] ^= 0x5a;
		bytes[15] ^= 0xa5;
		return new Guid( bytes );
	}

	private bool OwnsCar( long account, Guid car ) => OwnedBook( account )?.Cars.ContainsKey( car ) == true;

	private bool OwnedCarOut( Guid car ) =>
		ownedOut.TryGetValue( car, out var entry ) && entry.Root.IsValid() && !entry.Root.IsDestroyed;

	/// <summary>The account's owned cars as garage rows (carId:modelId:active|parked).</summary>
	private IEnumerable<string> OwnedRows( long account ) =>
		OwnedBook( account )?.Cars.Select( c => $"{c.Key:N}:{c.Value}:{(OwnedCarOut( c.Key ) ? "active" : "parked")}" )
		?? Enumerable.Empty<string>();

	/// <summary>
	/// After the map-car garage answered: take out or store an owned car, and add owned cars to the list. Map-car rows for
	/// owned cars that are out are dropped, so a car is never listed twice.
	/// </summary>
	private void OwnedGarage( Connection caller, string action, string id, ref string status, ref string rows )
	{
		SweepOwnedVehicles();
		var account = (long)caller.SteamId;
		if ( action is not ("list" or "park" or "retrieve") || OwnedBook( account ) is null ) return;
		var exact = id?.Length == 32 && Guid.TryParseExact( id, "N", out var car ) && car != Guid.Empty ? car : Guid.Empty;
		if ( action is "park" or "retrieve" )
		{
			if ( exact == Guid.Empty || !OwnsCar( account, exact ) ) return;
			status = ChangeOwned( caller, account, exact, action == "park" );
		}
		else if ( status is not ("list" or "list_more") )
		{
			status = "list";
			rows = "";
		}
		var outRoots = ownedOut.Values.Select( e => e.Root.IsValid() ? e.Root.Id.ToString( "N" ) : "" ).ToHashSet();
		var mapRows = (rows ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries )
			.Where( line => line.Length < 32 || !outRoots.Contains( line[..32] ) );
		rows = string.Join( "\n", OwnedRows( account ).Concat( mapRows ) );
	}

	private string ChangeOwned( Connection caller, long account, Guid car, bool park )
	{
		var player = FindLivePlayer( caller );
		if ( !player.IsValid() || player.Health <= 0 ) return "blocked";
		if ( park )
		{
			if ( !ownedOut.TryGetValue( car, out var entry ) || !OwnedCarOut( car ) ) return "blocked";
			var root = entry.Root;
			if ( GarageSeatsTaken( root ) ) return "occupied";
			var distance = player.WorldPosition.Distance( root.WorldPosition );
			if ( !float.IsFinite( distance ) ) return "blocked";
			if ( distance > OwnedParkReach ) return "too_far";
			if ( root.GetComponent<Rigidbody>() is { } body && !(body.Velocity.Length <= OwnedParkSpeed) ) return "moving";
			root.Destroy();
			ownedOut.Remove( car );
			return "parked";
		}

		if ( OwnedCarOut( car ) ) return "blocked";
		if ( ownedOut.Count( e => e.Value.Account == account && e.Value.Root.IsValid() && !e.Value.Root.IsDestroyed ) >= OwnedVehiclesOut )
			return "one_out";
		var model = OwnedVehicleModels.Find( OwnedBook( account )?.Cars.GetValueOrDefault( car ) );
		var prefab = model is null ? null : ResourceLibrary.Get<PrefabFile>( model.Prefab );
		if ( prefab is null )
		{
			Log.Warning( $"[drn.garage] no prefab for owned car model {model?.Id ?? "?"}" );
			return "unavailable";
		}
		if ( GarageSpawnPose( Scene, player ) is not { } pose ) return "obstructed";
		var go = GameObject.Clone( prefab, new CloneConfig { Transform = pose, StartEnabled = false } );
		if ( go is null ) return "unavailable";
		go.Name = $"{model.Id} ({account})";
		go.Flags |= GameObjectFlags.NotSaved;
		go.Tags.Add( "drn_owned_vehicle" );
		Ownable.Set( go, caller );
		// The prefab's driver seat is a plain chair: the guard keeps it to the owner and those they gave Vehicles.
		go.AddComponent<DrnOwnedCarGuard>().Account = account;
		go.Enabled = true;
		var spawned = false;
		try
		{
			spawned = go.NetworkSpawn( true, null ) && go.IsValid() && !go.IsDestroyed;
			if ( !spawned ) return "unavailable";
			ownedOut[car] = (account, caller.Id, go);
			return "retrieved";
		}
		finally
		{
			if ( !spawned && go.IsValid() && !go.IsDestroyed ) go.Destroy();
		}
	}

	/// <summary>
	/// Store cars whose owner left, and forget cars removed from the world. Cheap; runs on garage use and every few seconds.
	/// A car somebody else is sitting in stays listed as out until it empties, so it can't be taken out twice.
	/// </summary>
	internal void SweepOwnedVehicles()
	{
		foreach ( var (car, entry) in ownedOut.ToArray() )
		{
			var gone = !entry.Root.IsValid() || entry.Root.IsDestroyed;
			var ownerLeft = Connection.Find( entry.Connection ) is not { IsActive: true } owner || (long)owner.SteamId != entry.Account;
			// The owner came back while the car was still occupied: it is theirs again.
			if ( !gone && ownerLeft && Connection.All.FirstOrDefault( c => c.IsActive && (long)c.SteamId == entry.Account ) is { } back )
			{
				Ownable.Set( entry.Root, back );
				ownedOut[car] = (entry.Account, back.Id, entry.Root);
				continue;
			}
			if ( !gone && ownerLeft && !GarageSeatsTaken( entry.Root ) )
			{
				entry.Root.Destroy();
				gone = true;
			}
			if ( gone ) ownedOut.Remove( car );
		}
	}

	/// <summary>Locate an owned car that is out. False when the id isn't an owned car (the map-car path answers then).</summary>
	private bool TryLocateOwned( Connection caller, string id, Guid request )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null || !ProfileReady( caller ) ) return false;
		var account = (long)caller.SteamId;
		if ( request == Guid.Empty || id?.Length != 32 || !Guid.TryParseExact( id, "N", out var car ) || !OwnsCar( account, car ) ) return false;
		var player = FindLivePlayer( caller );
		var (direction, distance) = ("", -1);
		if ( player.IsValid() && OwnedCarOut( car ) )
		{
			var target = ownedOut[car].Root.WorldPosition;
			var found = GarageDirection( player.WorldPosition, target );
			if ( found != "blocked" ) (direction, distance) = (found, (int)MathF.Round( player.WorldPosition.Distance( target ) ));
		}
		using ( Rpc.FilterInclude( caller ) )
			ReceiveOwnedLocation( caller.Id, request, direction, distance );
		return true;
	}

	[ConCmd( "rp_vehicle_grant", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "rp_vehicle_grant <SteamID64> <modelId>. Give a player a car they can take out of their garage. Models: for example drn.hatchback or drn.pickup; a wrong id lists them all." )]
	public static void GrantVehicleCommand( Connection caller, string steamId, string modelId )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller?.IsHost != true ) return;
		if ( !long.TryParse( steamId, out var account ) || account <= 0 )
		{
			Log.Info( "Usage: rp_vehicle_grant <SteamID64> <modelId>" );
			return;
		}
		var result = GrantVehicle( account, modelId, Guid.NewGuid(), (long)caller.SteamId, out var car );
		if ( result == OwnedVehicleResult.Refused && VehicleSwitchedOff( modelId ) )
		{
			Log.Info( $"Not granted: {modelId} is in DisabledVehicles in darkrp/settings.json." );
			return;
		}
		Log.Info( result == OwnedVehicleResult.Applied ? $"Granted {modelId} to {account} (car {car:N})."
			: $"Not granted ({result}). Known models: {string.Join( ", ", OwnedVehicleModels.All.Select( m => m.Id ) )}; limit {OwnedVehicleLimit} per player." );
	}

	[ConCmd( "rp_vehicle_owned", ConVarFlags.Server | ConVarFlags.Admin, Help = "rp_vehicle_owned <SteamID64>. List a player's owned cars." )]
	public static void OwnedVehiclesCommand( Connection caller, string steamId )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller?.IsHost != true || Current is not { } manager ) return;
		if ( !long.TryParse( steamId, out var account ) || manager.OwnedBook( account ) is not { } book )
		{
			Log.Info( "No readable garage for that SteamID64." );
			return;
		}
		Log.Info( book.Cars.Count == 0 ? "Owns no cars."
			: string.Join( "\n", book.Cars.Select( c => $"{c.Key:N} {c.Value} {(manager.OwnedCarOut( c.Key ) ? "out" : "stored")}" ) ) );
	}
}

/// <summary>Stores owned cars whose owner left, every few seconds on the dedicated host.</summary>
internal sealed class OwnedVehicleSweep : GameObjectSystem<OwnedVehicleSweep>
{
	private RealTimeSince sinceSweep;

	public OwnedVehicleSweep( Scene scene ) : base( scene ) => Listen( Stage.StartUpdate, 0, Tick, "Owned vehicle sweep" );

	private void Tick()
	{
		if ( sinceSweep < 3f || !Application.IsDedicatedServer || !Networking.IsHost || Scene.IsEditor ) return;
		sinceSweep = 0;
		if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.SweepOwnedVehicles();
	}
}
