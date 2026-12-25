namespace DarkRPNext;

/// <summary>
/// Proximity voice (UI-Plan §27, P-21). The host sets the range (<c>VoiceRange</c> in darkrp/communication.json) and
/// sends it to every client. Each client fades every player's voice out at that range, a speaker sends voice only to
/// players in range, and a listener drops voice from anyone out of range (Sandbox's voice component calls
/// <see cref="OutOfRange"/> and <see cref="Hears"/> through the <c>SandboxVoice</c> partial). HUD and Scoreboard read
/// <see cref="IsTalking"/> and <see cref="TalkingNearby"/> for the speaking indicator. Range 0 keeps Sandbox's map-wide voice.
/// </summary>
public static class DrnCommsVoice
{
	/// <summary>Extra world units on top of the range, so players at the edge don't flicker in and out.</summary>
	public const float Slack = 64;

	/// <summary>Voice range in world units from the host; 0 when the server keeps Sandbox's map-wide voice.</summary>
	public static int Range { get; private set; }

	/// <summary>Raised on every client when the host's range arrives or changes.</summary>
	public static event Action Changed;

	internal static void Receive( int range )
	{
		range = Math.Clamp( range, 0, 100_000 );
		if ( range == Range ) return;
		Range = range;
		Changed?.Invoke();
	}

	/// <summary>Where <paramref name="connection"/>'s player stands, or null without a live player.</summary>
	public static Vector3? PositionOf( Connection connection )
	{
		if ( connection is null || Game.ActiveScene is not { } scene ) return null;
		foreach ( var p in scene.GetAll<Player>() )
			if ( p.IsValid() && !p.GameObject.IsDestroyed && ReferenceEquals( p.Network.Owner, connection ) ) return p.WorldPosition;
		return null;
	}

	/// <summary>Set by the staff camera while spectating: voice is heard as the watched player hears it.</summary>
	internal static Vector3? ListenFrom { get; set; }

	private static Vector3? ListenerPosition() =>
		ListenFrom ?? PositionOf( Connection.Local ) ?? (Game.ActiveScene?.Camera is { } camera && camera.IsValid() ? camera.WorldPosition : null);

	/// <summary>Listener side: may the local player hear <paramref name="speaker"/>? Always true with range 0.</summary>
	public static bool Hears( Connection speaker )
	{
		if ( Range <= 0 || speaker is null || ReferenceEquals( speaker, Connection.Local ) ) return true;
		if ( PositionOf( speaker ) is not { } from || ListenerPosition() is not { } at ) return false;
		return from.Distance( at ) <= Range + Slack;
	}

	/// <summary>
	/// Speaker side: connections the local player's voice must not be sent to. Empty with range 0. With a range, a player
	/// without a live body (dead) is heard by nobody, the same rule <see cref="Hears"/> applies on the listener side.
	/// </summary>
	public static IEnumerable<Connection> OutOfRange()
	{
		if ( Range <= 0 ) return Array.Empty<Connection>();
		var from = PositionOf( Connection.Local );
		return Connection.All.Where( c => c is not null && !ReferenceEquals( c, Connection.Local )
			// Staff who may spectate get a living speaker's voice at any range; their own client decides what they hear.
			&& (from is not { } f || (!DrnStaffAdmin.IsVoiceListener( c.Id ) && (PositionOf( c ) is not { } p || p.Distance( f ) > Range + Slack))) ).ToArray();
	}

	private static Voice VoiceOf( Connection connection )
	{
		if ( connection is null || Game.ActiveScene is not { } scene ) return null;
		foreach ( var v in scene.GetAll<Voice>() )
			if ( v.IsValid() && ReferenceEquals( v.Network.Owner, connection ) ) return v;
		return null;
	}

	/// <summary>
	/// Is <paramref name="connection"/> talking right now, as this client hears it? The local player counts while
	/// recording; others while their voice played in the last half second (so nobody out of range or muted shows).
	/// </summary>
	public static bool IsTalking( Connection connection )
	{
		var voice = VoiceOf( connection );
		if ( !voice.IsValid() ) return false;
		return ReferenceEquals( connection, Connection.Local ) ? voice.IsRecording : voice.LastPlayed < 0.5f;
	}

	/// <summary>Other players this client hears talking now, nearest first.</summary>
	public static IReadOnlyList<Connection> TalkingNearby()
	{
		if ( Game.ActiveScene is not { } scene ) return Array.Empty<Connection>();
		var at = ListenerPosition();
		return scene.GetAll<Voice>()
			.Where( v => v.IsValid() && v.Network.Owner is { } o && !ReferenceEquals( o, Connection.Local ) && v.LastPlayed < 0.5f )
			.Select( v => v.Network.Owner ).Distinct()
			.OrderBy( c => at is { } a && PositionOf( c ) is { } p ? p.Distance( a ) : float.MaxValue )
			.ToArray();
	}
}

/// <summary>Every client: fade each player's voice out at the host's range; restore Sandbox's own distance at range 0.</summary>
public sealed class DrnCommsVoiceSystem : GameObjectSystem<DrnCommsVoiceSystem>
{
	private readonly Dictionary<Voice, float> original = new();
	private double next;

	public DrnCommsVoiceSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 22, Tick, "DarkRP proximity voice" );
	}

	private void Tick()
	{
		if ( Scene.IsEditor || RealTime.NowDouble < next ) return;
		next = RealTime.NowDouble + 0.5;
		foreach ( var gone in original.Keys.Where( v => !v.IsValid() ).ToArray() ) original.Remove( gone );
		var range = DrnCommsVoice.Range;
		foreach ( var voice in Scene.GetAll<Voice>() )
		{
			if ( !voice.IsValid() ) continue;
			if ( range > 0 )
			{
				original.TryAdd( voice, voice.Distance );
				if ( voice.Distance != range ) voice.Distance = range;
			}
			else if ( original.Remove( voice, out var distance ) ) voice.Distance = distance;
		}
	}
}
