/// <summary>One right click with the Duplicator that waits for the host's answer.</summary>
public sealed class SafeguardCopyAsk
{
	public int Number;
	public GameObject Target;
	public Transform At;
	public bool Add;
	public double Sent;
}

/// <summary>Copying with Sandbox's Duplicator. It takes along everything joined or wired to what the player aims at
/// and asks only about that one root. Sandbox makes a guest's plain copy itself unless the build reaches something
/// closed to them: then the host sends one without that. A click with Run always goes through the host, because
/// Sandbox would copy everything from the clicks before again, also what was closed since.</summary>
public static class SafeguardCopy
{
	// On a player's own machine: clicks in order, one asked at a time, so each builds on the answer before it.
	static readonly List<SafeguardCopyAsk> waiting = new();
	// On the host: when each player has used up what they may ask.
	static readonly Dictionary<Guid, double> busy = new();

	/// <summary>On a guest's own machine: one press of the copy button, before the tool sees it.</summary>
	public static void Click( Player player )
	{
		if ( Networking.IsHost || Connection.Local is not { } caller || SafeguardProtection.Exempt( caller ) ||
			player.IsDriving || player.IsDriveHolding || Tool( player ) is not { } tool ) return;
		if ( waiting.Count > 0 && RealTime.Now > waiting[0].Sent + 3 ) waiting.Clear();
		var aim = tool.TraceSelect();
		var add = Input.Down( "run" );
		if ( !aim.IsValid() || aim.IsWorld || aim.IsPlayer || !add && waiting.Count == 0 && !Reaches( caller, aim.GameObject.Root ) )
		{
			// Sandbox's own click, which also drops the copy when it aims at nothing. No earlier answer may undo it.
			waiting.Clear();
			return;
		}
		Input.ReleaseAction( "attack2" );
		Input.Clear( "attack2" );
		if ( waiting.Count >= 32 ) return;
		tool.ShootEffects( aim );
		waiting.Add( new SafeguardCopyAsk
		{
			Number = Game.Random.Int( 1, int.MaxValue - 1 ), Target = aim.GameObject, Add = add,
			At = new Transform( aim.WorldPosition(), player.EyeTransform.Rotation.Angles().WithPitch( 0 ) )
		} );
		if ( waiting.Count == 1 ) Send();
	}

	static void Send()
	{
		if ( waiting.Count == 0 ) return;
		var ask = waiting[0];
		ask.Sent = RealTime.Now;
		Ask( ask.Number, ask.Target, ask.At, ask.Add );
	}

	/// <summary>The Duplicator in this player's hand, if that is what they hold.</summary>
	public static DuplicatorTool Tool( Player player ) =>
		(player?.GetComponent<PlayerInventory>()?.ActiveWeapon as Toolgun)?.GetCurrentMode() as DuplicatorTool;

	// The host says once a second which builds reach another owner's. A joint just made is seen here.
	static bool Reaches( Connection caller, GameObject root )
	{
		if ( SafeguardOpen.Reaches( root.Id ) ) return true;
		if ( !root.Tags.Has( SafeguardProtection.Tag ) ) return false;
		var linked = new LinkedGameObjectBuilder { RejectPlayers = true };
		linked.AddConnected( root );
		foreach ( var part in linked.Objects )
			if ( part.Components.Get<Ownable>( FindMode.EverythingInSelf )?.Owner is { } owner && owner != caller &&
				!SafeguardOpen.Has( owner.Id ) ) return true;
		return false;
	}

	// About eight a second, and ten at once when a slow connection delivers them together.
	static bool Free( Guid caller )
	{
		var from = busy.TryGetValue( caller, out var until ) ? Math.Max( until, RealTime.Now ) : RealTime.Now;
		if ( from > RealTime.Now + 1.2 ) return false;
		if ( busy.Count >= 256 ) busy.Clear();
		busy[caller] = from + 0.12;
		return true;
	}

	static int Mark( string held ) => (held ?? "").FastHash();

	[Rpc.Host]
	static void Ask( int number, GameObject target, Transform at, bool add )
	{
		if ( Rpc.Caller is not { } caller ) return;
		string json = null;
		var held = Tool( Player.FindForConnection( caller ) )?.CopiedJson;
		if ( target.IsValid() && at.Position.IsFinite && Free( caller.Id ) )
			json = SafeguardProtection.State().Host is { } host ? host.Copy( caller, target.Root, at, add, held ) : "";
		using ( Rpc.FilterInclude( caller ) ) Take( caller.Id, number, Mark( held ), json is null, json ?? "" );
	}

	// With no text, nothing is closed and Sandbox copies it.
	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void Take( Guid recipient, int number, int mark, bool refused, string json )
	{
		if ( Networking.IsHost || Connection.Local is null || Connection.Local.Id != recipient || waiting.Count == 0 || waiting[0].Number != number ) return;
		var ask = waiting[0];
		var tool = Tool( Player.FindLocalPlayer() );
		// They chose something else to hold in the meantime.
		if ( tool is null || Mark( tool.CopiedJson ) != mark )
		{
			waiting.Clear();
			return;
		}
		waiting.RemoveAt( 0 );
		if ( !refused && json != "" ) tool.Load( json );
		else if ( !refused && ask.Target.IsValid() ) tool.Copy( ask.Target, ask.At, ask.Add );
		Send();
	}
}

/// <summary>On a guest's machine: sees the copy button before the tool in their hand does. Not from the guard, which
/// Sandbox also asks while it only draws a preview, and which props without an owner do not have. A hook, because
/// scripts are never sent Sandbox's own event for this, Local.IPlayerEvents.OnMove.</summary>
public sealed class SafeguardCopyClick : Component
{
	IDisposable hook;
	bool down;

	/// <summary>Call it once a second: a script reload drops a hook without a word.</summary>
	public void Arm()
	{
		hook?.Dispose();
		hook = Scene.AddHook( GameObjectSystem.Stage.StartUpdate, 0, Look, "Safeguard", "Copy button" );
	}

	protected override void OnDestroy()
	{
		hook?.Dispose();
		hook = null;
	}

	void Look()
	{
		if ( !Scene.IsValid() || Scene != Game.ActiveScene ) return;
		var was = down;
		down = Input.Down( "attack2" );
		if ( down && !was && Input.Pressed( "attack2" ) && Player.FindLocalPlayer() is { } player ) SafeguardCopy.Click( player );
	}
}
