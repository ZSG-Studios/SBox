#if !SERVER
using DarkRPNext;
public sealed partial class GameManager
{
	/// <summary>
	/// Editor dev session only (<see cref="DrnDevSession.Active"/>): stands in for the dedicated host's garage so the whole
	/// vehicle loop can be played in the editor. A throwaway fleet of three cars lives in memory: list, take out (the car is
	/// cloned from its model's prefab, or <see cref="DevGaragePrefab"/> when set, on clear ground in front of you, owned by you), drive it with Sandbox's own
	/// vehicle, park it (empty, stopped, within <see cref="DevParkReach"/>) and locate it. Never active on a dedicated server,
	/// in a SERVER build or outside the editor. Nothing is stored.
	/// </summary>
	[ConVar( "rp_dev_garage_prefab", Help = "Editor dev session only: a vehicle prefab the test garage takes out for every car. Empty: each car's own." )]
	public static string DevGaragePrefab { get; set; } = "";

	private const float DevParkReach = 256f, DevParkSpeed = 40f;

	private sealed class DevCar
	{
		internal Guid Id;
		internal string ModelId;
		internal GameObject Spawned;
		internal bool Out => Spawned.IsValid() && !Spawned.IsDestroyed;
	}

	private List<DevCar> devFleet;

	private List<DevCar> DevFleet()
	{
		if ( devFleet is not null ) return devFleet;
		// Real catalog IDs when .drnveh packs are mounted, so names and pictures resolve; placeholders otherwise.
		IReadOnlyList<string> ids = VehicleModelCatalog.TryDiscover( out var models, out _ ) && models.Count > 0
			? models.Select( m => m.Id ).ToList()
			: OwnedVehicleModels.All.Select( m => m.Id ).ToList();
		devFleet = new List<DevCar>();
		for ( var i = 0; i < 3; i++ )
			devFleet.Add( new DevCar
			{
				Id = new Guid( 0x64726e00 + i, 0x6465, 0x7600, 0x67, 0x61, 0x72, 0x61, 0x67, 0x65, 0x00, (byte)(i + 1) ),
				ModelId = ids[i % ids.Count],
			} );
		return devFleet;
	}

	/// <summary>Editor dev session only: take a parked car out of the test garage (1-3, default the last), so the Garage page's
	/// "no longer in your garage" note can be seen; reset brings all three back. The page notices on its next list.</summary>
	[ConCmd( "rp_dev_garage_remove", Help = "Editor dev session only: rp_dev_garage_remove [1-3], or reset to restore the test fleet." )]
	public static void DevGarageRemove( string which = "" )
	{
		if ( !DrnDevSession.Active || Current is not { } manager ) { Log.Info( "rp_dev_garage_remove needs the editor dev session (rp_dev_session 1)." ); return; }
		if ( which == "reset" ) { manager.devFleet = null; Log.Info( "Test garage restored: three cars." ); return; }
		var fleet = manager.DevFleet();
		var index = int.TryParse( which, out var n ) ? n - 1 : fleet.Count - 1;
		if ( index < 0 || index >= fleet.Count || fleet[index].Out ) { Log.Info( "Pick a parked car, 1 to " + fleet.Count + "." ); return; }
		fleet.RemoveAt( index );
		Log.Info( $"Removed test car {index + 1}; {fleet.Count} left." );
	}

	private bool TryAnswerDevGarage( string action, string id, Guid request )
	{
		if ( !DrnDevSession.Active || request == Guid.Empty || DevSessionFor( Connection.Local ) is null ) return false;
		var (status, rows) = action switch
		{
			"list" or "active_list" or "parked_list" => ("list", DevGarageRows( action )),
			"park" or "retrieve" => (DevChangeGarage( id, action == "park" ), DevGarageRows( "list" )),
			_ => ("unavailable", ""),
		};
		_ = AnswerDevGarage( request, status, rows );
		return true;
	}

	private static async Task AnswerDevGarage( Guid request, string status, string rows )
	{
		// Reply a moment later, like a network round trip, so the panel shows its pending state first.
		await Task.Delay( 150 );
		if ( !DrnDevSession.Active ) return;
		GarageReply?.Invoke( request, status, rows );
	}

	/// <summary>Rows in the host's format (instanceId:modelId:active|parked), stable across calls.</summary>
	internal string DevGarageRows( string action ) => string.Join( "\n", DevFleet()
		.Where( car => action == "list" || (action == "active_list") == car.Out )
		.Select( car => $"{car.Id:N}:{car.ModelId}:{(car.Out ? "active" : "parked")}" ) );

	private string DevChangeGarage( string id, bool park )
	{
		var car = DevFleet().FirstOrDefault( c => c.Id.ToString( "N" ) == id );
		var pawn = Player.FindLocalPlayer();
		if ( car is null || !pawn.IsValid() || pawn.Health <= 0 ) return "blocked";
		if ( park )
		{
			if ( !car.Out ) return "blocked";
			var root = car.Spawned;
			if ( GarageSeatsTaken( root ) ) return "occupied";
			if ( pawn.WorldPosition.Distance( root.WorldPosition ) > DevParkReach ) return "too_far";
			if ( root.GetComponent<Rigidbody>() is { } body && body.Velocity.Length > DevParkSpeed ) return "moving";
			root.Destroy();
			car.Spawned = null;
			Log.Info( $"[drn.garage dev] parked {car.ModelId}" );
			return "parked";
		}

		if ( car.Out ) return "blocked";
		var path = string.IsNullOrEmpty( DevGaragePrefab ) ? OwnedVehicleModels.Find( car.ModelId )?.Prefab : DevGaragePrefab;
		var prefab = path is null ? null : ResourceLibrary.Get<PrefabFile>( path );
		if ( prefab is null )
		{
			Log.Warning( $"[drn.garage dev] no vehicle prefab for {car.ModelId}: {path}" );
			return "unavailable";
		}
		if ( GarageSpawnPose( Scene, pawn ) is not { } pose ) return "obstructed";
		var go = GameObject.Clone( prefab, new CloneConfig { Transform = pose, StartEnabled = false } );
		go.Name = $"{car.ModelId} (dev garage)";
		go.Flags |= GameObjectFlags.NotSaved;
		Ownable.Set( go, Connection.Local );
		go.Enabled = true;
		go.NetworkSpawn( true, null );
		car.Spawned = go;
		Log.Info( $"[drn.garage dev] took out {car.ModelId} at {pose.Position}" );
		return "retrieved";
	}

	/// <summary>Locate one dev car: direction and native distance, or unavailable when it is in the garage.</summary>
	private bool TryAnswerDevLocation( string id, Guid request )
	{
		if ( !DrnDevSession.Active || request == Guid.Empty || DevSessionFor( Connection.Local ) is null ) return false;
		var car = DevFleet().FirstOrDefault( c => c.Id.ToString( "N" ) == id );
		var pawn = Player.FindLocalPlayer();
		var (direction, distance) = ("", -1);
		if ( car?.Out == true && pawn.IsValid() )
		{
			var delta = car.Spawned.WorldPosition - pawn.WorldPosition;
			distance = (int)MathF.Round( delta.Length );
			direction = distance <= 256 ? "near"
				: MathF.Abs( delta.z ) > delta.WithZ( 0 ).Length ? (delta.z > 0 ? "above" : "below")
				: MathF.Abs( delta.x ) >= MathF.Abs( delta.y ) ? (delta.x > 0 ? "north" : "south")
				: delta.y < 0 ? "east" : "west";
		}
		_ = AnswerDevLocation( request, direction, distance );
		return true;
	}

	private static async Task AnswerDevLocation( Guid request, string direction, int distance )
	{
		await Task.Delay( 150 );
		if ( DrnDevSession.Active ) OwnedLocationReply?.Invoke( request, direction, distance );
	}
}
#endif
