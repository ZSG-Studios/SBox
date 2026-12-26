/// <summary>
/// Where the push arrow of a force part goes, for a placed part and for the one about to be placed:
/// it points the way a positive number pushes. A debug overlay, so Cameras don't show it.
/// </summary>
public static class CircuitPushArrow
{
	/// <summary>How far an arrow at a part that pushes into its own surface stops from the part's middle.</summary>
	public const float Gap = 7;

	public static Color Tone() => "#ff5a4f";

	/// <summary>40 units at 1500 units/s², shorter for a weak push and longer for a strong one.</summary>
	public static float Length( float push ) => Math.Clamp( 20 + push / 75, 24, 60 );

	/// <summary>
	/// The space a part's push is published in: its own, but for a wheel the prop's it is on, because the
	/// wheel itself rolls.
	/// </summary>
	public static Rotation Frame( CircuitForcePart part )
	{
		if ( part is CircuitWheel wheel )
		{
			var joint = wheel.Joint;
			if ( joint.IsValid() && joint.Body.IsValid() ) return joint.Body.WorldRotation;
		}
		return part.WorldRotation;
	}

	/// <summary>
	/// Where an arrow along <paramref name="push"/> starts. One that points into the prop would be hidden
	/// inside it, so it ends at the part's face (<paramref name="face"/> is the way out) instead.
	/// </summary>
	public static Vector3 Tail( Vector3 part, Vector3 face, Vector3 push )
	{
		var along = push.Normal;
		if ( Vector3.Dot( along, face ) > -0.1f ) return part;
		return part + face * Gap - along * Length( push.Length );
	}

	/// <summary>Across the arrow and flat to the eye, so its head never turns edge on.</summary>
	public static Vector3 Side( Vector3 push, CameraComponent camera )
	{
		var view = camera.IsValid() ? camera.WorldRotation.Forward : Vector3.Forward;
		var side = Vector3.Cross( push.Normal, view );
		if ( side.Length < 0.1f ) side = Vector3.Cross( push.Normal, camera.IsValid() ? camera.WorldRotation.Up : Vector3.Up );
		return side.Normal;
	}

	/// <summary>
	/// What On would push with for part <paramref name="id"/> placed facing <paramref name="face"/> with the
	/// copied <paramref name="settings"/> on a prop turned like <paramref name="prop"/>, or zero for a part
	/// without an arrow. Frozen on the world only a Force Beam and a Magnet still move something.
	/// </summary>
	public static Vector3 Placed( string id, Vector3 face, CircuitPushSettings settings, Rotation prop, bool onWorld )
	{
		switch ( id )
		{
			case "physics.forcer": return face * 1000;
			case "physics.magnet": return -face * 1000;
			case "physics.hoverball": return onWorld ? Vector3.Zero : Vector3.Up * 1000;
			case "physics.vector_thruster":
				if ( onWorld ) return Vector3.Zero;
				if ( settings.NewPush ) return -face * settings.Thrust;
				// The old rule: a Thrust of 0 stands for the default.
				return face * (settings.Thrust == 0 ? CircuitVectorThruster.DefaultThrust : settings.Thrust);
			case "physics.wheel":
				if ( onWorld ) return Vector3.Zero;
				return CircuitWheel.Heading( prop, face, out _ ) * (settings.Reversed ? -500 : 500);
			default: return Vector3.Zero;
		}
	}

	/// <summary>Draws the arrow of part <paramref name="id"/>, about to be placed at <paramref name="part"/> on <paramref name="target"/>.</summary>
	public static void Draw( ToolMode tool, string id, Transform part, CircuitPushSettings settings, GameObject target )
	{
		var carrier = target.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors );
		var prop = carrier.IsValid() ? carrier.WorldRotation : target.WorldRotation;
		var push = Placed( id, part.Rotation.Forward, settings, prop, ToolMode.IsWorldObject( target ) );
		if ( push.IsNearZeroLength || !CircuitPlacement.IsFinite( push ) ) return;
		var from = Tail( part.Position, part.Rotation.Forward, push );
		var along = push.Normal;
		var tip = from + along * Length( push.Length );
		var side = Side( push, tool.Scene.Camera );
		// Debug lines are one pixel wide, so it is drawn three times.
		for ( var i = -1; i <= 1; i++ )
		{
			var shift = side * (i * 0.25f);
			tool.DebugOverlay.Line( from + shift, tip + shift, Tone(), overlay: true );
			tool.DebugOverlay.Line( tip + shift, tip + shift - along * 7 + side * 4, Tone(), overlay: true );
			tool.DebugOverlay.Line( tip + shift, tip + shift - along * 7 - side * 4, Tone(), overlay: true );
		}
	}
}

/// <summary>The copied settings that turn the arrow, read again only when they change.</summary>
public sealed class CircuitPushSettings
{
	string read;

	/// <summary>Missing means a new part, as in the settings sheet.</summary>
	public bool NewPush { get; private set; } = true;
	public bool Reversed { get; private set; }
	public float Thrust { get; private set; } = CircuitVectorThruster.DefaultThrust;

	public CircuitPushSettings Read( string settings )
	{
		if ( settings == read ) return this;
		read = settings;
		NewPush = true;
		Reversed = false;
		Thrust = CircuitVectorThruster.DefaultThrust;
		if ( string.IsNullOrEmpty( settings ) || settings.Length > 65536 ) return this;
		try
		{
			if ( System.Text.Json.Nodes.JsonNode.Parse( settings ) is not System.Text.Json.Nodes.JsonObject row ) return this;
			if ( row["NewPush"] is { } rule ) NewPush = Json.FromNode<bool>( rule );
			if ( row["Reversed"] is { } reversed ) Reversed = Json.FromNode<bool>( reversed );
			if ( row["Thrust"] is { } thrust ) Thrust = Json.FromNode<float>( thrust );
			if ( !float.IsFinite( Thrust ) ) Thrust = 0;
		}
		catch ( Exception ) { }
		return this;
	}
}
