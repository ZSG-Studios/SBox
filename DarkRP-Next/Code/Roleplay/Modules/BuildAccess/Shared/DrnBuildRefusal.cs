namespace DarkRPNext;

/// <summary>
/// Why the host refused a building action. Sent by the host to the refused player only. The client shows a
/// short reason and never decides one itself. Append only: the wire value is the number.
/// </summary>
public enum DrnBuildRefusal
{
	None = 0,
	/// <summary>The Building module is off.</summary>
	BuildingOff = 1,
	/// <summary>The tool mode is not approved (DrnToolPolicy).</summary>
	ToolNotApproved = 2,
	/// <summary>A tool setting or restored preset value is unusable (not finite, outside a clamped range, too long).</summary>
	SettingInvalid = 3,
	/// <summary>A paste or entity contains a prohibited part (machinery, weapon, unreviewed tool, entity spawner).</summary>
	ProhibitedPart = 4,
	/// <summary>A paste contains a prefab instance or prefab link.</summary>
	PrefabLink = 5,
	/// <summary>Too many objects placed recently (rolling burst limit).</summary>
	BurstLimit = 6,
	/// <summary>The model is not allowed by this city's model policy.</summary>
	ModelPolicy = 7,
	/// <summary>A material (Material tool, rope line, builder block, override) outside DrnMaterialPolicy.</summary>
	MaterialNotAllowed = 8,
	/// <summary>The object belongs to another player and was not shared for this action.</summary>
	NotYours = 9,
	/// <summary>A city fixture or map object (DrnCityLock): only admins may move, freeze, delete or tool it.</summary>
	CityProperty = 10,
	/// <summary>A city lockdown with LockdownBlocksSpawning on (Government): spawning is suspended except for on-duty police and the Mayor.</summary>
	Lockdown = 11,
	/// <summary>The object is larger than this city's MaxPropSize.</summary>
	TooLarge = 12,
	/// <summary>The player can't pay this city's PropSpawnCost (cash, then bank).</summary>
	NoFunds = 13,
	/// <summary>The player has reached this city's MaxProps (counted per account across reconnects).</summary>
	PropLimit = 14,
	/// <summary>The player has reached this city's MaxWireLinks, or wiring is off (MaxWireLinks 0).</summary>
	WireLimit = 15,
	/// <summary>The operator keeps this tool from the player's current job (darkrp/building-tools.json).</summary>
	ToolJob = 16,
	/// <summary>Sign and Surface work only on things players built, never on the map, a door or city property.</summary>
	PlayerBuildsOnly = 17,
	/// <summary>This city doesn't let the player place turrets (darkrp/turrets.json).</summary>
	TurretNotAllowed = 18
}

/// <summary>Delivery of <see cref="DrnBuildRefusal"/> to the refused player.</summary>
public static partial class DrnBuildRefusals
{
	internal const DrnBuildRefusal Highest = DrnBuildRefusal.TurretNotAllowed;

	/// <summary>True for a reason this build knows how to show.</summary>
	public static bool Known( DrnBuildRefusal reason ) => reason > DrnBuildRefusal.None && reason <= Highest;

	/// <summary>Client: the last reason the host sent, and when (RealTime.Now). None until one arrives.</summary>
	public static DrnBuildRefusal Last { get; private set; }
	public static double LastAt { get; private set; }

	/// <summary>Client: raised for each reason the host sends to this player.</summary>
	public static event Action<DrnBuildRefusal> Received;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void RpcRefused( int code )
	{
		var reason = (DrnBuildRefusal)code;
		if ( !Known( reason ) ) return;
		Last = reason;
		LastAt = RealTime.Now;
		Show( reason );
		Received?.Invoke( reason );
	}

	// Client presentation (Client/Interface/Build). No effect where it is not compiled.
	static partial void Show( DrnBuildRefusal reason );
}
