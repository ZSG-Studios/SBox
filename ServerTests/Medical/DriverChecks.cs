// Station ambulances drive for on-duty EMS staff only (Medical 34d23be on Vehicles' driver check 88c0c60). The check and
// the core that applies it are engine-bound, so both are pinned as source: the tag is on the ambulance's root, the check
// asks Serving (on duty with Serve at the EMS business), and the core ejects a driver who fails or throws.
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
		check( flow.Contains( "internal const string EmsVehicleTag = \"drn_ems_vehicle\";" ) && InOrder( flow, "go.Name = \"drn_ambulance\";", "go.Tags.Add( EmsVehicleTag );", "go.NetworkSpawn();" ),
			"ambulance: the station ambulance's root carries drn_ems_vehicle before it is networked" );
		check( InOrder( Body( backend, "private void KeepDutyCheck( MedicalPolicy policy )" ), "if ( !driverCheckSet )", "driverCheckSet = true;",
			"SetDriverCheck( EmsVehicleTag, caller => Serving( caller, manager.medicalConfig.Current.EmsBusiness ) );" ),
			"ambulance: registered once; the driver must be serving at the EMS business named in the current settings" );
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
