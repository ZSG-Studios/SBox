// Station ambulances drive for on-duty EMS staff only (Medical 34d23be on Vehicles' driver check 88c0c60). The check and
// the core that applies it are engine-bound, so both are pinned as source: the tag is on the ambulance's root, the check
// asks Serving (on duty with Serve at the car's business; Vehicles' job cars), and the core ejects a driver who fails or throws.
static class DriverChecks
{
	static string Read( string file ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", file ) ).ReplaceLineEndings( "\n" );

	static string Body( string src, string start )
	{
		var a = src.IndexOf( start, StringComparison.Ordinal );
		if ( a < 0 ) return "";
		var b = src.IndexOf( "\n\t}", a, StringComparison.Ordinal );
		return b < 0 ? src[a..] : src[a..b];
	}

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var i = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		var backend = Read( "MedicalBackend.Server.cs" );
		var flow = Read( "GameManager.Medical.Flow.cs" );
		var core = Read( "DrnDriverChecks.Server.cs" );
		var cars = Read( "GameManager.JobCars.cs" );
		var rule = Read( "GameManager.JobCars.Server.cs" );
		check( flow.Contains( "internal const string EmsVehicleTag = \"drn_ems_vehicle\";" ) && InOrder( flow, "SetJobCarBays( \"medical\"", "tuning.EmsBusiness, tuning.AmbulancePrefab", "\"drn_ambulance\", EmsVehicleTag" )
			&& InOrder( cars, "go.Tags.Add( JobCarTag );", "go.Tags.Add( bay.Tag );", "go.NetworkSpawn();" ),
			"ambulance: the station ambulance's root carries drn_ems_vehicle before it is networked" );
		check( rule.Contains( "partial void GuardJobCars() => SetVehicleDriverCheck( JobCarTag, MayDriveJobCar );" ) && rule.Contains( "=> serves = Serving( player, business );" )
			&& InOrder( Body( rule, "private bool MayDriveJobCar( Connection caller, GameObject root )" ), "JobCarOf( root ) is not { Closed: false } car ) return false;",
				"if ( !JobCarStaff( caller, car.Bay.Business ) )", "return false;", "if ( JobCarOneOut( car, caller ) ) return true;", "return false;" ),
			"job cars: the driver must be serving at the business the car is parked for, with no other job car out" );
		check( InOrder( Body( cars, "internal void AdvanceJobCars()" ), "GuardJobCars();", "if ( JobCarStays( car, now ) ) continue;", "if ( EmptyJobCar( car.Root ) ) continue;", "car.Root.Destroy();",
			"if ( !JobCarBayFree( car.Bay ) )", "SpawnJobCar( car.Bay );" ), "job cars: players are put out before a car is taken back, and a new one waits for a free bay" );
		check( backend.Contains( "public bool Serving( Connection actor, string business ) =>\n\t\t\tactor is not null && Businesses.IsOnDuty( actor, business ) && Businesses.Can( actor, business, DrnBusinessPermission.Serve );" ),
			"ambulance: serving means on duty with the Serve permission" );

		// The shared core (Vehicles): driver seat only, every matching tag must allow, a throw refuses.
		var allow = Body( core, "internal static bool DriverChecksAllow( GameObject root, Connection caller )" );
		check( InOrder( allow, "if ( driverChecks.Count == 0 || !root.IsValid() ) return true;", "if ( !root.Tags.Has( tag ) ) continue;",
			"if ( caller is null || !check( caller, root ) ) return false;", "catch ( Exception )", "return false;", "return true;" ),
			"driver check: every check for the root's tags must allow; no caller or an exception refuses" );
		check( InOrder( core, "if ( !Networking.IsHost || Scene.IsEditor || GameManager.DriverCheckCount == 0 || lastCheck < 0.1f ) return;",
			"var seat = vehicle.Seat;", "var driver = seat.GetOccupant();", "if ( !GameManager.DriverChecksAllow( vehicle.GameObject.Root, driver.Network.Owner ) ) seat.Eject( driver );" ),
			"driver check: the host checks the driver seat ten times a second and ejects a refused driver (passengers untouched)" );
		check( InOrder( Body( core, "internal static void SetDriverCheck( string tag, Func<Connection, bool> mayDrive )" ), "if ( string.IsNullOrEmpty( tag ) ) return;",
			"if ( mayDrive is null ) driverChecks.Remove( tag );" ), "driver check: null removes it; an empty tag is ignored" );
	}
}
