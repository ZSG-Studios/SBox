using DarkRPNext;

// Editor dev session for city government (see DrnDevSession). Answers through the same replies and wire as the host,
// from in-memory state only. Never compiled with SERVER and inert unless DrnDevSession.Active.
//   rp_dev_gov mayor 0|1       the local player is the Mayor
//   rp_dev_gov police 0|1      the local player is police on duty
//   rp_dev_gov custody 0|1     arrest the local player (90 s, moved into a Detention point if the map has one) or release
//                              them (moved to the Release point); expiry releases them the same way
//   rp_dev_gov emergency 0|1   a lockdown is in force
//   rp_dev_gov wanted 0|1      the local player is wanted (30 min)
//   rp_dev_gov demote 0|1      a 60 s demotion vote on a sample taxi driver
public sealed partial class GameManager
{
#if !SERVER
	private static bool devGovMayor, devGovPolice, devGovCustody, devGovEmergency, devGovWanted;
	private static long devGovWantedUntil;
	private static bool devGovDemote;
	private static double devGovDemoteEnds;
	private static int devGovMyVote = -1;
	private readonly HashSet<string> devGovPermits = new() { "business" };
	private readonly List<DrnCityAnnouncement> devGovNews = new()
	{
		new( 1766000000, "Mayor Dev", "Welcome to the city. Elections every half hour." ),
	};
	private readonly List<DrnWarrantRow> devGovWarrants = new()
	{
		new( 76561190000000002, "Dev Robber", "Armed robbery at the bank", "Officer Dev", 1766000000 + 3600L * 24 * 3650 ),
		new( 76561190000000003, "Dev Driver", "Hit and run on the main avenue", "Mayor Dev", 1766000000 + 3600L * 24 * 3650 ),
	};
	private static Guid devGovEmergencyId;
	private double devGovCustodyEnds, devGovEmergencyEnds;

	[ConCmd( "rp_dev_gov", Help = "Editor dev session: rp_dev_gov <mayor|police|custody|emergency|wanted|demote> <0|1>, or no arguments to list." )]
	public static void DevGovernmentToggle( string name = "", string value = "" )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_gov needs the editor dev session (rp_dev_session 1)." ); return; }
		var on = value is "1" or "on" or "true";
		switch ( name )
		{
			case "mayor": devGovMayor = on; break;
			case "police": devGovPolice = on; break;
			case "custody": Current?.DevCustody( on ); break;
			case "emergency": devGovEmergency = on; devGovEmergencyId = on ? Guid.NewGuid() : Guid.Empty; if ( Current is { } e ) e.devGovEmergencyEnds = RealTime.NowDouble + 600; break;
			case "wanted": devGovWanted = on; devGovWantedUntil = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 1800; break;
			case "demote": devGovDemote = on; devGovDemoteEnds = RealTime.NowDouble + 60; devGovMyVote = -1; break;
			case "": break;
			default: Log.Info( "Toggles: mayor, police, custody, emergency, wanted, demote." ); return;
		}
		Log.Info( $"Dev government: mayor {devGovMayor}, police {devGovPolice}, custody {devGovCustody}, emergency {devGovEmergency}, wanted {devGovWanted}, demote {devGovDemote}" );
		// Push the new state like the host does, so DrnWanted and the HUD update at once.
		if ( Current is { } manager && Connection.Local is { } me ) manager.DevGovernmentStatus( me, Guid.NewGuid() );
	}

	private static readonly (string Id, string Name, string Issuer, int Fee, int Minutes)[] DevGovPermitTypes =
	{
		("gun", "Gun licence", "police", 500, 0), ("business", "Business licence", "cityhall", 250, 0),
		("event", "Event permit", "cityhall", 100, 60), ("construction", "Construction permit", "cityhall", 150, 120),
	};

	private DrnGovernmentStatus DevGovStatus()
	{
		var now = RealTime.NowDouble;
		var local = Connection.Local;
		if ( devGovEmergency && now >= devGovEmergencyEnds ) devGovEmergency = false;
		return new DrnGovernmentStatus(
			devGovMayor ? local?.SteamId.Value ?? 1 : 76561190000000001, devGovMayor ? local?.DisplayName ?? "You" : "Dev Mayor", 1200,
			devGovEmergency ? DrnEmergencyKind.Lockdown : DrnEmergencyKind.None, devGovEmergency ? "Armed robbery downtown" : "",
			devGovEmergency ? (int)Math.Ceiling( devGovEmergencyEnds - now ) : 0,
			devGovCustody ? (int)Math.Max( 1, Math.Ceiling( devGovCustodyEnds - now ) ) : 0, devGovCustody ? "Speeding" : "",
			devGovMayor, devGovPolice, devGovMayor || devGovPolice, 10, 2000,
			DevGovPermitTypes.Select( p => new DrnPermitRow( p.Id, p.Name, p.Issuer, p.Fee, p.Minutes, devGovPermits.Contains( p.Id ),
				0, true ) ).ToArray(),
			devGovNews.ToArray(), DevGovWarrants( local ), DevGovDemotion( now ), devGovEmergency ? devGovEmergencyId : Guid.Empty );
	}

	private static DrnDemotionVote? DevGovDemotion( double now )
	{
		if ( devGovDemote && now >= devGovDemoteEnds ) devGovDemote = false;
		return devGovDemote
			? new DrnDemotionVote( 76561190000000003, "Dev Driver", "Taxi driver", "Ran a red light with passengers", "Dev Citizen",
				(int)Math.Ceiling( devGovDemoteEnds - now ), 2 + (devGovMyVote == 1 ? 1 : 0), 1 + (devGovMyVote == 0 ? 1 : 0), 3, devGovMyVote )
			: null;
	}

	// The sample list, plus a warrant on the local player while `rp_dev_gov wanted 1` (for the HUD's wanted card).
	private DrnWarrantRow[] DevGovWarrants( Connection local )
	{
		if ( !devGovWanted || local is null || devGovWantedUntil <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ) return devGovWarrants.ToArray();
		var mine = new DrnWarrantRow( local.SteamId.Value, local.DisplayName ?? "You", "Running a red light", "Officer Dev",
			devGovWantedUntil );
		return devGovWarrants.Prepend( mine ).ToArray();
	}

	partial void DevGovernmentStatus( Connection caller, Guid request )
	{
		if ( DevSessionFor( caller ) is null || request == Guid.Empty ) return;
		var local = Connection.Local;
		using ( Rpc.FilterInclude( local ) ) ReceiveGovernmentStatus( local.Id, request, DrnGovernmentWire.Pack( DevGovStatus() ) );
	}

	partial void DevMayorChoices( Connection caller, Guid request )
	{
		if ( DevSessionFor( caller ) is null || request == Guid.Empty ) return;
		var local = Connection.Local;
		var laws = devGovMayor ? new[] { new DrnMayorChoice( "dev.noparking", "No parking on the main avenue." ), new DrnMayorChoice( "dev.quiet", "Quiet hours downtown after midnight." ) } : Array.Empty<DrnMayorChoice>();
		var polls = devGovMayor ? new[] { new DrnMayorChoice( "dev.park", "Should the city build a new park?" ) } : Array.Empty<DrnMayorChoice>();
		using ( Rpc.FilterInclude( local ) ) ReceiveMayorChoices( local.Id, request, DrnMayorChoiceWire.Pack( laws, polls ) );
	}

	partial void DevGovernmentAction( Connection caller, byte action, Guid target, string text, int number, int amount, Guid request )
	{
		if ( DevSessionFor( caller ) is null || request == Guid.Empty ) return;
		var local = Connection.Local;
		if ( action == 0 )
		{
			var s = DevGovStatus();
			Sandbox.Platform.Chat.AddText( s.Emergency != DrnEmergencyKind.None ? $"Emergency {s.EmergencyId}: {s.EmergencyReason}" : $"Mayor: {s.MayorName}" );
			foreach ( var p in s.Permits )
				Sandbox.Platform.Chat.AddText( $"Permit {p.Id} · fee {DrnMoney.Text( p.Fee )}, minutes {p.Minutes} (0 = permanent)" );
			return;
		}
		var cut = (text ?? "").IndexOf( GovernmentNameSeparator );
		if ( cut >= 0 ) text = text[(cut + 1)..];
		var kind = (DrnGovernmentAction)action;
		var refusal = kind switch
		{
			DrnGovernmentAction.EndEmergency => !devGovMayor ? DrnGovernmentRefusal.NotMayor
				: !devGovEmergency || RealTime.NowDouble >= devGovEmergencyEnds ? DrnGovernmentRefusal.NotActive
				: target == Guid.Empty || target != devGovEmergencyId ? DrnGovernmentRefusal.InvalidInput : DrnGovernmentRefusal.None,
			DrnGovernmentAction.Announce or DrnGovernmentAction.DeclareEmergency
				or DrnGovernmentAction.EnactLaw or DrnGovernmentAction.RepealLaw or DrnGovernmentAction.OpenPoll
				=> devGovMayor ? DrnGovernmentRefusal.None : DrnGovernmentRefusal.NotMayor,
			DrnGovernmentAction.Fine or DrnGovernmentAction.Arrest or DrnGovernmentAction.Release or DrnGovernmentAction.Stun
				=> devGovPolice ? DrnGovernmentRefusal.NotOnline : DrnGovernmentRefusal.NotAuthorized,
			DrnGovernmentAction.ApplyPermit when DevGovPermitTypes.Any( p => p.Id == text && (p.Minutes != number || p.Fee != amount) ) => DrnGovernmentRefusal.InvalidInput,
			DrnGovernmentAction.ApplyPermit => DevGovPermitTypes.Any( p => p.Id == text )
				? devGovPermits.Add( text ) ? DrnGovernmentRefusal.None : DrnGovernmentRefusal.AlreadyHeld
				: DrnGovernmentRefusal.UnknownPermit,
			DrnGovernmentAction.IssueWarrant => devGovMayor || devGovPolice ? DrnGovernmentRefusal.NotOnline : DrnGovernmentRefusal.NotAuthorized,
			DrnGovernmentAction.RevokeWarrant => !(devGovMayor || devGovPolice) ? DrnGovernmentRefusal.NotAuthorized
				: devGovWarrants.RemoveAll( w => w.Account.ToString() == text ) > 0 ? DrnGovernmentRefusal.None : DrnGovernmentRefusal.NoWarrant,
			DrnGovernmentAction.Demote => devGovDemote ? DrnGovernmentRefusal.Busy : DrnGovernmentRefusal.None,
			DrnGovernmentAction.DemoteVote => !devGovDemote ? DrnGovernmentRefusal.NotActive
				: number is not (0 or 1) ? DrnGovernmentRefusal.InvalidInput
				: devGovMyVote >= 0 ? DrnGovernmentRefusal.AlreadyVoted : DrnGovernmentRefusal.None,
			DrnGovernmentAction.IssuePermit or DrnGovernmentAction.RevokePermit
				=> devGovMayor || devGovPolice ? DrnGovernmentRefusal.NotOnline : DrnGovernmentRefusal.NotAuthorized,
			_ => DrnGovernmentRefusal.InvalidInput,
		};
		if ( refusal == DrnGovernmentRefusal.None )
		{
			if ( kind == DrnGovernmentAction.Announce ) devGovNews.Insert( 0, new( DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "Mayor Dev", text ) );
			if ( kind == DrnGovernmentAction.DeclareEmergency ) { devGovEmergency = true; devGovEmergencyId = Guid.NewGuid(); devGovEmergencyEnds = RealTime.NowDouble + Math.Max( 1, amount ) * 60; }
			if ( kind == DrnGovernmentAction.EndEmergency ) devGovEmergency = false;
			if ( kind == DrnGovernmentAction.Demote ) { devGovDemote = true; devGovDemoteEnds = RealTime.NowDouble + 60; devGovMyVote = -1; }
			if ( kind == DrnGovernmentAction.DemoteVote ) devGovMyVote = number;
		}
		// Like the host's CivicEvent: a saved event message (Communication's Events tab and a toast; C-08).
		if ( refusal == DrnGovernmentRefusal.None ) DevCivicEvent( kind, text, amount );
		using ( Rpc.FilterInclude( local ) )
			ReceiveGovernmentResult( local.Id, request, action, (byte)refusal, DrnGovernmentText.Reason( refusal ) );
		// Like the host, push the new state after a demotion change.
		if ( refusal == DrnGovernmentRefusal.None && kind is DrnGovernmentAction.Demote or DrnGovernmentAction.DemoteVote or DrnGovernmentAction.Announce
			or DrnGovernmentAction.DeclareEmergency or DrnGovernmentAction.EndEmergency or DrnGovernmentAction.ApplyPermit )
			using ( Rpc.FilterInclude( local ) ) ReceiveGovernmentStatus( local.Id, Guid.NewGuid(), DrnGovernmentWire.Pack( DevGovStatus() ) );
	}

	private static void DevCivicEvent( DrnGovernmentAction kind, string text, int minutes )
	{
		var (icon, title, body) = kind switch
		{
			DrnGovernmentAction.Announce => ("campaign", "Mayor Dev", text),
			DrnGovernmentAction.DeclareEmergency => ("warning", "Lockdown declared", $"Mayor Dev declared a lockdown for {Math.Max( 1, minutes )} min: {text}"),
			DrnGovernmentAction.EndEmergency => ("verified", "Emergency over", "Mayor Dev ended the emergency."),
			DrnGovernmentAction.EnactLaw => ("gavel", "New law", text),
			DrnGovernmentAction.RepealLaw => ("gavel", "Law repealed", text),
			_ => ((string)null, (string)null, (string)null),
		};
		if ( icon is null ) return;
		try { DrnCommsHost.PostEvent( icon, title, body ); }
		catch ( Exception e ) { Log.Warning( $"[drn.government] Dev event message failed: {e.Message}" ); }
	}

	// Editor dev custody (U4-20, P-18, R-78 as far as one player can see): the local player is arrested into the first
	// Detention marker on the map and released to the first Release marker, through the same owner-side move the host
	// uses on a dedicated server. Only the client and card states change; no host check runs or is weakened.
	private void DevCustody( bool on )
	{
		if ( !DrnDevSession.Active || on == devGovCustody ) return;
		devGovCustody = on;
		if ( on ) devGovCustodyEnds = RealTime.NowDouble + 90;
		var moved = DevCustodyMove( on ? DarkRPNext.CustodyPointPurpose.Detention : DarkRPNext.CustodyPointPurpose.Release );
		Sandbox.Platform.Chat.AddText( on
			? "You were taken into custody by Officer Dev for 90s: Speeding."
			: "You were released from custody." );
		if ( !moved ) Log.Info( $"Dev custody: no {(on ? "Detention" : "Release")} marker on this map, so the player was not moved." );
	}

	private bool DevCustodyMove( DarkRPNext.CustodyPointPurpose purpose )
	{
		var point = Scene.GetAllComponents<DarkRPNext.CustodyPointMarker>()
			.Where( m => m.IsValid() && m.Active && m.Purpose == purpose )
			.OrderBy( m => m.PointId, StringComparer.Ordinal ).FirstOrDefault();
		return point is not null && ApplyLocalCustodyMove( point.WorldPosition + Vector3.Up * 4f, Rotation.FromYaw( point.WorldRotation.Yaw() ) );
	}

	/// <summary>Dev tick: release the local player when the 90 s are up, like the host's expiry.</summary>
	internal void DevGovernmentTick()
	{
		if ( !DrnDevSession.Active || !devGovCustody || RealTime.NowDouble < devGovCustodyEnds ) return;
		DevCustody( false );
		if ( Connection.Local is { } me ) DevGovernmentStatus( me, Guid.NewGuid() );
	}
#endif
}
