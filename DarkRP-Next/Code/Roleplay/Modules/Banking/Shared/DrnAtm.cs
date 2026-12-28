namespace DarkRPNext;

/// <summary>
/// A city ATM. The host spawns one per configured site (<c>Atms</c> in the map file, else the built-in list for the
/// map) and networks it; players press Use on it to open the ATM screen. Pressing only asks the host: the host checks
/// range, life and that banking is on, then answers with <c>GameManager.AtmOpened</c>. Deposits, withdrawals,
/// transfers and activity name this ATM by its object id and are checked again on the host.
/// </summary>
[Title( "DarkRP Next ATM" ), Category( "DarkRP Next" ), Icon( "local_atm" )]
public sealed class DrnAtm : Component, Component.IPressable
{
	/// <summary>Model used until a site names another. Assets owns the file.</summary>
	public const string DefaultModel = "models/drn/atm/atm.vmdl";

	// Preserve configured site keys. The original Downtown anchors were floor points,
	// including a window, a doorway and a pier narrower than the full cabinet.
	internal static void Mount( GameObject go, Vector3 site, float yaw )
	{
		go.WorldRotation = Rotation.FromYaw( yaw );
		var scale = 1f;
		if ( yaw == 90 && site == new Vector3( -1832, 461, 0 ) )
			site = new Vector3( -1832, 464, 0 );
		else if ( yaw == -90 && site == new Vector3( -3320, 2557, 0 ) )
			site = new Vector3( -3412, 2560, 0 );
		else if ( yaw == 90 && site == new Vector3( -784, 461, -1 ) )
		{
			site = new Vector3( -736, 464, -5 );
			scale = 0.94f;
		}
		else if ( yaw == 90 && site == new Vector3( 672, 1885, 0 ) )
		{
			// The back wall is behind a hedge. Mount on the street-facing brick column.
			site = new Vector3( 620, 1944, 0 );
		}

		// Uniform scale keeps the child touchscreen aligned. Pivot about the cabinet centre.
		go.WorldScale = Vector3.One * scale;
		var normal = go.WorldRotation.Forward;
		var chest = site + Vector3.Up * 48f;
		var wall = go.Scene.Trace.Ray( chest + normal * 2f, chest - normal * 32f )
			.IgnoreDynamic().IgnoreKeyframed().WithoutTags( "player", "trigger" ).Run();
		if ( wall.Hit && !wall.StartedSolid && Vector3.Dot( wall.Normal, normal ) > 0.995f )
			site += normal * (2.04f - wall.Distance);
		go.WorldPosition = site + Vector3.Up * (48f * (1f - scale));
	}

	/// <summary>Optional short label from the site config, shown on the ATM screen.</summary>
	[Sync( SyncFlags.FromHost )] public string Label { get; set; }

	/// <summary>True on the host for ATMs Banking spawned from config; never saved or cloned.</summary>
	internal bool Spawned { get; set; }

	/// <summary>The id an ATM request names.</summary>
	public Guid AtmId => GameObject.Id;

	/// <summary>Every active ATM in <paramref name="scene"/>.</summary>
	public static IEnumerable<DrnAtm> In( Scene scene ) =>
		scene is null ? Enumerable.Empty<DrnAtm>() : scene.GetAll<DrnAtm>().Where( x => x.IsValid() && x.Active );

	/// <summary>The active ATM with this id in <paramref name="scene"/>, or null.</summary>
	public static DrnAtm Find( Scene scene, Guid id ) =>
		id == Guid.Empty ? null : In( scene ).FirstOrDefault( x => x.GameObject.Id == id );

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		const string services = "Deposit, withdraw or transfer";
		var location = Label?.Trim();
		if ( GameObject.Name == "drn_teller_desk" )
			return new Component.IPressable.Tooltip( string.IsNullOrEmpty( location ) ? "Bank teller" : location, "local_atm", services );

		var subtitle = string.IsNullOrEmpty( location ) || string.Equals( location, "ATM", StringComparison.OrdinalIgnoreCase )
			? services : location;
		return new Component.IPressable.Tooltip( "ATM", "local_atm", subtitle );
	}

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || !LocalPresser( e ) ) return false;
		GameManager.RequestAtmOpen( AtmId );
		return true;
	}

	// Only the local player's own controller opens the screen; the host repeats every check.
	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}
}
