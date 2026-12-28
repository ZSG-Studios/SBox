/// <summary>
/// A screen's design, shown flag and number are in properties: a Sandbox duplication (which
/// Blueprint also uses) carries them, and a pasted screen is held to the line length limit.
/// </summary>
public static class SignCopyTests
{
	public static string Run()
	{
		var check = new SignCheck();
		SignFixture.Reset();
		var origin = SignFixture.Origin() + Vector3.Left * 300f;
		var source = SignServerHost.Spawn( Connection.Local, SignFixture.Design( "Copied text" ), new Transform( origin ), null );
		GameObject copy = null;

		try
		{
			var screen = source.GetComponent<SignScreen>();
			screen.Shown = false;
			screen.Number = 7f;

			var data = DuplicationData.CreateFromObjects( new[] { source }, new Transform( origin ) );
			var json = Json.Serialize( data );
			check.True( json.Contains( "Copied text" ), "the duplication holds the text" );
			check.True( json.Contains( "SignScreen" ), "and the component" );

			copy = source.Clone( new Transform( origin + Vector3.Up * 100f ) );
			var copied = copy.GetComponent<SignScreen>();
			check.Equal( screen.Design, copied.Design, "design" );
			check.Equal( false, copied.Shown, "shown" );
			check.Equal( 7f, copied.Number, "number" );

			SignServerHost.Policy().MaxCharsPerLine = 6;
			copied.Admitted = false;
			SignServerHost.Arrived( copied );
			check.Equal( "Copied", copied.Current().Lines[0].Text, "a pasted screen is cut to the policy" );

			SignServerHost.Policy().MaxCharsPerLine = 128;
			copied.Admitted = false;
			copied.Number = float.NaN;
			SignServerHost.Arrived( copied );
			check.Equal( 0f, copied.Number, "a number that isn't finite is zeroed" );

			SignServerHost.Policy().MaxScreensPerPlayer = 1;
			screen.Admitted = true;
			copied.Admitted = false;
			// A paste gets its owner from Sandbox's duplicator; a bare clone has none.
			Ownable.Set( copy, Connection.Local );
			SignServerHost.Arrived( copied );
			check.True( copy.IsDestroyed || !copy.IsValid(), "past the limit, the paste is removed" );
			SignServerHost.Policy().Reset();

			var junk = source.Clone( new Transform( origin + Vector3.Up * 200f ) );
			junk.GetComponent<SignScreen>().Design = "nonsense";
			SignServerHost.Arrived( junk.GetComponent<SignScreen>() );
			check.True( junk.IsDestroyed || !junk.IsValid(), "a design that doesn't parse is removed" );

			var prop = SignFixture.Prop( origin + Vector3.Forward * 100f );
			var welded = SignServerHost.Spawn( Connection.Local, SignFixture.Design( "Welded" ), new Transform( origin + Vector3.Forward * 130f ), prop );
			var loose = welded.GetComponent<SignScreen>();
			welded.GetComponentInChildren<FixedJoint>().Body = null;
			loose.Admitted = false;
			SignServerHost.Arrived( loose );
			check.True( !welded.GetComponent<Rigidbody>().MotionEnabled, "without its weld target a screen is frozen" );
			SignFixture.Destroy( welded );

			// Moved by physgun, the weld is on the screen itself.
			var moved = SignServerHost.Spawn( Connection.Local, SignFixture.Design( "Moved" ), new Transform( origin + Vector3.Forward * 160f ), prop );
			moved.GetComponentInChildren<FixedJoint>().GameObject.DestroyImmediate();
			var own = moved.AddComponent<FixedJoint>();
			own.Body = null;
			moved.GetComponent<SignScreen>().Admitted = false;
			SignServerHost.Arrived( moved.GetComponent<SignScreen>() );
			check.True( moved.IsValid() && !moved.IsDestroyed && !own.IsValid(), "only the dead weld is removed, not the screen" );
			check.True( !moved.GetComponent<Rigidbody>().MotionEnabled, "which stays where it is" );
			SignFixture.Destroy( moved );
			SignFixture.Destroy( prop );
		}
		finally
		{
			SignFixture.Reset();
			SignFixture.Destroy( source );
			SignFixture.Destroy( copy );
		}
		return check.Result();
	}
}
