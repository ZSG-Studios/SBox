/// <summary>Where a player's mouse points while the context menu is open. Sandbox's tools follow it on the
/// player's own machine only, so that machine tells the host. Without it the host judges the screen centre.</summary>
public static class SafeguardPointer
{
	/// <summary>How long (seconds) the host goes by what it was last told.</summary>
	const double Lasts = 1.5;
	/// <summary>How far the camera may be from the player's eyes, for third person.</summary>
	const float Behind = 512;

	static readonly Dictionary<Guid, SafeguardAim> aims = new();

	/// <summary>A zero direction says the menu was closed.</summary>
	[Rpc.Host]
	public static void Send( Vector3 from, Vector3 forward ) => Set( Rpc.Caller, from, forward );

	public static void Set( Connection caller, Vector3 from, Vector3 forward )
	{
		if ( !Networking.IsHost || caller is null ) return;
		aims.Remove( caller.Id );
		if ( !from.IsFinite || !forward.IsFinite || forward.Length < 0.5f ) return;
		if ( aims.Count >= 256 ) aims.Clear();
		aims[caller.Id] = new SafeguardAim { From = from, Forward = forward.Normal, Until = RealTime.Now + Lasts };
	}

	/// <summary>The player's aim from the open menu, or null to go by their eyes.</summary>
	public static SafeguardAim Of( Connection caller, Vector3 eyes )
	{
		if ( caller is null || !aims.TryGetValue( caller.Id, out var aim ) ) return null;
		return RealTime.Now < aim.Until && aim.From.Distance( eyes ) <= Behind ? aim : null;
	}
}

public sealed class SafeguardAim
{
	public Vector3 From;
	public Vector3 Forward;
	public double Until;
}

/// <summary>On a guest's machine: tells the host where the mouse points while the menu is open with a tool gun out.</summary>
public sealed class SafeguardCursor : Component
{
	bool open;
	double next;
	double again;
	Vector3 from;
	Vector3 forward;

	protected override void OnUpdate()
	{
		if ( Networking.IsHost || Connection.Local is null ) return;
		if ( !InspectCursor.IsOpen || Player.FindLocalPlayer()?.GetComponent<PlayerInventory>()?.ActiveWeapon is not Toolgun )
		{
			if ( open ) SafeguardPointer.Send( Vector3.Zero, Vector3.Zero );
			open = false;
			return;
		}
		var now = RealTime.Now;
		if ( open && now < next ) return;
		var ray = InspectCursor.Ray;
		if ( open && now < again && ray.Position.Distance( from ) < 0.1f && ray.Forward.Distance( forward ) < 0.0005f ) return;
		open = true;
		from = ray.Position;
		forward = ray.Forward;
		next = now + 0.05;
		again = now + 0.5;
		SafeguardPointer.Send( from, forward );
	}
}
