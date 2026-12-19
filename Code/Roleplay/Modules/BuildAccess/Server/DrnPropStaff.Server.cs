namespace DarkRPNext;

/// <summary>
/// Host: staff side of prop ownership. Logs admin overrides on players' props to Staff Admin's audit log (once a minute
/// per admin, object and action) and runs <c>rp_prop_reassign</c>, which gives the prop the caller aims at to another
/// connected player, with an audit entry either way.
/// </summary>
internal static class DrnPropStaff
{
	private const float Reach = 8192f;
	private static readonly Dictionary<(long, GameObject, PropAction), RealTimeSince> recent = new();

	internal static void NoteOverride( Connection admin, GameObject root, PropAction action, long owner )
	{
		if ( !Networking.IsHost || admin is null || !root.IsValid() ) return;
		var key = ((long)admin.SteamId, root, action);
		if ( recent.TryGetValue( key, out var since ) && since < 60 ) return;
		if ( recent.Count >= 512 ) recent.Clear();
		recent[key] = 0;
		StaffAudit.Write( admin, "prop.override", $"{root.Name} (owner {owner})", action.ToString(), true );
	}

	[ConCmd( "rp_prop_reassign", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Staff: give the prop you are aiming at (its whole root) to a connected player. rp_prop_reassign <name or SteamID>" )]
	public static void ReassignCommand( Connection caller, string recipient )
	{
		if ( !Networking.IsHost || caller is null ) return;
		if ( !caller.IsHost && !Permissions.Has( caller, Permissions.Admin ) )
		{
			StaffAudit.Write( caller, "prop.reassign", "", "not staff", false );
			return;
		}
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || PropProtection.Get( scene ) is not { } protection )
		{
			Log.Warning( "rp_prop_reassign: prop protection is not running." );
			return;
		}
		var to = Find( recipient );
		var target = Aimed( caller, scene );
		if ( to is null || !target.IsValid() )
		{
			StaffAudit.Write( caller, "prop.reassign", target.IsValid() ? target.Root.Name : "", to is null ? $"no player '{recipient}'" : "nothing aimed at", false );
			Log.Warning( to is null ? $"rp_prop_reassign: no connected player matches '{recipient}'." : "rp_prop_reassign: aim at a player's prop first." );
			return;
		}
		var moved = protection.Reassign( target, to, out var previous );
		StaffAudit.Write( caller, "prop.reassign", $"{target.Root.Name} (owner {previous})", $"to {to.DisplayName} ({to.SteamId}), {moved} parts", moved > 0 );
		Log.Info( moved > 0 ? $"rp_prop_reassign: {target.Root.Name} now belongs to {to.DisplayName} ({moved} parts)."
			: "rp_prop_reassign: nothing changed (not a player's prop, a city object, or already theirs)." );
	}

	private static Connection Find( string who )
	{
		if ( string.IsNullOrWhiteSpace( who ) ) return null;
		who = who.Trim();
		if ( long.TryParse( who, out var steam ) )
			return Connection.All.FirstOrDefault( c => (long)c.SteamId.Value == steam );
		var matches = Connection.All.Where( c => c.DisplayName?.Contains( who, StringComparison.OrdinalIgnoreCase ) == true ).ToArray();
		return matches.Length == 1 ? matches[0] : null;
	}

	private static GameObject Aimed( Connection caller, Scene scene )
	{
		if ( Player.FindForConnection( caller ) is not { } pawn || !pawn.IsValid() ) return null;
		var eye = pawn.EyeTransform;
		var tr = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * Reach ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		return tr.Hit && tr.GameObject.IsValid() ? tr.GameObject : null;
	}
}
