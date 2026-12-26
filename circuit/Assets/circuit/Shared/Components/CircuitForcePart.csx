/// <summary>
/// A part whose direction or power has an old and a new rule. A part saved before the new rules keeps
/// the old one (<see cref="NewPush"/> is false unless the catalogue made the part), and every change of
/// direction, sign, default or meaning branches on it. It also publishes the push for the arrow.
/// </summary>
public class CircuitForcePart : CircuitComponent
{
	bool newPush;
	bool madeNew;
	bool stirred = true;
	double lookAt;

	/// <summary>A setting changed: the next tick looks at the part again, also while it is off.</summary>
	protected void Stir() => stirred = true;

	/// <summary>Whether an input, its wires or a setting changed since this was last asked.</summary>
	protected bool Stirred()
	{
		var changed = InputsChanged() || stirred;
		stirred = false;
		return changed;
	}

	/// <summary>
	/// Off, a part pushes nothing, so with nothing changed its body, its rights and its arrow are looked at only
	/// about four times a second. Apart, so a row of them does not look on one tick.
	/// </summary>
	protected void Rest( bool off ) => lookAt = off ? Time.NowDouble + 0.2 + (GameObject.Id.GetHashCode() & 7) * 0.0125 : 0;

	/// <summary>Whether it is off and not due to be looked at. The clock may have gone back.</summary>
	protected bool Resting()
	{
		var left = lookAt - Time.NowDouble;
		return left > 0 && left < 1;
	}

	/// <summary>
	/// Whether it follows the new rules. Saved, and carried by copies, so an owner can switch an old part
	/// over and back. Over a network call only the owner or the host may change it.
	/// </summary>
	[Property, ClientEditable, Title( "#circuit.setting.new_push" )]
	public bool NewPush
	{
		get => newPush;
		// Rpc.Calling is already false inside a received call's body, so only the caller says who asks.
		set
		{
			if ( !MaySwitch( Rpc.Caller ) ) return;
			newPush = value;
			Stir();
		}
	}

	/// <summary>Whether <paramref name="caller"/> may change <see cref="NewPush"/>: the owner or the host.</summary>
	public bool MaySwitch( Connection caller ) => MayEditSettings( caller ) && OwnerOrHost( caller );

	/// <summary>
	/// Whether the catalogue made it under the new rules. False on one placed before them, also once its
	/// owner switches it over: that one keeps what it needs to go on working.
	/// </summary>
	[Property, Hide]
	public bool MadeNew
	{
		get => madeNew;
		set
		{
			madeNew = value;
			Stir();
		}
	}

	/// <summary>
	/// Run after copied settings go onto a part: they arrive by ClientEditable properties only, which
	/// drops <see cref="MadeNew"/>, and a copy of a part placed before the new rules must keep it false.
	/// </summary>
	public static void CarryMark( Component part, string settings )
	{
		if ( part is not CircuitForcePart force || !force.IsValid() || string.IsNullOrEmpty( settings ) || settings.Length > 65536 ) return;
		try
		{
			if ( System.Text.Json.Nodes.JsonNode.Parse( settings ) is System.Text.Json.Nodes.JsonObject row &&
				row["MadeNew"] is { } made && !Json.FromNode<bool>( made ) ) force.MadeNew = false;
		}
		catch ( Exception ) { }
	}

	/// <summary>The push it gives now, in units/s², signed by direction, in <see cref="PushFrame"/>.</summary>
	[Sync( SyncFlags.FromHost )] public Vector3 PushNow { get; set; }

	/// <summary>What On would give while it gives nothing, the same way.</summary>
	[Sync( SyncFlags.FromHost )] public Vector3 PushIdle { get; set; }

	/// <summary>
	/// What <see cref="PushNow"/> and <see cref="PushIdle"/> are measured in: the part itself, or
	/// something that turns with it less than the part does.
	/// </summary>
	public virtual Rotation PushFrame => WorldRotation;

	/// <summary>Called by the catalogue on a part it has just made, before the placing tool's settings.</summary>
	public void Fresh()
	{
		newPush = true;
		MadeNew = true;
		OnFresh();
		Stir();
	}

	/// <summary>Defaults that differ on a new part. Never in a field initialiser: an old save would load them.</summary>
	protected virtual void OnFresh() { }

	/// <summary>
	/// Publishes the real push for the arrow, both given in world directions. Host only; whole units, so a
	/// steady push sends nothing.
	/// </summary>
	public void ShowPush( Vector3 now, Vector3 idle )
	{
		if ( !Networking.IsHost ) return;
		PushNow = Whole( PushFrame.Inverse * now );
		PushIdle = Whole( PushFrame.Inverse * idle );
		idleWorld = idle;
		idleTurn = WorldRotation;
	}

	Vector3 idleWorld;
	Rotation idleTurn;

	/// <summary>
	/// Keeps the idle arrow of a resting part pointing the same way in the world while its build turns, from what
	/// <see cref="ShowPush"/> was last given. Only for an arrow that does not turn with the part.
	/// </summary>
	protected void HoldIdle()
	{
		var turn = WorldRotation;
		if ( turn == idleTurn ) return;
		idleTurn = turn;
		PushIdle = Whole( PushFrame.Inverse * idleWorld );
	}

	static Vector3 Whole( Vector3 value ) => new( MathF.Round( value.x ), MathF.Round( value.y ), MathF.Round( value.z ) );
}
