namespace DarkRPNext;

/// <summary>
/// Use on a service NPC (the garage mechanic, the depot dispatcher, a parcel recipient at their door). Host-spawned beside
/// the NPC; the look-at prompt names the NPC and what Use does, never a floating label. Press asks the host, which checks
/// range, duty and the job itself (GameManager.Services.Server.cs).
/// </summary>
[Title( "DarkRP Next Service Post" ), Category( "DarkRP Next" ), Icon( "support_agent" )]
public sealed class DrnServicePost : Component, Component.IPressable
{
	[Sync( SyncFlags.FromHost )] public DrnServicePostKind Kind { get; set; } = DrnServicePostKind.Mechanic;

	/// <summary>The service business this post serves (drn.mechanic, drn.courier...).</summary>
	[Sync( SyncFlags.FromHost )] public string Business { get; set; } = "";

	/// <summary>The post's stable id in darkrp/services/&lt;map&gt;.json.</summary>
	[Sync( SyncFlags.FromHost )] public string PostId { get; set; } = "";

	/// <summary>Shown on look-at: the NPC's name (or the recipient's).</summary>
	[Sync( SyncFlags.FromHost )] public string Title { get; set; } = "";

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		var (icon, action) = Kind switch
		{
			DrnServicePostKind.Mechanic => ("car_repair", "Repair or refuel"),
			DrnServicePostKind.Dispatcher => ("local_shipping", "Courier runs"),
			_ => ("package_2", "Hand over parcel")
		};
		return new Component.IPressable.Tooltip( string.IsNullOrEmpty( Title ) ? DefaultTitle( Kind ) : Title, icon, action );
	}

	public static string DefaultTitle( DrnServicePostKind kind ) => kind switch
	{
		DrnServicePostKind.Mechanic => "Mechanic",
		DrnServicePostKind.Dispatcher => "Dispatcher",
		_ => "Resident"
	};

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && !string.IsNullOrEmpty( PostId ) && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || string.IsNullOrEmpty( PostId ) || !LocalPresser( e ) ) return false;
		GameManager.RequestServiceUse( PostId, Guid.NewGuid() );
		return true;
	}

	// Only the local player's own controller asks; the host repeats every check.
	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}
}
