namespace DarkRPNext;

/// <summary>Scene-local trusted assignments. No role membership is replicated.</summary>
internal sealed class StaffAccess : GameObjectSystem<StaffAccess>, ISceneStartup
{
	private readonly ModerationRoles roles = new();
	private readonly StaffGroups groups = new();
	private bool ready;

	/// <summary>Staff permission groups (staff admin). Changed only through <see cref="DrnStaffAdmin"/> or the host console.</summary>
	internal StaffGroups Groups => groups;
	internal object AppliedRevision { get; private set; } = new();

	public StaffAccess( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		ready = false;
		if ( Application.IsDedicatedServer && !Game.IsOnMenu ) Reload();
	}

	[ConCmd( "rp_staff_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload local moderation assignments on the dedicated host." )]
	public static void ReloadCommand( Connection caller )
	{
		var scene = Game.ActiveScene;
		if ( !CurrentOperator( caller, scene ) || Get( scene ) is not { } access ) return;

		// Capture readers before replacing the grants so a revoked reader also clears stale choices.
		var invalidate = GameManager.Current?.CaptureStaffChoiceInvalidation( access,
			account => access.ready && access.roles.Has( account, "drn.reports.read" ) );
		if ( access.Reload() && CurrentOperator( caller, scene ) && ReferenceEquals( Get( scene ), access ) )
			invalidate?.Invoke();
	}

	[ConCmd( "rp_staff_preview", ConVarFlags.Server | ConVarFlags.Admin, Help = "Preview local moderation assignment changes without applying them." )]
	public static void PreviewCommand( Connection caller ) => PreviewAssignments( caller, null );

	[ConCmd( "rp_staff_preview_capability", ConVarFlags.Server | ConVarFlags.Admin, Help = "Preview changes for one exact moderation capability without applying them." )]
	public static void PreviewCapabilityCommand( Connection caller, string capability ) =>
		PreviewAssignments( caller, capability ?? string.Empty );

	[ConCmd( "rp_staff_preview_member", ConVarFlags.Server | ConVarFlags.Admin, Help = "Preview capability changes for one individual SteamID64 without applying them." )]
	public static void PreviewMemberCommand( Connection caller, string account ) =>
		PreviewAssignments( caller, null, account ?? string.Empty );

	private static bool CurrentOperator( Connection caller, Scene scene ) =>
		Application.IsDedicatedServer && Networking.IsHost && caller?.IsHost == true
		&& !Game.IsOnMenu && scene.IsValid() && !scene.IsDestroyed && scene == Game.ActiveScene;

	[ConCmd( "rp_staff_coverage", ConVarFlags.Server | ConVarFlags.Admin, Help = "Check active report, audit and messaging coverage without loading policies." )]
	public static void CoverageCommand( Connection caller )
	{
		var scene = Game.ActiveScene;
		if ( !CurrentOperator( caller, scene ) || scene.IsEditor ) return;
		var manager = GameManager.Current;
		var settings = RpConfig.Current;
		if ( manager is null || manager.Scene != scene || settings is null )
		{
			Log.Warning( "Staff coverage unavailable." );
			return;
		}
		if ( !settings.Enabled( "Characters" ) || !settings.Enabled( "Moderation" ) )
		{
			Log.Info( "Staff coverage disabled. Characters and Moderation must both be enabled." );
			return;
		}
		if ( !TryAppliedAccess( scene, out var access ) ) return;
		var revision = access.AppliedRevision;
		var summary = manager.ReadStaffCoverage( access.roles.Has );
		if ( summary is null || !CurrentOperator( caller, scene ) || scene.IsEditor
			|| !ReferenceEquals( GameManager.Current, manager ) || manager.Scene != scene
			|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( Get( scene ), access )
			|| !access.ready || !ReferenceEquals( revision, access.AppliedRevision ) ) return;
		Log.Info( summary );
	}

	[ConCmd( "rp_staff_check_member", ConVarFlags.Server | ConVarFlags.Admin, Help = "Show applied capabilities for one individual SteamID64 without reading the role file." )]
	public static void CheckMemberCommand( Connection caller, string account )
	{
		var scene = Game.ActiveScene;
		if ( !CurrentOperator( caller, scene ) ) return;

		long key;
		try { key = ModerationRoles.ReadIndividualAccount( account ); }
		catch ( System.Text.Json.JsonException )
		{
			Log.Warning( "Expected one canonical individual SteamID64." );
			return;
		}

		if ( !TryAppliedAccess( scene, out var access ) ) return;
		var grants = ModerationRoles.SupportedCapabilities
			.Where( capability => access.roles.Has( key, capability ) ).ToArray();
		if ( !CurrentOperator( caller, scene ) || !ReferenceEquals( Get( scene ), access ) || !access.ready ) return;
		Log.Info( grants.Length == 0 ? "No staff capabilities assigned." : "Applied staff capabilities: " + string.Join( ", ", grants ) );
	}

	[ConCmd( "rp_staff_check_capability", ConVarFlags.Server | ConVarFlags.Admin, Help = "Count applied assignments for one exact moderation capability." )]
	public static void CheckCapabilityCommand( Connection caller, string capability )
	{
		var scene = Game.ActiveScene;
		if ( !CurrentOperator( caller, scene ) ) return;
		if ( !ModerationRoles.Supports( capability ) )
		{
			Log.Warning( "Expected one exact supported moderation capability." );
			return;
		}

		if ( !TryAppliedAccess( scene, out var access ) ) return;
		var count = access.roles.CountApplied( capability );
		if ( !CurrentOperator( caller, scene ) || !ReferenceEquals( Get( scene ), access ) || !access.ready ) return;
		Log.Info( $"Applied staff assignments for {capability}: {count}." );
	}

	private static bool TryAppliedAccess( Scene scene, out StaffAccess access )
	{
		access = Get( scene );
		if ( access is not null && access.Scene == scene && access.ready ) return true;
		Log.Warning( "Applied staff assignments unavailable." );
		return false;
	}

	private static void PreviewAssignments( Connection caller, string capability, string account = null )
	{
		var scene = Game.ActiveScene;
		if ( !CurrentOperator( caller, scene ) || Get( scene ) is not { } access || access.Scene != scene ) return;
		string summary;
		bool valid;
		if ( account is not null ) valid = access.roles.TryPreviewMember( account, out summary );
		else if ( capability is not null ) valid = access.roles.TryPreviewCapability( capability, out summary );
		else valid = access.roles.TryPreview( out summary );
		// Data reads can turn over the scene or replace its staff authority.
		if ( !CurrentOperator( caller, scene ) || !ReferenceEquals( Get( scene ), access ) ) return;
		if ( valid ) Log.Info( summary );
		else Log.Warning( summary );
	}

	private bool Reload()
	{
		if ( !roles.TryReload( out var error ) )
		{
			Log.Warning( error );
			return false;
		}
		if ( !groups.TryLoad( out var groupError ) ) Log.Warning( groupError );
		AppliedRevision = new object();
		ready = true;
		// Recheck against the new assignments before another reload could restore a revoked grant.
		if ( Scene == Game.ActiveScene && Scene.IsValid() && !Scene.IsDestroyed && Get( Scene ) == this )
			GameManager.Current?.PruneReportClaims( staffReloaded: true );
		Log.Info( "Moderation assignments loaded." );
		return true;
	}

	internal bool Has( Connection actor, string capability ) =>
		ready && Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& Scene == Game.ActiveScene && Scene.IsValid() && !Scene.IsDestroyed
		&& actor is not null && Connection.Find( actor.Id ) == actor
		&& RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Moderation" )
		&& (roles.Has( actor.SteamId.Value, capability ) || groups.Has( actor.SteamId.Value, capability ));

	/// <summary>One capability for an account that may be offline (no connection checks), for invalidation snapshots.</summary>
	internal bool HasAccount( long account, string capability ) =>
		ready && (roles.Has( account, capability ) || groups.Has( account, capability ));

	/// <summary>The account's group rank (0 for none), under the same live-connection checks as <see cref="Has"/>.</summary>
	internal int Rank( Connection actor ) =>
		ready && actor is not null && Connection.Find( actor.Id ) == actor ? groups.RankOf( actor.SteamId.Value ) : 0;

	/// <summary>Every capability the account holds now, from the role file and its group.</summary>
	internal string[] Capabilities( Connection actor ) =>
		DrnStaffCapability.All.Where( c => Has( actor, c ) ).ToArray();

	/// <summary>Host console bootstrap: put one SteamID64 in a staff group (the first owner has nobody above them).</summary>
	[ConCmd( "rp_staff_assign", ConVarFlags.Server | ConVarFlags.Admin, Help = "Put one SteamID64 in a staff group: rp_staff_assign <steamid64> <group>." )]
	public static void AssignCommand( Connection caller, string account, string group )
	{
		var scene = Game.ActiveScene;
		if ( !CurrentOperator( caller, scene ) || !TryAppliedAccess( scene, out var access ) ) return;
		DrnStaffAdmin.ConsoleAssign( access, account ?? "", group ?? "" );
	}

	[ConCmd( "rp_staff_revoke", ConVarFlags.Server | ConVarFlags.Admin, Help = "Take one SteamID64 out of its staff group: rp_staff_revoke <steamid64>." )]
	public static void RevokeCommand( Connection caller, string account )
	{
		var scene = Game.ActiveScene;
		if ( !CurrentOperator( caller, scene ) || !TryAppliedAccess( scene, out var access ) ) return;
		DrnStaffAdmin.ConsoleAssign( access, account ?? "", null );
	}

	[ConCmd( "rp_staff_groups", ConVarFlags.Server | ConVarFlags.Admin, Help = "List staff groups with rank, parent, members and effective capabilities." )]
	public static void GroupsCommand( Connection caller )
	{
		var scene = Game.ActiveScene;
		if ( !CurrentOperator( caller, scene ) || !TryAppliedAccess( scene, out var access ) ) return;
		foreach ( var g in access.groups.All.OrderByDescending( g => g.Rank ) )
			Log.Info( $"{g.Id} \"{g.Title}\" rank {g.Rank}{(g.Inherits is null ? "" : " inherits " + g.Inherits)} · {g.Members.Count} members · {string.Join( ", ", access.groups.Effective( g.Id ) )}" );
	}

	public override void Dispose()
	{
		ready = false;
		base.Dispose();
	}
}
