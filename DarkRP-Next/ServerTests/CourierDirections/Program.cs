// U3-47, courier directions: the parcel's address, direction and distance, pay and time, from the host to the page line.
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		checks++;
	}

	const float m = DrnMedicalRules.UnitsPerMetre;
	var me = new Player { WorldPosition = new Vector3( 100, 200, 0 ) };
	Player.Local = me;
	// The page line for what the host holds, after the wire.
	string Line( ServiceSpot to, double readyIn = 0, double expiresIn = 600 )
	{
		var sent = Host.Snapshot( new Parcel( Guid.NewGuid(), "drn.courier", to, 92, Host.ServiceNow + readyIn, Host.ServiceNow + expiresIn ) );
		var back = DrnServiceWire.UnpackParcel( DrnServiceWire.Pack( sent ) );
		// Positions travel to a tenth of a unit.
		Check( back is { } b && b with { Drop = sent.Drop } == sent && Math.Abs( b.Drop.x - sent.Drop.x ) <= 0.1f && Math.Abs( b.Drop.y - sent.Drop.y ) <= 0.1f, "the parcel survives the wire" );
		return Page.Show( back.Value );
	}
	ServiceSpot At( float north, float east, string title = "Mrs. Alvarez", string address = "14 Harbor Street" ) =>
		new( title, address, new Vector3( 100 + north * m, 200 - east * m, 0 ) );

	foreach ( var (north, east, words) in new[] {
		(40f, 0f, "40 m north"), (-40f, 0f, "40 m south"), (0f, 40f, "40 m east"), (0f, -40f, "40 m west"),
		(300f, 300f, "420 m north-east"), (-300f, -300f, "420 m south-west") } )
		{ var line = Line( At( north, east ) ); Check( line.StartsWith( $"14 Harbor Street · {words} · $92 · expires in " ), $"address, then {words}, pay and time: {line}" ); }

	Check( Line( At( 0, 0 ) ).Contains( " · here · " ), "at the door it says here" );
	var soon = Line( At( 40, 0 ), readyIn: 30 );
	Check( soon.Contains( "hand over in " ) && !soon.Contains( "expires" ), "too soon to hand over: says when" );
	Check( Line( At( 40, 0 ), expiresIn: -5 ).EndsWith( " · expired" ), "a lapsed parcel says so" );
	Check( Line( At( 40, 0, address: "" ) ).StartsWith( "40 m north · " ), "no address: the direction still leads" );
	me.WorldPosition = new Vector3( 100 + 40 * m, 200, 0 );
	Check( Line( At( 100, 0 ) ).Contains( "60 m north" ), "the distance follows the courier" );
	Player.Local = null;
	var dead = Line( At( 40, 0 ) );
	Check( dead.StartsWith( "14 Harbor Street · $92 · " ), "no body in the world: address without a direction" );
	Check( Host.Snapshot( new Parcel( Guid.NewGuid(), "drn.courier", At( 1, 1, title: "" ), 1, 0, 0 ) ).Recipient == "Resident", "an unnamed recipient is Resident" );

	Console.WriteLine( $"CourierDirections: {checks} checks passed" );
} );

public record struct Vector3( float x, float y, float z )
{
	public static Vector3 Zero => default;
}
public sealed record ServiceSpot( string Title, string Address, Vector3 Position );
public sealed record Parcel( Guid Id, string Business, ServiceSpot Recipient, int Pay, double ReadyAt, double Expires );
public sealed class Player
{
	public static Player Local;
	public Vector3 WorldPosition;
	public static Player FindLocalPlayer() => Local;
}
public static class Validity { public static bool IsValid( this Player p ) => p is not null; }
public static partial class Page { public static string Show( DrnCourierParcel parcel ) => ParcelDetail( parcel ); }
public static partial class Host
{
	public const double ServiceNow = 5000;
	private static long ServiceUnix( double real ) => DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (long)Math.Round( real - ServiceNow );
}

// The request id is set by the game's medical flow, which this suite does not compile.
internal static class UnsentOffer { internal static MedicalOffer New() => new() { Request = default }; }
