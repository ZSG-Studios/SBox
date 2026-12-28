namespace DarkRPNext;

/// <summary>
/// Client, read-only: what Activities shows this player. HUD reads it for indicators (AFK warning, away badge, the
/// running event, an open prize draw, challenge progress), Scoreboard for away players, and pages for the challenge
/// list. Everything comes from the host; nothing here grants anything. Include <see cref="Revision"/> in BuildHash.
/// A feature that is off on the server reads as off here and has no rows, so it is never shown as usable.
/// </summary>
public static class DrnActivities
{
	private static DrnActivitiesSnapshot snapshot;
	private static long clockOffset;
	private static readonly Dictionary<Guid, bool> away = new();
	private static readonly Dictionary<(Guid Pawn, DrnEmoteKind Kind), (string Emote, double Until)> emotes = new();

	/// <summary>Changes whenever anything below changes.</summary>
	public static int Revision { get; private set; }

	/// <summary>Raised on the client after <see cref="Revision"/> changes.</summary>
	public static event Action Changed;

	/// <summary>The host has sent this player's state at least once.</summary>
	public static bool Available => snapshot is not null;

	public static bool EmotesOn => snapshot?.EmotesOn == true;
	public static bool AfkOn => snapshot?.AfkOn == true;
	public static bool EventsOn => snapshot?.EventsOn == true;
	public static bool DrawsOn => snapshot?.DrawsOn == true;
	public static bool ChallengesOn => snapshot?.ChallengesOn == true;

	/// <summary>The emotes this player may use, in wheel order. Empty when emotes are off.</summary>
	public static IReadOnlyList<DrnEmote> Emotes =>
		EmotesOn ? snapshot.Emotes.Select( DrnEmotes.Find ).Where( e => e is not null ).ToList() : Array.Empty<DrnEmote>();

	/// <summary>The local player is marked away.</summary>
	public static bool Away => AfkOn && snapshot.Away;

	/// <summary>An inactivity warning is showing: the player has been idle and the action comes at <see cref="AfkSecondsLeft"/>.</summary>
	public static bool AfkWarning => AfkOn && snapshot.AfkActionAt > 0;

	/// <summary>Seconds until the AFK action, 0 when none is pending.</summary>
	public static int AfkSecondsLeft => AfkWarning ? SecondsUntil( snapshot.AfkActionAt ) : 0;

	/// <summary>"away" (the player will be marked away), "kick", or "" (warning only).</summary>
	public static string AfkAction => snapshot?.AfkAction ?? "";

	/// <summary>The running timed event, or null.</summary>
	public static DrnEventView Event => EventsOn ? snapshot.Event : null;

	/// <summary>The next scheduled event, or null.</summary>
	public static DrnEventView NextEvent => EventsOn ? snapshot.NextEvent : null;

	/// <summary>The open prize draw, or null.</summary>
	public static DrnDrawView Draw => DrawsOn ? snapshot.Draw : null;

	/// <summary>The next prize draw to open, or null.</summary>
	public static DrnDrawView NextDraw => DrawsOn ? snapshot.NextDraw : null;

	/// <summary>The local player's challenges for their current job. Empty when challenges are off.</summary>
	public static IReadOnlyList<DrnChallengeView> Challenges => ChallengesOn ? snapshot.Challenges : Array.Empty<DrnChallengeView>();

	/// <summary>Whole seconds from now until a host Unix time (0 once it has passed).</summary>
	public static int SecondsUntil( long unix ) =>
		unix <= 0 ? 0 : (int)Math.Clamp( unix - (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + clockOffset), 0, int.MaxValue );

	/// <summary>True when the player with this connection id is marked away (any client).</summary>
	public static bool IsAway( Guid connection ) => away.TryGetValue( connection, out var value ) && value;

	/// <summary>The pose or expression a player's pawn (GameObject id) is showing, or null.</summary>
	public static DrnEmote EmoteOf( Guid pawn, DrnEmoteKind kind ) =>
		emotes.TryGetValue( (pawn, kind), out var row ) && (row.Until <= 0 || RealTime.NowDouble < row.Until) ? DrnEmotes.Find( row.Emote ) : null;

	/// <summary>Every pawn currently showing an emote (client presenter).</summary>
	internal static IEnumerable<(Guid Pawn, DrnEmote Emote)> ActiveEmotes()
	{
		foreach ( var ((pawn, _), row) in emotes )
		{
			if ( row.Until > 0 && RealTime.NowDouble >= row.Until ) continue;
			if ( DrnEmotes.Find( row.Emote ) is { } emote ) yield return (pawn, emote);
		}
	}

	/// <summary>Ask the host to perform an emote. The host checks it again.</summary>
	public static void RequestEmote( string id )
	{
		if ( DrnEmotes.Find( id ) is null ) return;
		DrnActivitiesHost.RequestEmote( id );
	}

	/// <summary>Ask the host to stop the local player's emote.</summary>
	public static void StopEmote()
	{
		if ( Player.FindLocalPlayer() is { } local && local.IsValid() )
		{
			SetEmote( local.GameObject.Id, DrnEmoteKind.Pose, null, 0 );
			SetEmote( local.GameObject.Id, DrnEmoteKind.Face, null, 0 );
		}
		DrnActivitiesHost.StopEmote();
	}

	/// <summary>Enter the open prize draw. The host checks eligibility and answers with a notice and a new snapshot.</summary>
	public static void EnterDraw()
	{
		if ( Draw is not { CanEnter: true } draw || IsPending( DrawKey( draw ) ) ) return;
		SetPending( DrawKey( draw ), true );
		DrnActivitiesHost.EnterDraw( draw.Id );
	}

	/// <summary>Register for an event that takes registrations (<see cref="DrnEventView.CanRegister"/>). The host checks it again.</summary>
	public static void RegisterEvent( DrnEventView view )
	{
		if ( view is not { Registration: true, CanRegister: true } || IsPending( EventKey( view ) ) ) return;
		SetPending( EventKey( view ), true );
		DrnActivitiesHost.RegisterEvent( view.Id, view.StartsAt );
	}

	/// <summary>Cancel a registration before the event starts (<see cref="DrnEventView.CanCancel"/>).</summary>
	public static void CancelEvent( DrnEventView view )
	{
		if ( view is not { Registration: true, CanCancel: true } || IsPending( EventKey( view ) ) ) return;
		SetPending( EventKey( view ), false );
		DrnActivitiesHost.CancelEvent( view.Id, view.StartsAt );
	}

	// Requests awaiting the host's answer, so screens can show "Registering…" apart from a confirmed registration
	// (UI-Plan §26). Cleared when a snapshot shows the outcome, when the host refuses with a warning, or after 6 s.
	private static readonly Dictionary<string, (bool Want, double Until)> pending = new( StringComparer.Ordinal );

	/// <summary>A register or cancel request for this event is waiting for the host.</summary>
	public static bool EventPending( DrnEventView view ) => view is not null && IsPending( EventKey( view ) );

	/// <summary>An entry request for the open draw is waiting for the host.</summary>
	public static bool DrawPending => Draw is { } draw && IsPending( DrawKey( draw ) );

	private static string EventKey( DrnEventView view ) => $"event:{view.Id}@{view.StartsAt}";
	private static string DrawKey( DrnDrawView view ) => $"draw:{view.Id}@{view.OpensAt}";
	private static bool IsPending( string key ) => pending.TryGetValue( key, out var row ) && RealTime.NowDouble < row.Until;

	private static void SetPending( string key, bool want )
	{
		pending[key] = (want, RealTime.NowDouble + 6);
		Bump();
	}

	/// <summary>The host refused something: nothing is waiting any more.</summary>
	internal static void ClearPending()
	{
		if ( pending.Count == 0 ) return;
		pending.Clear();
		Bump();
	}

	internal static void Receive( DrnActivitiesSnapshot next )
	{
		if ( next is null ) return;
		clockOffset = next.ServerUnix - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		snapshot = next;
		foreach ( var (key, row) in pending.ToArray() )
		{
			var settled = RealTime.NowDouble >= row.Until;
			foreach ( var view in new[] { next.Event, next.NextEvent } )
				if ( view is not null && EventKey( view ) == key && view.Registered == row.Want ) settled = true;
			if ( next.Draw is { } draw && DrawKey( draw ) == key && draw.Entered == row.Want ) settled = true;
			if ( settled ) pending.Remove( key );
		}
		Bump();
	}

	internal static void SetAway( Guid connection, bool value )
	{
		if ( IsAway( connection ) == value ) return;
		if ( value ) away[connection] = true;
		else away.Remove( connection );
		Bump();
	}

	internal static void SetEmote( Guid pawn, DrnEmoteKind kind, string emote, float seconds )
	{
		if ( emote is null )
		{
			if ( !emotes.Remove( (pawn, kind) ) ) return;
		}
		else emotes[(pawn, kind)] = (emote, seconds > 0 ? RealTime.NowDouble + seconds : 0);
		Bump();
	}

	/// <summary>Forget everything (scene change, disconnect).</summary>
	internal static void Reset()
	{
		snapshot = null;
		pending.Clear();
		away.Clear();
		emotes.Clear();
		Bump();
	}

	private static void Bump()
	{
		Revision++;
		Changed?.Invoke();
	}
}
