// Downtown's city doors in a lockdown (R-48, Downtown d25b5f3 and f9ecad2), pinned as source: the door component needs the scene.
internal static class DowntownLockdownChecks
{
	static string Source( string name ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "downtown", name ) ).ReplaceLineEndings( "\n" );

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var next = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( next < 0 ) return false;
			at = next + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		var city = Source( "DowntownCity.cs" );
		check( InOrder( city, "internal static bool LockedDown( Scene scene, Connection caller ) =>", "#if SERVER",
				"Rp.Government.LockdownLocksCityDoors( scene ) &&",
				"!(caller is not null && (Rp.Government.IsPoliceOnDuty( caller ) || Rp.CityOffice.IsMayor( caller )));", "#else", "false;" ),
			"R-48: city doors are locked down only on the server, while LockdownLocksCityDoors, for all but on-duty police and the Mayor" );
		var doors = Source( "DowntownDoors.cs" );
		check( doors.Contains( "DowntownCity.Doors.Contains( opening.Id ), opening.SlideOffset," ), "R-48: only the listed city doors are city doors" );
		check( InOrder( doors, ": !DrnJobDoors.Allows( Scene, caller, GameObject, out _ ) ? DrnDoorRefusal.JobOnly",
				": !IsOpen && IsLocked && !Unlocked( caller ) ? DrnDoorRefusal.Locked",
				": !IsOpen && cityDoor && DowntownCity.LockedDown( Scene, caller ) ? DrnDoorRefusal.Lockdown" ),
			"R-48: Use refuses to open a closed city door in a lockdown (after the job and lock refusals); closing stays allowed" );
		check( doors.Contains( "if ( IsOpen == primary || (primary && cityDoor && DowntownCity.LockedDown( Scene, caller )) )" ),
			"R-48: a key cannot open a city door in a lockdown" );
		check( InOrder( doors, "private void CloseAtLockdown()", "var now = DowntownCity.LockdownActive( Scene );", "if ( now && !lockdownSeen )",
				"if ( IsMoving ) return;", "if ( IsOpen ) Move();", "lockdownSeen = now;" )
				&& doors.Contains( "if ( cityDoor && DowntownHost.Active && !IsProxy ) CloseAtLockdown();" ),
			"R-48: an open city door shuts once when the lockdown starts (after any swing), then is left alone" );
	}
}
