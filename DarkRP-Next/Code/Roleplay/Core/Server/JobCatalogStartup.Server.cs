using System.Collections.Generic;
using System.Linq;
using DarkRPNext.Api;
using Sandbox;

namespace DarkRPNext;

/// <summary>Discover mounted job metadata after the dedicated host loads its scene.</summary>
internal sealed class JobCatalogStartup : GameObjectSystem<JobCatalogStartup>, ISceneStartup
{
	private readonly JobApprovals approvals = new();
	internal DenyRuleRegistry<JobAdmission> Rules { get; } = new();
	private IReadOnlyList<AddonJob> published;
	private readonly record struct Registration( System.IDisposable Provider, object Identity );
	private Dictionary<string, Registration> registrations;
	private bool evaluating;

	public JobCatalogStartup( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( Application.IsDedicatedServer && !Game.IsOnMenu ) Refresh();
	}

	[ConCmd( "rp_jobs_refresh", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload addon job metadata and operator approvals together." )]
	public static void RefreshCommand( Connection caller )
	{
		if ( Application.IsDedicatedServer && caller?.IsHost == true ) Refresh();
	}

	internal static JobCatalogStartup For( Scene scene )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu || scene is null || !scene.IsValid()
			|| scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene ) return null;
		var system = Get( scene );
		return system?.Scene == scene ? system : null;
	}

	internal static bool TryApprove( IReadOnlyList<AddonJob> candidate, out string error )
	{
		error = "No active dedicated job catalog.";
		var system = For( Game.ActiveScene );
		if ( system is null ) return false;
		// Prepare continuity against the previous policy before TryReload swaps it.
		var tokens = new Dictionary<string, Registration>( System.StringComparer.Ordinal );
		foreach ( var job in candidate )
		{
			var provider = CompiledJobs.Find( job.Id );
			var continuous = ReferenceEquals( system.published, AddonJobCatalog.Current )
				&& system.approvals.Resolve( job.Id ).Status == JobApprovalStatus.Approved
				&& system.CurrentRegistration( job.Id );
			tokens.Add( job.Id, new Registration( provider, continuous ? system.registrations[job.Id].Identity : new object() ) );
		}
		if ( !system.approvals.TryReload( candidate.Select( job => (job.Id, job.DisplayName) ), out error ) ) return false;
		system.registrations = tokens;
		system.published = candidate;
		return true;
	}

	internal JobApproval Lookup( string id )
	{
		if ( CityJobs.Is( id ) )
			return RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( "Jobs" ) ? CityJobs.Approval( id ) : default;
		if ( published is null || !ReferenceEquals( published, AddonJobCatalog.Current )
			|| !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Jobs" ) ) return default;
		return CurrentRegistration( id ) ? approvals.Resolve( id ) : default;
	}

	/// <summary>Opaque identity of an uninterrupted optional job approval. Compare only by reference.</summary>
	internal static object ApprovalIdentity( Scene scene, string id )
	{
		var system = For( scene );
		if ( system is null || system.Lookup( id ).Status != JobApprovalStatus.Approved
			|| !RpConfig.Current.Enabled( "Characters" ) ) return null;
		if ( CityJobs.Is( id ) ) return CityJobs.Identity( id );
		return system.registrations[id].Identity;
	}

	private bool CurrentRegistration( string id ) => id is not null && registrations is not null
		&& registrations.TryGetValue( id, out var token ) && ReferenceEquals( token.Provider, CompiledJobs.Find( id ) );

	internal IReadOnlySet<string> ActiveJobIds()
	{
		if ( published is null || !ReferenceEquals( published, AddonJobCatalog.Current )
			|| RpConfig.Current is not { } settings || !settings.Enabled( "Characters" )
			|| !settings.Enabled( "Jobs" ) ) return null;
		var ids = new HashSet<string>( System.StringComparer.Ordinal ) { "drn.citizen", "drn.courier" };
		foreach ( var city in CityJobs.All ) ids.Add( city.Id );
		foreach ( var job in published )
			if ( CurrentRegistration( job.Id ) && approvals.Resolve( job.Id ).Status == JobApprovalStatus.Approved ) ids.Add( job.Id );
		return ids;
	}

	internal bool CanEnter( Connection actor, string id, int occupied, out RuleDenial? denial )
	{
		denial = null;
		if ( evaluating || actor is null || actor.SteamId.Value <= 0 || Connection.Find( actor.Id ) != actor ) return false;
		var job = Lookup( id );
		if ( !job.HasRoom( occupied ) || !RpConfig.Current.Enabled( "Characters" ) ) return false;

		var snapshot = published;
		var context = new JobAdmission( actor.SteamId.Value, job.Id, occupied, job.MaxOccupants.Value );
		evaluating = true;
		try
		{
			denial = Rules.Evaluate( context );
		}
		finally
		{
			evaluating = false;
		}

		// A compiled callback can synchronously trigger a refresh, disconnect or scene teardown.
		return denial is null && For( Scene ) == this && ReferenceEquals( snapshot, published )
			&& Connection.Find( actor.Id ) == actor && actor.SteamId.Value == context.Account
			&& Lookup( id ).HasRoom( occupied ) && RpConfig.Current.Enabled( "Characters" );
	}

	public override void Dispose()
	{
		published = null;
		registrations = null;
		Rules.Clear();
		base.Dispose();
	}

	private static void Refresh()
	{
		if ( !AddonJobCatalog.TryRefresh( out var error ) )
		{
			Log.Warning( $"Job refresh failed. Keeping the previous metadata and approvals. {error}" );
			return;
		}

		Log.Info( $"Loaded {AddonJobCatalog.Current.Count} addon job definitions and refreshed approvals." );
	}
}
