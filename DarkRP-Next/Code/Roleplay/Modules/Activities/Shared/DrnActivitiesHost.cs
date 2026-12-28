namespace DarkRPNext;

/// <summary>What happened to one reward payment.</summary>
public enum DrnRewardResult
{
	/// <summary>Not tried yet, or the ledger or the player's profile can't answer now: try again later with the same receipt.</summary>
	Unavailable,
	/// <summary>Committed now, or earlier under the same receipt.</summary>
	Paid,
	/// <summary>The ledger refused it (for example the city treasury is short). Dropped and logged.</summary>
	Refused,
	/// <summary>The city's daily cap on treasury-paid rewards is used up: kept and tried again after 00:00 UTC.</summary>
	OverCap
}

/// <summary>
/// Activities, host side: emotes, AFK and inactivity, timed events, prize draws and job challenges. One system per
/// scene. Its logic runs only on the host of a real game: the dedicated server, or the editor host in the dev session
/// (<see cref="Active"/>). Clients send requests through static RPCs and receive an owner-only snapshot
/// (<see cref="DrnActivities"/>), plus emotes and away flags for everyone. Profiles, the ledger and the policy file are
/// reached through backend hooks: DrnActivitiesHost.Server.cs on the dedicated host and DrnActivitiesHost.Dev.cs in
/// the editor dev session. See Docs/Architecture.md, "Activities".
/// </summary>
public sealed partial class DrnActivitiesHost : GameObjectSystem<DrnActivitiesHost>
{
	private static DrnActivitiesRules rules = DrnActivitiesRules.Defaults;

	/// <summary>The rules in force (defaults until the dedicated host reads darkrp/activities.json).</summary>
	public static DrnActivitiesRules Rules => rules;

	/// <summary>Where the rules came from, for rp_activities_status.</summary>
	internal static string RulesSource { get; set; } = "defaults";

	/// <summary>True on the host of a real game: the dedicated server, or the editor host in the dev session.</summary>
	public static bool Active => Networking.IsHost && (Application.IsDedicatedServer || DrnDevSession.Active);

	private sealed class Visitor
	{
		internal Connection Owner;
		internal long Account;
		internal double Joined, LastActive, ActiveSeconds, JobSeconds, NextRequest, NextSend;
		internal Guid Pawn;
		internal Vector3 LastPosition;
		internal Angles LastLook;
		internal bool Sampled, Warned, Away;
		internal string Job = "";
		internal string LastSnapshot;
		internal double LastSentAt;
		// Emotes: one pose and one expression at a time.
		internal string Pose, Face;
		internal Guid EmotePawn;
		internal Vector3 PoseOrigin;
		internal double FaceUntil, NextEmote;
	}

	private readonly Dictionary<Guid, Visitor> visitors = new();
	private readonly List<Player> pawns = new();
	private double nextTick = double.NegativeInfinity, lastTick = double.NaN;
	private bool started;

	public DrnActivitiesHost( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 20, Tick, "DarkRP activities" );
	}

	/// <summary>Host: publish a validated set of rules. An invalid set is refused and the current rules stay.</summary>
	internal static bool Apply( DrnActivitiesRules next, string source, out string error )
	{
		error = next is null ? "No rules." : next.Validate();
		if ( error is not null ) return false;
		rules = next;
		RulesSource = source;
		if ( Current is { } host ) host.RulesChanged();
		return true;
	}

	private void RulesChanged()
	{
		foreach ( var visitor in visitors.Values )
		{
			visitor.LastSnapshot = null;
			if ( !EmotesAllowed() ) ClearEmotes( visitor );
			if ( !AfkOn() )
			{
				visitor.Warned = false;
				if ( visitor.Away ) SetAway( visitor, false );
			}
		}
		ScheduleRulesChanged();
	}

	private static bool On => rules.Enabled;
	private static bool AfkOn() => On && rules.Afk.Enabled;
	private static bool EmotesAllowed() => On && rules.Emotes.Enabled && DrnEmotes.Allowed( rules.Emotes.Allowed ).Any();

	private bool LiveScene => Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor && ReferenceEquals( Scene, Game.ActiveScene );

	private void Tick()
	{
		if ( !Active || !LiveScene ) return;
		var now = RealTime.NowDouble;
		if ( now < nextTick ) return;
		nextTick = now + 0.25;
		var dt = double.IsFinite( lastTick ) ? Math.Clamp( now - lastTick, 0, 1 ) : 0;
		lastTick = now;

		if ( !started )
		{
			started = true;
			BackendStart( this );
		}

		Roster( now );
		foreach ( var visitor in visitors.Values.ToArray() )
		{
			if ( !visitors.ContainsKey( visitor.Owner.Id ) ) continue;
			SampleActivity( visitor, now, dt );
			EmoteTick( visitor, now );
		}
		ScheduleTick( now );
		PayoutTick( now );
		SnapshotTick( now );
	}

	public override void Dispose()
	{
		if ( started )
		{
			SaveNow();
			BackendStop( this );
		}
		base.Dispose();
	}

	// Track every connected player whose profile is ready; forget the ones who left.
	private void Roster( double now )
	{
		pawns.Clear();
		foreach ( var player in Scene.GetAllComponents<Player>() )
			if ( player.IsValid() && !player.GameObject.IsDestroyed ) pawns.Add( player );

		foreach ( var connection in Connection.All )
		{
			if ( connection is null || !connection.IsActive || visitors.ContainsKey( connection.Id ) ) continue;
			if ( Application.IsDedicatedServer && connection == Connection.Local ) continue;
			if ( !Ready( connection ) ) continue;
			var visitor = new Visitor
			{
				Owner = connection, Account = AccountOf( connection ), Joined = now, LastActive = now, NextSend = now
			};
			visitors[connection.Id] = visitor;
			Introduce( visitor );
		}

		foreach ( var visitor in visitors.Values.ToArray() )
		{
			var owner = visitor.Owner;
			if ( owner.IsActive && ReferenceEquals( Connection.Find( owner.Id ), owner ) ) continue;
			ClearEmotes( visitor );
			if ( visitor.Away ) BroadcastAway( owner.Id, false );
			visitors.Remove( owner.Id );
		}
	}

	private static long AccountOf( Connection connection )
	{
		var account = (long)connection.SteamId.Value;
		StandInAccount( connection, ref account );
		return account > 0 ? account : 0;
	}

	private static bool Ready( Connection connection )
	{
		var ready = false;
		BackendReady( connection, ref ready );
		return ready;
	}

	private string JobOf( Connection connection )
	{
		var job = PlayerData.For( connection )?.PublicJobId ?? "";
		BackendJob( connection, ref job );
		return job ?? "";
	}

	private Player PawnOf( Connection connection )
	{
		foreach ( var player in pawns )
			if ( player.IsValid() && player.Network.Owner == connection ) return player;
		return null;
	}

	// A newcomer learns who is away and who is emoting.
	private void Introduce( Visitor visitor )
	{
		foreach ( var other in visitors.Values )
		{
			if ( other == visitor ) continue;
			using ( Rpc.FilterInclude( visitor.Owner ) )
			{
				if ( other.Away ) ReceiveAway( other.Owner.Id, true );
				if ( other.Pose is not null ) ReceiveEmote( other.EmotePawn, other.Pose, 0 );
				var faceLeft = (float)(other.FaceUntil - RealTime.NowDouble);
				if ( other.Face is not null && faceLeft > 0 ) ReceiveEmote( other.EmotePawn, other.Face, faceLeft );
			}
		}
	}

	/// <summary>Host: this player's client started over, so show it the others again.</summary>
	internal void Reintroduce( Guid connection )
	{
		if ( !visitors.TryGetValue( connection, out var visitor ) ) return;
		visitor.LastSnapshot = null;
		Introduce( visitor );
	}

	// ---- AFK and inactivity ----

	private void SampleActivity( Visitor visitor, double now, double dt )
	{
		var pawn = PawnOf( visitor.Owner );
		var alive = pawn.IsValid() && pawn.Health > 0;
		var moved = false;
		if ( alive )
		{
			var position = pawn.WorldPosition;
			var look = pawn.Controller.IsValid() ? pawn.Controller.EyeAngles : default;
			if ( !visitor.Sampled || pawn.GameObject.Id != visitor.Pawn )
				moved = true;
			else if ( position.Distance( visitor.LastPosition ) > rules.Afk.MovementTolerance
				|| MathF.Abs( Angles.NormalizeAngle( look.yaw - visitor.LastLook.yaw ) ) > 1.5f
				|| MathF.Abs( look.pitch - visitor.LastLook.pitch ) > 1.5f )
				moved = true;
			visitor.Sampled = true;
			visitor.Pawn = pawn.GameObject.Id;
			visitor.LastPosition = position;
			visitor.LastLook = look;
		}
		if ( moved ) MarkActive( visitor, now );

		visitor.Job = JobOf( visitor.Owner );
		var idle = now - visitor.LastActive;
		if ( !visitor.Away )
		{
			visitor.ActiveSeconds += dt;
			// Job minutes: alive, in a job, and not idle long enough to be warned.
			if ( alive && !string.IsNullOrEmpty( visitor.Job ) && idle < rules.Afk.WarnSeconds )
			{
				visitor.JobSeconds += dt;
				while ( visitor.JobSeconds >= 60 )
				{
					visitor.JobSeconds -= 60;
					RecordFor( visitor, DrnActivityMetrics.JobMinutes, 1 );
				}
			}
		}

		if ( !AfkOn() ) return;
		if ( !visitor.Warned && !visitor.Away && idle >= rules.Afk.WarnSeconds )
		{
			visitor.Warned = true;
			visitor.LastSnapshot = null;
			var left = Math.Max( 0, rules.Afk.ActionSeconds - (int)idle );
			Notice( visitor.Owner, "hourglass_bottom", rules.Afk.Action switch
			{
				"kick" => $"You seem to be away. Move or look around within {Clock( left )} to stay connected.",
				"away" => $"You seem to be away. Move or look around within {Clock( left )} or you'll be marked away.",
				_ => "You seem to be away. Move or look around to check in."
			}, 1, 10 );
		}
		if ( !visitor.Away && idle >= rules.Afk.ActionSeconds ) TakeAfkAction( visitor );
	}

	private void MarkActive( Visitor visitor, double now )
	{
		visitor.LastActive = now;
		if ( visitor.Warned )
		{
			visitor.Warned = false;
			visitor.LastSnapshot = null;
		}
		if ( visitor.Away )
		{
			SetAway( visitor, false );
			Notice( visitor.Owner, "waving_hand", "Welcome back. You're no longer marked away.", 0, 5 );
		}
	}

	private void TakeAfkAction( Visitor visitor )
	{
		var action = rules.Afk.Action;
		if ( action == "none" ) return;
		if ( action == "kick" && CanKick( visitor.Owner ) )
		{
			Log.Info( $"[drn.activities] kicked {visitor.Account} for inactivity ({rules.Afk.ActionSeconds}s)" );
			ClearEmotes( visitor );
			visitor.Owner.Kick( "Disconnected for inactivity." );
			return;
		}
		SetAway( visitor, true );
		ClearEmotes( visitor );
		Notice( visitor.Owner, "bedtime", "You're marked away. Move or look around to come back.", 1, 6 );
		ReleaseJob( visitor );
	}

	// Away players give their job seat back (Afk.ReturnToCitizen). Server's job rules decide; a refusal changes nothing.
	private void ReleaseJob( Visitor visitor )
	{
		var afk = rules.Afk;
		var job = visitor.Job;
		if ( !afk.ReturnToCitizen || string.IsNullOrEmpty( job ) || job == "drn.citizen" || afk.KeepJobs?.Contains( job ) == true ) return;
		var done = false;
		var refusal = "unavailable";
		try { BackendReturnToCitizen( visitor.Owner, "drn.activities.afk", ref done, ref refusal ); }
		catch ( Exception e )
		{
			Log.Warning( $"[drn.activities] return to Citizen for {visitor.Account} threw: {e.Message}" );
			return;
		}
		if ( !done )
		{
			Log.Info( $"[drn.activities] {visitor.Account} kept {job} while away: {refusal}" );
			return;
		}
		Log.Info( $"[drn.activities] {visitor.Account} returned to Citizen from {job} for inactivity" );
		visitor.Job = JobOf( visitor.Owner );
		visitor.LastSnapshot = null;
		Notice( visitor.Owner, "work_off", "You were returned to Citizen while away, so your job is free for others. Pick a job again on the Jobs page.", 1, 10 );
	}

	private bool CanKick( Connection owner )
	{
		if ( !Application.IsDedicatedServer || owner == Connection.Local ) return false;
		if ( rules.Afk.ExemptAdmins && Permissions.Has( owner, Permissions.Admin ) ) return false;
		return rules.Afk.KickMinPlayers <= 0 || visitors.Count >= rules.Afk.KickMinPlayers;
	}

	private void SetAway( Visitor visitor, bool away )
	{
		if ( visitor.Away == away ) return;
		visitor.Away = away;
		visitor.Warned = false;
		visitor.LastSnapshot = null;
		BroadcastAway( visitor.Owner.Id, away );
	}

	internal static string Clock( int seconds ) => seconds >= 60 ? $"{seconds / 60}:{seconds % 60:00}" : $"{seconds} s";

	// ---- Requests from clients ----

	private Visitor Caller( Connection caller, double spacing = 0.2 )
	{
		if ( !Active || !LiveScene || caller is null || !visitors.TryGetValue( caller.Id, out var visitor )
			|| !ReferenceEquals( visitor.Owner, caller ) || !Ready( caller ) ) return null;
		var now = RealTime.NowDouble;
		if ( now < visitor.NextRequest ) return null;
		visitor.NextRequest = now + spacing;
		return visitor;
	}

	// Requests from players. The dedicated build runs the work (…OnHost); client builds only forward to the editor dev
	// session's stand-ins (DrnActivitiesHost.Requests.Dev.cs), which do nothing unless DrnDevSession.Active.

	[Rpc.Host]
	internal static void RequestEmote( string id )
	{
#if SERVER
		RequestEmoteOnHost( Rpc.Caller, id );
#else
		DevRequestEmote( Rpc.Caller, id );
#endif
	}

	[Rpc.Host]
	internal static void StopEmote()
	{
#if SERVER
		StopEmoteOnHost( Rpc.Caller );
#else
		DevStopEmote( Rpc.Caller );
#endif
	}

	[Rpc.Host]
	internal static void EnterDraw( string id )
	{
#if SERVER
		EnterDrawOnHost( Rpc.Caller, id );
#else
		DevEnterDraw( Rpc.Caller, id );
#endif
	}

	[Rpc.Host]
	internal static void RegisterEvent( string id, long start )
	{
#if SERVER
		RegisterEventOnHost( Rpc.Caller, id, start );
#else
		DevRegisterEvent( Rpc.Caller, id, start );
#endif
	}

	[Rpc.Host]
	internal static void CancelEvent( string id, long start )
	{
#if SERVER
		CancelEventOnHost( Rpc.Caller, id, start );
#else
		DevCancelEvent( Rpc.Caller, id, start );
#endif
	}

	[Rpc.Host]
	internal static void RequestSnapshot()
	{
#if SERVER
		RequestSnapshotOnHost( Rpc.Caller );
#else
		DevRequestSnapshot( Rpc.Caller );
#endif
	}

	private static void RequestEmoteOnHost( Connection caller, string id )
	{
		if ( Current is { } host && host.Caller( caller ) is { } visitor ) host.StartEmote( visitor, id );
	}

	private static void StopEmoteOnHost( Connection caller )
	{
		if ( Current is { } host && host.Caller( caller, 0.05 ) is { } visitor ) host.ClearEmotes( visitor );
	}

	private static void EnterDrawOnHost( Connection caller, string id )
	{
		if ( Current is { } host && host.Caller( caller, 0.5 ) is { } visitor ) host.Enter( visitor, id );
	}

	private static void RegisterEventOnHost( Connection caller, string id, long start )
	{
		if ( Current is { } host && host.Caller( caller, 0.5 ) is { } visitor ) host.Register( visitor, id, start );
	}

	private static void CancelEventOnHost( Connection caller, string id, long start )
	{
		if ( Current is { } host && host.Caller( caller, 0.5 ) is { } visitor ) host.Cancel( visitor, id, start );
	}

	private static void RequestSnapshotOnHost( Connection caller )
	{
		if ( Current is { } host && host.Caller( caller, 1 ) is { } visitor ) visitor.LastSnapshot = null;
	}

	// ---- Messages to clients ----

	private void SnapshotTick( double now )
	{
		foreach ( var visitor in visitors.Values )
		{
			if ( now < visitor.NextSend ) continue;
			visitor.NextSend = now + 0.5;
			var snapshot = Build( visitor );
			snapshot.ServerUnix = 0;
			var compare = snapshot.Encode();
			if ( compare == visitor.LastSnapshot && now - visitor.LastSentAt < 30 ) continue;
			visitor.LastSnapshot = compare;
			visitor.LastSentAt = now;
			snapshot.ServerUnix = Unix;
			using ( Rpc.FilterInclude( visitor.Owner ) )
				ReceiveSnapshot( visitor.Owner.Id, snapshot.Encode() );
		}
	}

	private DrnActivitiesSnapshot Build( Visitor visitor )
	{
		var snapshot = new DrnActivitiesSnapshot
		{
			EmotesOn = EmotesAllowed(),
			AfkOn = AfkOn(),
			EventsOn = On && rules.Events.Enabled && (rules.Events.List?.Length ?? 0) > 0,
			DrawsOn = On && rules.Draws.Enabled && (rules.Draws.List?.Length ?? 0) > 0,
			ChallengesOn = On && rules.Challenges.Enabled && (rules.Challenges.List?.Length ?? 0) > 0,
		};
		if ( snapshot.EmotesOn ) snapshot.Emotes = DrnEmotes.Allowed( rules.Emotes.Allowed ).Select( e => e.Id ).ToArray();
		if ( snapshot.AfkOn )
		{
			snapshot.Away = visitor.Away;
			snapshot.AfkAction = rules.Afk.Action == "none" ? "" : rules.Afk.Action == "kick" && !CanKick( visitor.Owner ) ? "away" : rules.Afk.Action;
			if ( visitor.Warned && rules.Afk.Action != "none" )
				snapshot.AfkActionAt = Unix
					+ Math.Max( 0, (long)(rules.Afk.ActionSeconds - (RealTime.NowDouble - visitor.LastActive)) );
		}
		BuildSchedule( visitor, snapshot );
		if ( snapshot.ChallengesOn ) snapshot.Challenges = BuildChallenges( visitor );
		return snapshot;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveSnapshot( Guid recipient, string json )
	{
		if ( !ForMe( recipient ) ) return;
		if ( DrnActivitiesSnapshot.Decode( json ) is { } snapshot ) DrnActivities.Receive( snapshot );
	}

	private static void BroadcastAway( Guid connection, bool away ) => ReceiveAway( connection, away );

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveAway( Guid connection, bool away )
	{
		if ( Application.IsDedicatedServer ) return;
		DrnActivities.SetAway( connection, away );
	}

	/// <summary>Host: a private toast for one player. Tone 0 = normal, 1 = warning, 2 = good news.</summary>
	internal static void Notice( Connection owner, string icon, string text, int tone, float seconds = 5 )
	{
		if ( owner is null || string.IsNullOrEmpty( text ) ) return;
		using ( Rpc.FilterInclude( owner ) )
			ReceiveNotice( owner.Id, icon ?? "", text, tone, seconds );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveNotice( Guid recipient, string icon, string text, int tone, float seconds )
	{
		if ( !ForMe( recipient ) || text is null || text.Length > 200 ) return;
		// A warning answers a refused request: the card stops showing it as waiting.
		if ( tone == 1 ) DrnActivities.ClearPending();
		ShowNotice( icon, text, tone, seconds );
	}

	/// <summary>Host: a toast for every player (an event starts, a draw opens or is drawn).</summary>
	internal static void Announce( string icon, string text, float seconds = 6 ) => ReceiveAnnouncement( icon ?? "", text, seconds );

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveAnnouncement( string icon, string text, float seconds )
	{
		if ( Application.IsDedicatedServer || text is null || text.Length > 200 ) return;
		// City-wide news is chatter: Settings · Notifications · Important drops it; the Activities card still lists it.
		ShowNotice( icon, text, 0, seconds, chatter: true );
	}

	private static void ShowNotice( string icon, string text, int tone, float seconds, bool chatter = false )
	{
#if !SERVER
		var kind = tone == 1 ? DarkRPNext.Client.DrnNotifyKind.Warning : tone == 2 ? DarkRPNext.Client.DrnNotifyKind.Success : DarkRPNext.Client.DrnNotifyKind.Info;
		DarkRPNext.Client.DrnNotify.Show( kind, text, icon: string.IsNullOrEmpty( icon ) ? "info" : icon, seconds: Math.Clamp( seconds, 2, 15 ), chatter: chatter );
#endif
	}

	private static bool ForMe( Guid recipient ) =>
		!Application.IsDedicatedServer && recipient != Guid.Empty && Connection.Local is { } local && local.Id == recipient;

	// ---- Backend hooks: DrnActivitiesHost.Server.cs (dedicated) or DrnActivitiesHost.Dev.cs (editor dev session) ----

	static partial void BackendStart( DrnActivitiesHost host );
	static partial void BackendStop( DrnActivitiesHost host );
	static partial void BackendReady( Connection owner, ref bool ready );
	static partial void BackendJob( Connection owner, ref string job );
	static partial void BackendPay( Connection owner, long account, int amount, Guid receipt, bool city, ref DrnRewardResult result );
	static partial void StandInAccount( Connection owner, ref long account );
	/// <summary>
	/// Return an away player to Citizen. Dedicated host: Server's GameManager.ReturnToCitizen (d914ea4, R-66);
	/// Editor dev session: a stand-in that clears the dev job. Done false leaves the job; refusal is a short reason for the log.
	/// </summary>
	static partial void BackendReturnToCitizen( Connection owner, string reason, ref bool done, ref string refusal );
	static partial void BackendLoad( ref string json );
	static partial void BackendSave( string json );
}
