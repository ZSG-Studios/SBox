using DarkRPNext;

/// <summary>
/// Job cars: the vehicles a business parks for its staff (ambulances, police cars, taxis, the courier's truck, the
/// mechanic's van). Medical, Law and Services only name their bays through <see cref="SetJobCarBays"/>; this file parks one
/// car per bay, and takes it back when it is left empty away from the bay or its driver goes off duty. Who may drive and
/// ride is decided on the server (GameManager.JobCars.Server.cs). Nobody owns a job car and nothing about it is saved.
/// Host only; the editor dev session uses it too, without the staff rules.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>
	/// One parking bay. <paramref name="Id"/> is unique within the module; <paramref name="Name"/> and <paramref name="Tag"/>
	/// go on the car's root. An empty prefab must not be passed: a switched-off car has no bay.
	/// </summary>
	internal sealed record DrnJobCarBay( string Id, string Business, string Prefab, Vector3 Position, float Yaw, string Name, string Tag, int ReturnSeconds );

	/// <summary>On every job car's root.</summary>
	internal const string JobCarTag = "drn_job_car";

	private sealed class JobCar
	{
		internal string Module;
		internal DrnJobCarBay Bay;
		internal GameObject Root;
		/// <summary>The account that last drove it out; 0 while it stands empty in its bay.</summary>
		internal long Holder;
		internal double AwaySince = double.NaN;
		internal double RetryAt;
		/// <summary>The module no longer wants this bay: the car goes as soon as it is empty.</summary>
		internal bool Closed;
	}

	private readonly List<JobCar> jobCars = new();
	private double nextJobCars;

	/// <summary>Name the bays of one module; cheap when nothing changed. Bays left out lose their car, unchanged bays keep it.</summary>
	internal void SetJobCarBays( string module, IReadOnlyList<DrnJobCarBay> bays )
	{
		foreach ( var car in jobCars )
			if ( car.Module == module && !bays.Contains( car.Bay ) ) car.Closed = true;
		foreach ( var bay in bays )
			if ( !jobCars.Any( car => !car.Closed && car.Module == module && car.Bay == bay ) )
				jobCars.Add( new JobCar { Module = module, Bay = bay } );
	}

	// Registers the driver rule on the server.
	partial void GuardJobCars();
	partial void JobCarServes( Connection player, string business, ref bool serves );

	// Staff on duty at the car's business. The editor dev session has no businesses, so everyone counts there.
	private bool JobCarStaff( Connection player, string business )
	{
		if ( player is null ) return false;
		var serves = DrnDevSession.Active;
		JobCarServes( player, business, ref serves );
		return serves;
	}

	private static long JobCarAccount( Connection player ) => player is null ? 0 : (long)player.SteamId;

	private static bool JobCarParked( JobCar car ) => car.Root.WorldPosition.Distance( car.Bay.Position ) <= DrnJobCarRules.ParkedRange;

	/// <summary>Staff may drive one job car at a time: not while another one they drove out is still away from its bay.</summary>
	private bool JobCarOneOut( JobCar wanted, Connection player )
	{
		var account = JobCarAccount( player );
		return !jobCars.Any( car => car != wanted && car.Root.IsValid() && car.Holder == account && !JobCarParked( car ) );
	}

	/// <summary>Host, from <see cref="DrnJobCarsSystem"/>: four times a second.</summary>
	internal void AdvanceJobCars()
	{
		var now = RealTime.NowDouble;
		if ( jobCars.Count == 0 || now < nextJobCars ) return;
		nextJobCars = now + 0.25;
		GuardJobCars();
		foreach ( var car in jobCars.ToArray() )
		{
			if ( car.Root.IsValid() )
			{
				if ( JobCarStays( car, now ) ) continue;
				// Players first: destroying a car with someone in it would take them along.
				if ( EmptyJobCar( car.Root ) ) continue;
				car.Root.Destroy();
				car.Root = null;
				car.RetryAt = now + 1;
			}
			if ( car.Closed ) { jobCars.Remove( car ); continue; }
			if ( now < car.RetryAt ) continue;
			if ( !JobCarBayFree( car.Bay ) ) { car.RetryAt = now + 2; continue; }
			car.Holder = 0;
			car.AwaySince = double.NaN;
			car.Root = SpawnJobCar( car.Bay );
			// A missing prefab is not logged every tick.
			if ( !car.Root.IsValid() ) car.RetryAt = now + 30;
		}
	}

	private bool JobCarStays( JobCar car, double now )
	{
		if ( car.Closed ) return false;
		var vehicle = car.Root.GetComponent<FourWheelVehicle>( true );
		var wheel = vehicle.IsValid() && vehicle.Seat.IsValid() ? vehicle.Seat.GetOccupant() : null;
		var driver = wheel.IsValid() ? wheel.Network.Owner : null;
		var driven = JobCarStaff( driver, car.Bay.Business ) && JobCarOneOut( car, driver );
		var riders = car.Root.GetComponentsInChildren<PlayerController>( true ).Where( x => x.IsValid() ).Select( x => x.Network.Owner ).ToArray();
		var parked = JobCarParked( car );
		if ( driven ) car.Holder = JobCarAccount( driver );
		else if ( parked && riders.Length == 0 ) car.Holder = 0;
		if ( driven || parked ) car.AwaySince = double.NaN;
		else if ( double.IsNaN( car.AwaySince ) ) car.AwaySince = now;
		var holderGone = car.Holder != 0 && !Connection.All.Any( x => JobCarAccount( x ) == car.Holder && JobCarStaff( x, car.Bay.Business ) );
		return DrnJobCarRules.Stays( driven, parked, riders.Length > 0, riders.Any( x => JobCarStaff( x, car.Bay.Business ) ), holderGone,
			double.IsNaN( car.AwaySince ) ? 0 : now - car.AwaySince, car.Bay.ReturnSeconds );
	}

	/// <summary>Put every player out of the car. True while someone was still in it, so the caller waits for the next tick.</summary>
	private static bool EmptyJobCar( GameObject root )
	{
		var anyone = false;
		foreach ( var seat in root.GetComponentsInChildren<BaseChair>( true ) )
		{
			var player = seat.GetOccupant();
			if ( !player.IsValid() ) continue;
			anyone = true;
			seat.Eject( player );
		}
		return anyone;
	}

	/// <summary>No player, vehicle or prop stands in the bay. City fixtures and the map itself don't count.</summary>
	private bool JobCarBayFree( DrnJobCarBay bay )
	{
		var along = Rotation.FromYaw( bay.Yaw ).Forward * 70f;
		var middle = bay.Position + Vector3.Up * 50f;
		return !Scene.Trace.Sphere( 45f, middle - along, middle + along ).RunAll().Any( hit =>
		{
			if ( !hit.GameObject.IsValid() ) return false;
			var at = hit.GameObject.Components;
			if ( at.Get<MapInstance>( FindMode.EverythingInSelfAndAncestors ).IsValid() ) return false;
			return at.Get<PlayerController>( FindMode.EverythingInSelfAndAncestors ).IsValid()
				|| at.Get<FourWheelVehicle>( FindMode.EverythingInSelfAndAncestors ).IsValid()
				|| at.Get<Prop>( FindMode.EverythingInSelfAndAncestors ).IsValid();
		} );
	}

	private static GameObject SpawnJobCar( DrnJobCarBay bay )
	{
		GameObject go = null;
		try
		{
			if ( ResourceLibrary.Get<PrefabFile>( bay.Prefab ) is not { } prefab )
			{
				Log.Warning( $"[drn.jobcars] {bay.Name}: prefab not found: {bay.Prefab}" );
				return null;
			}
			go = GameObject.Clone( prefab, new CloneConfig { Transform = new Transform( bay.Position, Rotation.FromYaw( bay.Yaw ) ), StartEnabled = false } );
			go.Name = bay.Name;
			go.Flags |= GameObjectFlags.NotSaved;
			go.Tags.Add( JobCarTag );
			go.Tags.Add( bay.Tag );
			// Prop safety skips "city" roots, so it never ghosts or freezes a city vehicle. Tagged here, not by the city lock:
			// a player's prop the lock reached early must stay under prop safety.
			go.Tags.Add( "city" );
			// Nobody carries a job car off with the physgun (Sandbox's own tag, on the root and each collider). It is not a
			// fixture: moving cars pass through fixtures.
			go.Tags.Add( "physgun_disabled" );
			foreach ( var c in go.Components.GetAll<Collider>( FindMode.EverythingInSelfAndDescendants ) ) c.GameObject.Tags.Add( "physgun_disabled" );
			go.Enabled = true;
			go.NetworkSpawn();
			return go;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.jobcars] {bay.Name} not parked: {error.Message}" );
			if ( go.IsValid() ) go.Destroy();
			return null;
		}
	}
}

namespace DarkRPNext
{
	/// <summary>Routes host frames to the active GameManager's job cars.</summary>
	internal sealed class DrnJobCarsSystem : GameObjectSystem<DrnJobCarsSystem>
	{
		public DrnJobCarsSystem( Scene scene ) : base( scene ) => Listen( Stage.StartUpdate, 4, Advance, "Job cars" );

		private void Advance()
		{
			if ( !Networking.IsHost || Scene.IsEditor ) return;
			try { if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceJobCars(); }
			catch ( Exception e ) { Log.Warning( $"[drn.jobcars] update skipped: {e.Message}" ); }
		}
	}
}
