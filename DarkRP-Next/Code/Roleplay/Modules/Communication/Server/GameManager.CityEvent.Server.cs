using DarkRPNext;

public sealed partial class GameManager
{
	private CityEventConfig cityEvent;
	private readonly HashSet<Session> eventAttendees = new();
	private readonly Dictionary<Session, bool> eventWaitLanguages = new();
	private readonly List<Session> eventWaitlist = new();
	private readonly List<Session> eventVolunteers = new();
	private Session selectedVolunteer;
	private bool volunteerDrawComplete;
	private double eventStarted;
	private double lastEventSample;
	private object eventStartAttempt;

	private bool CityEventHost() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& OwnsActiveScene() && !Scene.IsEditor;

	private static bool CityEventsEnabled() => RpConfig.Current is { } settings
		&& settings.Enabled( "Characters" ) && settings.Enabled( "Communication" );

	[ConCmd( "rp_event_start", ConVarFlags.Server | ConVarFlags.Admin, Help = "Start the configured city event for this scene." )]
	public static void StartCityEvent( Connection caller )
	{
		if ( caller?.IsHost != true || Current is not { } manager || !manager.CityEventHost()
			|| manager.eventStartAttempt is not null || !RpConfig.EnsureLoaded() || !CityEventsEnabled() ) return;

		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now < 0 || (manager.cityEvent is not null && now < manager.lastEventSample) )
		{
			manager.ClearCityEvent();
			return;
		}
		if ( manager.EventSecondsLeft( now ) > 0 )
		{
			Log.Info( "City event already active." );
			return;
		}

		// Stop can invalidate an in-flight read. A failed start never reuses earlier settings.
		var attempt = manager.eventStartAttempt = new object();
		try
		{
			var candidate = new CityEventConfig();
			var valid = candidate.TryReload( out var error );
			var start = valid ? RealTime.NowDouble : now;
			if ( manager.eventStartAttempt != attempt || !caller.IsHost || !manager.CityEventHost() || !CityEventsEnabled() ) return;
			if ( !valid ) { Log.Warning( error ); return; }
			if ( !candidate.Enabled )
			{
				Log.Info( "City event disabled by configuration." );
				return;
			}
			if ( !double.IsFinite( start ) || start < now || !(start + candidate.DurationSeconds > start) ) return;

			manager.eventStarted = manager.lastEventSample = start;
			manager.ClearCityEvent();
			manager.cityEvent = candidate;
			Log.Info( "City event started." );
		}
		finally
		{
			if ( manager.eventStartAttempt == attempt ) manager.eventStartAttempt = null;
		}
	}

	[ConCmd( "rp_event_status", ConVarFlags.Server | ConVarFlags.Admin, Help = "Inspect anonymous event attendance, time left and volunteer draw status without changing the event." )]
	public static void CityEventStatus( Connection caller )
	{
		if ( caller?.IsHost != true || Current is not { } manager || !manager.CityEventHost() ) return;
		Log.Info( manager.DescribeCityEvent( RealTime.NowDouble ) );
	}

	private string DescribeCityEvent( double now )
	{
		// EventSecondsLeft and RefreshEventSeats can clear the event or promote waiting players.
		if ( cityEvent is not { } current ) return "City event idle.";
		if ( !double.IsFinite( now ) || now < lastEventSample ) return "City event clock unavailable.";
		if ( now >= eventStarted + current.DurationSeconds ) return "City event expired · 0 s left.";
		if ( !CityEventsEnabled() ) return "City event inactive · Required modules unavailable.";

		var seconds = EventWindowRemaining( now, current.DurationSeconds );
		var attending = 0;
		var willing = 0;
		foreach ( var session in eventAttendees )
		{
			if ( StaleEventSession( session ) ) continue;
			attending++;
			if ( eventVolunteers.Contains( session ) ) willing++;
		}
		var waiting = eventWaitlist.Count( session => !StaleEventSession( session ) );
		var draw = !current.AllowVolunteerDraw || current.MaxAttendees == 0 ? "disabled"
			: volunteerDrawComplete ? "complete"
			: willing >= current.MinimumVolunteers ? "ready" : $"below minimum ({current.MinimumVolunteers})";
		return $"City event active · {seconds} s left · Attending {attending}/{current.MaxAttendees}"
			+ $" · Waiting {waiting}/{current.WaitlistCapacity} · Willing {willing} · Draw {draw}.";
	}

	[ConCmd( "rp_event_stop", ConVarFlags.Server | ConVarFlags.Admin, Help = "End the current city event." )]
	public static void StopCityEvent( Connection caller )
	{
		if ( caller?.IsHost != true || Current is not { } manager || !manager.CityEventHost() ) return;
		var active = manager.EventActiveAt( RealTime.NowDouble );
		manager.eventStartAttempt = null;
		manager.ClearCityEvent();
		Log.Info( active ? "City event stopped." : "City event already inactive." );
	}

	private bool EventActiveAt( double now ) =>
		cityEvent is not null && CityEventsEnabled() && double.IsFinite( now )
		&& now >= lastEventSample && now < eventStarted + cityEvent.DurationSeconds;

	private int EventSecondsLeft( double now )
	{
		if ( cityEvent is null ) return 0;
		if ( !EventActiveAt( now ) )
		{
			ClearCityEvent();
			return 0;
		}

		lastEventSample = now;
		return EventWindowRemaining( now, cityEvent.DurationSeconds );
	}

	private int EventWindowRemaining( double now, int duration )
	{
		if ( now >= eventStarted + duration ) return 0;
		var elapsed = (int)(now - eventStarted);
		if ( now < eventStarted + elapsed ) elapsed--;
		else if ( now >= eventStarted + (elapsed + 1) ) elapsed++;
		return duration - elapsed;
	}

	internal bool TryReadSignupRemaining( out int seconds )
	{
		seconds = 0;
		var now = RealTime.NowDouble;
		if ( !CityEventHost() || !EventActiveAt( now ) || cityEvent.MaxAttendees <= 0 ) return false;
		seconds = EventWindowRemaining( now, cityEvent.SignupSeconds > 0 ? cityEvent.SignupSeconds : cityEvent.DurationSeconds );
		return true;
	}

	private void ClearCityEvent()
	{
		cityEvent = null;
		eventAttendees.Clear();
		eventWaitlist.Clear();
		eventWaitLanguages.Clear();
		eventVolunteers.Clear();
		selectedVolunteer = null;
		volunteerDrawComplete = false;
	}

	private bool CurrentEventParticipant( Connection owner ) =>
		ProfileReady( owner ) && owner.IsActive && ReferenceEquals( Connection.Find( owner.Id ), owner )
		&& Connection.All.Contains( owner );

	private bool StaleEventSession( Session session ) =>
		!CurrentEventParticipant( session.Owner ) || sessions[session.Owner.Id] != session;

	private bool CurrentEventAttendee( CityEventConfig current, Session session ) =>
		ReferenceEquals( cityEvent, current ) && CityEventHost() && EventActiveAt( RealTime.NowDouble )
		&& eventAttendees.Contains( session ) && !StaleEventSession( session );

	private bool RetireStaleSeat( Session session )
	{
		if ( !StaleEventSession( session ) ) return false;
		eventWaitLanguages.Remove( session );
		return true;
	}

	private bool RefreshEventSeats()
	{
		var current = cityEvent;
		eventAttendees.RemoveWhere( RetireStaleSeat );
		eventWaitlist.RemoveAll( RetireStaleSeat );
		eventVolunteers.RemoveAll( session => !eventAttendees.Contains( session ) );
		if ( selectedVolunteer is not null && !eventAttendees.Contains( selectedVolunteer ) ) selectedVolunteer = null;

		var count = Math.Min( eventWaitlist.Count, current.MaxAttendees - eventAttendees.Count );
		if ( count <= 0 ) return true;
		var promoted = eventWaitlist.GetRange( 0, count );
		eventWaitlist.RemoveRange( 0, count );
		foreach ( var session in promoted ) eventAttendees.Add( session );

		// Commit the whole FIFO prefix before a private reply can reenter or stop the event.
		foreach ( var session in promoted )
		{
			if ( cityEvent != current || !CityEventHost() || EventSecondsLeft( RealTime.NowDouble ) == 0 ) return false;
			if ( !eventAttendees.Contains( session ) || !eventWaitLanguages.Remove( session, out var french )
				|| !current.NotifyPromotions || StaleEventSession( session ) ) continue;
			ReplyIfCurrent( session.Owner, french ? "Une place s’est libérée. Vous participez à l’événement."
				: "A seat opened up. You are attending the event.",
				() => CurrentEventAttendee( current, session ) && current.NotifyPromotions );
		}
		return cityEvent == current && CityEventHost() && EventSecondsLeft( RealTime.NowDouble ) > 0;
	}

	private bool PrepareEventParticipant( Connection owner )
	{
		if ( !CurrentEventParticipant( owner ) ) return false;
		var session = sessions[owner.Id];
		return RefreshEventSeats() && !StaleEventSession( session );
	}

	internal bool IsVolunteerDrawOpen() => CityEventHost() && EventActiveAt( RealTime.NowDouble )
		&& cityEvent.AllowVolunteerDraw && cityEvent.MaxAttendees > 0 && !volunteerDrawComplete;

	internal bool TryReadVolunteerMinimum( out int minimum )
	{
		minimum = IsVolunteerDrawOpen() ? cityEvent.MinimumVolunteers : 0;
		return minimum > 0;
	}

	private string VolunteerResult( Session session ) => selectedVolunteer == session
		? "You were selected as the event volunteer." : "You were not selected as the event volunteer.";

	partial void VolunteerCommand( Connection owner, string action, ref string message )
	{
		if ( !CityEventHost() || EventSecondsLeft( RealTime.NowDouble ) == 0 || !cityEvent.AllowVolunteerDraw
			|| !PrepareEventParticipant( owner ) ) return;
		var session = sessions[owner.Id];
		if ( !eventAttendees.Contains( session ) )
		{
			message = "Join the event before volunteering.";
			return;
		}

		var willing = eventVolunteers.Contains( session );
		if ( volunteerDrawComplete )
		{
			message = willing ? VolunteerResult( session ) : "The volunteer draw is closed.";
			return;
		}
		if ( !TryReadVolunteerMinimum( out var minimum ) ) return;
		switch ( action )
		{
			case "volunteer":
				if ( !willing ) eventVolunteers.Add( session );
				break;
			case "unvolunteer":
				eventVolunteers.Remove( session );
				break;
			case "volunteerstatus":
				break;
			default:
				return;
		}
		message = eventVolunteers.Contains( session )
			? "You are volunteering for this event." : "You are not volunteering for this event.";
		if ( action == "volunteerstatus" ) message += $" Minimum volunteers: {minimum}.";
	}

	[ConCmd( "rp_event_draw", ConVarFlags.Server | ConVarFlags.Admin, Help = "Select one willing attendee for the current event." )]
	public static void DrawCityEventVolunteer( Connection caller )
	{
		if ( caller?.IsHost != true || Current is not { } manager || !manager.CityEventHost() ) return;
		manager.DrawVolunteer( caller );
	}

	private void DrawVolunteer( Connection caller )
	{
		const string unavailable = "Volunteer draw unavailable.";
		const string alreadyDrawn = "Volunteer draw already completed.";
		if ( EventSecondsLeft( RealTime.NowDouble ) == 0 || !TryReadVolunteerMinimum( out var minimum ) )
		{
			Log.Info( volunteerDrawComplete ? alreadyDrawn : unavailable );
			return;
		}

		// A promotion notice can trigger a nested draw, stop or replacement event.
		var current = cityEvent;
		var refreshed = RefreshEventSeats();
		if ( !caller.IsHost || !CityEventHost() ) return;
		if ( !refreshed || cityEvent != current || !IsVolunteerDrawOpen() )
		{
			Log.Info( cityEvent == current && volunteerDrawComplete ? alreadyDrawn : unavailable );
			return;
		}
		if ( eventVolunteers.Count < minimum )
		{
			Log.Info( $"Volunteer draw below minimum · {eventVolunteers.Count}/{minimum} willing." );
			return;
		}

		// Report the commit before result callbacks can stop the event or request another draw.
		var participants = eventVolunteers.ToArray();
		var winner = participants[System.Random.Shared.Next( participants.Length )];
		selectedVolunteer = winner;
		volunteerDrawComplete = true;
		Log.Info( "Volunteer draw completed." );
		foreach ( var session in participants )
		{
			if ( cityEvent != current || !CityEventHost() || !EventActiveAt( RealTime.NowDouble ) ) break;
			if ( !volunteerDrawComplete || !ReferenceEquals( selectedVolunteer, winner ) ) break;
			if ( StaleEventSession( session ) || !eventAttendees.Contains( session ) || !eventVolunteers.Contains( session ) ) continue;
			ReplyIfCurrent( session.Owner, VolunteerResult( session ),
				() => CurrentEventAttendee( current, session ) && eventVolunteers.Contains( session )
					&& volunteerDrawComplete && ReferenceEquals( selectedVolunteer, winner ) );
		}
	}

	partial void EventAttendance( Connection owner, string action, ref string message )
	{
		var french = action is "join fr" or "status fr" or "wait fr" or "leave fr";
		if ( french )
		{
			action = action[..^3];
			message = "Participation indisponible.";
		}
		if ( !CityEventHost() || EventSecondsLeft( RealTime.NowDouble ) == 0
			|| !CurrentEventParticipant( owner ) || cityEvent.MaxAttendees <= 0 ) return;

		var session = sessions[owner.Id];
		// A cancellation must retire the wait before pruning can open a seat.
		if ( action == "leave" )
		{
			eventWaitLanguages.Remove( session );
			eventWaitlist.Remove( session );
			eventAttendees.Remove( session );
		}
		if ( !RefreshEventSeats() || StaleEventSession( session ) ) return;
		if ( !TryReadSignupRemaining( out var remaining ) ) return;
		if ( remaining == 0 && action is ("join" or "wait")
			&& !eventAttendees.Contains( session ) && !eventWaitlist.Contains( session ) )
		{
			message = french ? "Les inscriptions sont closes." : "Event signup closed.";
			return;
		}
		var capacity = cityEvent.MaxAttendees;
		switch ( action )
		{
			case "join":
				if ( !eventAttendees.Contains( session ) && eventAttendees.Count >= capacity )
				{
					message = french ? $"Événement complet ({capacity}/{capacity})." : $"Event full ({capacity}/{capacity}).";
					return;
				}
				eventAttendees.Add( session );
				break;
			case "wait":
				if ( eventAttendees.Contains( session ) || eventWaitlist.Contains( session ) ) break;
				if ( cityEvent.WaitlistCapacity == 0 )
				{
					message = french ? "Liste d’attente indisponible." : "Event waitlist unavailable.";
					return;
				}
				if ( eventAttendees.Count < capacity )
				{
					message = french ? "Une place est disponible. Rejoignez directement l’événement." : "Space available. Join the event directly.";
					return;
				}
				if ( eventWaitlist.Count >= cityEvent.WaitlistCapacity )
				{
					message = french ? "Liste d’attente complète." : "Event waitlist full.";
					return;
				}
				eventWaitlist.Add( session );
				eventWaitLanguages[session] = french;
				break;
			case "leave":
			case "status":
				break;
			default:
				return;
		}

		var position = eventWaitlist.IndexOf( session );
		var countdown = "";
		if ( action == "status" && cityEvent.SignupSeconds > 0 )
			countdown = french ? $" Inscriptions — {remaining} s." : $" Signup — {remaining}s.";
		if ( french )
		{
			var detail = position >= 0 ? $"Votre position sur la liste d’attente est {position + 1}."
				: eventAttendees.Contains( session ) ? "Vous participez." : "Vous ne participez pas.";
			message = $"Participation à l’événement — {eventAttendees.Count}/{capacity}. {detail}{countdown}";
			return;
		}
		var status = position >= 0 ? $"Your waitlist position: {position + 1}."
			: eventAttendees.Contains( session ) ? "You are attending." : "You are not attending.";
		message = $"Event attendance: {eventAttendees.Count}/{capacity}. {status}{countdown}";
	}

	// Only the public announcement and expiry clock. No roster access on a live SDK read.
	internal bool TryReadCityEvent( bool french, out string message, out int seconds )
	{
		message = null;
		seconds = CityEventHost() ? EventSecondsLeft( RealTime.NowDouble ) : 0;
		if ( seconds == 0 ) return false;

		message = cityEvent.GetMessage( french );
		return true;
	}

	internal bool TryReadEventVenue( bool french, out string venue )
	{
		// Addon queries cannot trigger roster cleanup or promote a waiting player.
		venue = CityEventHost() && EventActiveAt( RealTime.NowDouble ) ? cityEvent.GetVenue( french ) : null;
		return venue is not null;
	}

	partial void ReadEventVenue( Connection owner, bool french, ref string message )
	{
		message = CityEventHost() && EventSecondsLeft( RealTime.NowDouble ) > 0 && CurrentEventParticipant( owner )
			&& TryReadEventVenue( french, out var venue ) ? venue : null;
	}

	partial void ReadCityEvent( Connection owner, bool french, ref string message )
	{
		message = TryReadCityEvent( french, out var text, out var remaining ) && PrepareEventParticipant( owner )
			? $"{text} ({remaining}s)" : null;
	}
}
