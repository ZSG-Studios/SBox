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

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		new Component.IPressable.Tooltip( string.IsNullOrWhiteSpace( Label ) ? "ATM" : Label, "local_atm",
			"Deposit, withdraw or transfer" );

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
