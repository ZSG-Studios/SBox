namespace DarkRPNext;

/// <summary>
/// Host: the staff side of prop ownership. An admin acting on another player's build (physgun, remove, copy, tool) is
/// written to the staff audit log once a minute per admin, object and action. <c>rp_prop_reassign</c> gives the prop the
/// admin aims at to another connected player, and <c>rp_prop_class</c> says what kind of object it is.
/// </summary>
internal sealed partial class DrnPropStaff : GameObjectSystem<DrnPropStaff>, IToolActionEvents
{
	private readonly Dictionary<(long, GameObject, string), RealTimeSince> recent = new();

	public DrnPropStaff( Scene scene ) : base( scene )
	{
		BuildLedger.IsCity = DrnCityLock.IsCity;
		BuildLedger.SharesWithSomeone = owner => Connection.All.Any( c => c.SteamId.Value != owner
			&& DrnParties.Given( owner, c.SteamId.Value ) != DrnPartyPermission.None );
		DrnPropGrants.Used = ( actor, target, action ) => Get( target.Scene )?.Note( actor, target, action );
	}

	/// <summary>Writes one audit row when an admin reached a build that is not theirs.</summary>
	internal void Note( Connection actor, GameObject target, string action )
	{
		if ( !Networking.IsHost || actor is null || actor.IsHost || !target.IsValid() || !Permissions.Has( actor, Permissions.Admin ) ) return;
		if ( BuildLedger.Get( Scene )?.OwnerAccount( target ) is not { } owner || owner == actor.SteamId.Value ) return;
		var root = target.Root;
		var key = (actor.SteamId.Value, root, action);
		if ( recent.TryGetValue( key, out var since ) && since < 60 ) return;
		if ( recent.Count >= 512 ) recent.Clear();
		recent[key] = 0;
		StaffAudit.Write( actor, "prop.override", $"{root.Name} (owner {owner})", action, true );
	}

	void IToolActionEvents.OnPostToolAction( IToolActionEvents.PostActionData e ) { }

	// The tool event carries no target, so ask what the admin is aiming at.
	void IToolActionEvents.OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( e is null || e.Cancelled || !Networking.IsHost || e.Player is null || !e.Tool.IsValid()
			|| !Permissions.Has( e.Player, Permissions.Admin ) ) return;
		Note( e.Player, Aimed( e.Player, Scene ), e.Tool.GetType().Name );
	}

	[ConCmd( "rp_prop_reassign", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Staff: give the prop you are aiming at (its whole root) to a connected player. rp_prop_reassign <name or SteamID>" )]
	public static void ReassignCommand( Connection caller, string recipient )
	{
		if ( !Staff( caller, "prop.reassign" ) || BuildLedger.Get( Game.ActiveScene ) is not { } ledger ) return;
		var to = Find( recipient );
		var target = Aimed( caller, Game.ActiveScene );
		if ( to is null || !target.IsValid() )
		{
			var why = to is null ? $"no connected player matches '{recipient}'" : "nothing aimed at";
			StaffAudit.Write( caller, "prop.reassign", target.IsValid() ? target.Root.Name : "", why, false );
			Log.Warning( $"rp_prop_reassign: {why}." );
			return;
		}
		var moved = ledger.Reassign( target, to, out var previous );
		StaffAudit.Write( caller, "prop.reassign", $"{target.Root.Name} (owner {previous})", $"to {to.DisplayName} ({to.SteamId.Value}), {moved} objects", moved > 0 );
		Log.Info( moved > 0 ? $"rp_prop_reassign: {target.Root.Name} now belongs to {to.DisplayName}."
			: "rp_prop_reassign: nothing changed (not a player's prop, a city object, or already theirs)." );
	}

	[ConCmd( "rp_prop_class", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Staff: say what kind of object you are aiming at (world, city, property, player build) and who owns it." )]
	public static void ClassCommand( Connection caller )
	{
		if ( !Staff( caller, "prop.class" ) || BuildLedger.Get( Game.ActiveScene ) is not { } ledger ) return;
		var target = Aimed( caller, Game.ActiveScene );
		if ( !target.IsValid() ) { Log.Warning( "rp_prop_class: nothing aimed at." ); return; }
		Log.Info( $"rp_prop_class: {target.Root.Name} is {ledger.Classify( target )}, owner account {ledger.OwnerAccount( target )?.ToString() ?? "none"}." );
	}

	private static bool Staff( Connection caller, string action )
	{
		if ( !Networking.IsHost || caller is null || !Game.ActiveScene.IsValid() ) return false;
		if ( caller.IsHost || Permissions.Has( caller, Permissions.Admin ) ) return true;
		StaffAudit.Write( caller, action, "", "not staff", false );
		return false;
	}

	private static Connection Find( string who )
	{
		if ( string.IsNullOrWhiteSpace( who ) ) return null;
		who = who.Trim();
		if ( long.TryParse( who, out var steam ) ) return Connection.All.FirstOrDefault( c => c.SteamId.Value == steam );
		var matches = Connection.All.Where( c => c.DisplayName?.Contains( who, StringComparison.OrdinalIgnoreCase ) == true ).ToArray();
		return matches.Length == 1 ? matches[0] : null;
	}
}
