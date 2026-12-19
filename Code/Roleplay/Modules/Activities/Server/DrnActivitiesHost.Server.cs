using DarkRPNext.Api;

namespace DarkRPNext;

// Activities on the dedicated host: the policy file, ready profiles, the job id, reward payments through the business
// ledger, saved state, and courier deliveries counted as the "delivery" metric.
public sealed partial class DrnActivitiesHost
{
	/// <summary>Runtime state lives in a drn_* folder; darkrp/ keeps only the owner's settings.</summary>
	internal const string StateRoot = "drn_activities", StatePath = StateRoot + "/state.json";
	/// <summary>Where the state lived before; read once when the new file doesn't exist yet, never written or deleted.</summary>
	internal const string LegacyStatePath = "darkrp/activities-state.json";
	private static IDisposable deliveries;

	static partial void BackendStart( DrnActivitiesHost host )
	{
		if ( !ActivitiesPolicy.Load( out var message ) ) Log.Warning( $"[drn.activities] {message}" );
		else Log.Info( $"[drn.activities] {message}" );

		deliveries?.Dispose();
		deliveries = null;
		if ( Rp.Server.TryObserveDeliveries( host.Scene, "drn.activities", 100, d => Record( d.Account, DrnActivityMetrics.Delivery ), out var subscription ) )
			deliveries = subscription;
	}

	static partial void BackendStop( DrnActivitiesHost host )
	{
		deliveries?.Dispose();
		deliveries = null;
	}

	static partial void BackendReady( Connection owner, ref bool ready ) => ready = GameManager.ActivitiesReady( owner );

	static partial void BackendJob( Connection owner, ref string job )
	{
		if ( Rp.Jobs.TryGetCurrent( owner, out var current ) && !string.IsNullOrEmpty( current ) ) job = current;
	}

	static partial void BackendPay( Connection owner, long account, int amount, Guid receipt, bool city, ref DrnRewardResult result ) =>
		result = GameManager.ActivitiesPay( owner, account, amount, receipt, city );

	static partial void BackendReturnToCitizen( Connection owner, string reason, ref bool done, ref string refusal )
	{
		done = GameManager.ActivitiesReturnToCitizen( owner );
		if ( !done ) refusal = "Server kept the job (profile not ready, already Citizen, or not committed)";
	}

	static partial void BackendLoad( ref string json )
	{
		try
		{
			var data = FileSystem.Data;
			if ( data.FileExists( StatePath ) ) json = data.ReadAllText( StatePath );
			else if ( data.FileExists( LegacyStatePath ) )
			{
				// Read-once migration: the next save writes the new file, which wins from then on. The old file stays
				// untouched, so rolling back to an older server still finds it.
				json = data.ReadAllText( LegacyStatePath );
				Log.Info( $"[drn.activities] read {LegacyStatePath} once; saving to {StatePath} from now on" );
			}
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.activities] cannot read {StatePath}: {e.Message}" );
		}
	}

	static partial void BackendSave( string json )
	{
		try
		{
			if ( !FileSystem.Data.DirectoryExists( StateRoot ) ) FileSystem.Data.CreateDirectory( StateRoot );
			FileSystem.Data.WriteAllText( StatePath, json );
		}
		catch ( Exception e ) { Log.Warning( $"[drn.activities] cannot write {StatePath}: {e.Message}" ); }
	}

	[ConCmd( "rp_activities_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Activities: read darkrp/activities.json again. An invalid file changes nothing." )]
	internal static void ReloadCommand()
	{
		if ( !Networking.IsHost || !Application.IsDedicatedServer ) return;
		var ok = ActivitiesPolicy.Load( out var message );
		if ( ok ) Log.Info( $"[drn.activities] {message}" );
		else Log.Warning( $"[drn.activities] {message}" );
	}
}
