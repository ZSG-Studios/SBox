using DarkRPNext;

/// <summary>
/// Host rules for the Buildkit tools Sign and Surface. Their scripts can't be named from compiled code, so
/// <c>Assets/drn/Server/DrnBuildkit.server.csx</c> puts a host of ours in front of each addon's own and asks here.
/// </summary>
public static class DrnAddonTools
{
	public static int SignsPerPlayer => DrnToolAccess.Current.SignsPerPlayer;
	public static int SignLineLength => DrnToolAccess.Current.SignLineLength;

	/// <summary>True for an object a player put there: not the map, a door, city property or anything without an owner record.
	/// Asked for everyone, staff included; whose build it is, is a separate question.</summary>
	public static bool PlayerBuild( GameObject target ) =>
		target.IsValid() && !target.IsDestroyed && target.Root.IsValid() && !target.FindPlayer().IsValid()
		&& !ToolMode.IsWorldObject( target ) && !target.Root.Tags.Has( "world" ) && !DrnCityLock.IsCity( target )
		&& !target.Components.Get<DowntownDoor>( FindMode.EverythingInSelfAndAncestors ).IsValid()
		&& !target.Components.Get<PropertyDoorMarker>( FindMode.EverythingInSelfAndAncestors ).IsValid()
		&& target.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors ).IsValid();

	/// <summary>True when this player may use the tool now. Tells them why when not.</summary>
	public static bool MayUse( string tool, Connection who )
	{
		var reason = !DrnBuildAccess.BuildingEnabled() ? DrnBuildRefusal.BuildingOff
			: !DrnToolPolicy.Allows( tool ) ? DrnBuildRefusal.ToolNotApproved : DrnToolAccess.Check( tool, who );
		if ( reason == DrnBuildRefusal.None ) return true;
		DrnBuildRefusals.Send( who, reason );
		return false;
	}

	/// <summary>True when players may wear this material; "" is the prop's own.</summary>
	public static bool Material( string path ) => string.IsNullOrEmpty( path ) || DrnMaterialPolicy.Allows( path );

	public static void RefuseMaterial( Connection who ) => DrnBuildRefusals.Send( who, DrnBuildRefusal.MaterialNotAllowed );

	/// <summary>The least opacity for a look. Glass is see-through already, so it takes no more.</summary>
	public static float MinOpacity( string material ) =>
		material?.Contains( "glass", StringComparison.OrdinalIgnoreCase ) == true ? 1f : DrnToolPolicy.MinSurfaceOpacity;

	// Kept here, not in the script: a script reload would forget it.
	private static readonly Dictionary<Component, RealTimeSince> ownerless = new();

	/// <summary>A sign or look arrived with no owner, so nobody's job or limit could be checked: <see cref="Claimed"/>
	/// returns it once a player gets it.</summary>
	public static void AwaitOwner( Component part ) => ownerless[part] = 0;

	/// <summary>The waiting parts that belong to a player by now, each once. The city holding one in the meantime is no
	/// answer. After ten seconds it is a loaded save's, not a paste's, and later handing it over is no new build.</summary>
	public static List<Component> Claimed()
	{
		List<Component> claimed = [];
		if ( ownerless.Count == 0 ) return claimed;
		foreach ( var (part, waited) in ownerless.ToArray() )
		{
			var owner = part.IsValid() && !part.GameObject.IsDestroyed ? part.GetComponent<Ownable>( true )?.Owner : null;
			if ( owner is { IsHost: false } ) claimed.Add( part );
			else if ( part.IsValid() && !part.GameObject.IsDestroyed && waited < 10 ) continue;
			ownerless.Remove( part );
		}
		return claimed;
	}

	/// <summary>What a sign says, in the staff activity log, with who wrote it and where it hangs.</summary>
	public static void LogSign( Connection who, string what, GameObject sign, IEnumerable<string> lines ) =>
		DrnAdminLog.Write( DrnLogCategory.Building, "sign", who,
			what + ": " + string.Join( " | ", lines.Where( line => !string.IsNullOrWhiteSpace( line ) ) ), at: sign.WorldPosition );

	/// <summary>Why this object can't be changed with Sign or Surface, None when nothing speaks against it yet.</summary>
	internal static DrnBuildRefusal Refusal( GameObject target, Connection who )
	{
		if ( !PlayerBuild( target ) )
			return DrnCityLock.IsCity( target ) && !Permissions.Has( who, Permissions.Admin ) ? DrnBuildRefusal.CityProperty : DrnBuildRefusal.PlayerBuildsOnly;
		return target.HasAccess( who ) ? DrnBuildRefusal.None : DrnBuildRefusal.NotYours;
	}
}

/// <summary>
/// Refuses a Sign or Surface action on what the player is plainly aiming at before the addon does, so they read our reason
/// and only that one. Explaining only: the build guards decide on the object the request really names.
/// </summary>
internal sealed class DrnAddonToolAim : GameObjectSystem<DrnAddonToolAim>, IToolActionEvents
{
	public DrnAddonToolAim( Scene scene ) : base( scene ) { }

	void IToolActionEvents.OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( e.Cancelled || !Networking.IsHost || e.Player is null || !e.Tool.IsValid() || e.Tool.GetType().Name is not ("SignTool" or "SurfaceTool") ) return;
		var aimed = e.Tool.TraceSelect();
		if ( !aimed.IsValid() || aimed.IsPlayer ) return;
		var reason = DrnAddonTools.Refusal( aimed.GameObject, e.Player );
		if ( reason == DrnBuildRefusal.None ) return;
		e.Cancelled = true;
		DrnBuildRefusals.Send( e.Player, reason );
	}
}
