using System;
using Sandbox;

namespace DarkRPNext.Api;

/// <summary>Read-only inputs for one custom job check. Counts come from the host.</summary>
public readonly record struct JobAdmission( long Account, string JobId, int Occupied, int MaxOccupants );

public static partial class Rp
{
	public static partial class Server
	{
		/// <summary>Detached approved optional jobs for this scene. Actor eligibility is checked at admission.</summary>
		public static System.Collections.Generic.IReadOnlyList<AddonJob> GetApprovedJobs( Scene scene )
		{
			var jobs = new System.Collections.Generic.List<AddonJob>();
			foreach ( var item in AddonJobCatalog.Current )
				if ( TryGetApprovedJob( scene, item.Id, out var approved, out _ ) ) jobs.Add( approved );
			return jobs.AsReadOnly();
		}

		/// <summary>Look up one exact, enabled optional job. Does not evaluate the actor or reserve capacity.</summary>
		public static bool TryGetApprovedJob( Scene scene, string jobId, out AddonJob job, out int maxOccupants )
		{
			job = default;
			maxOccupants = 0;
			var system = JobCatalogStartup.For( scene );
			if ( system is null ) return false;
			var approval = system.Lookup( jobId );
			if ( approval.Status != JobApprovalStatus.Approved ) return false;
			job = new AddonJob( approval.Id, approval.DisplayName );
			maxOccupants = approval.MaxOccupants.Value;
			return true;
		}

		/// <summary>Register a veto for this scene only. Dispose on module unload. Exceptions veto.</summary>
		public static bool TryRegisterJobRule( Scene scene, string ruleId, int order,
			Predicate<JobAdmission> denies, out IDisposable registration )
		{
			registration = null;
			var system = JobCatalogStartup.For( scene );
			if ( system is null || denies is null ) return false;

			// The rule snapshot can outlive its owner if an earlier callback replaces the catalog.
			// CanEnter rejects the original decision after dispatch.
			return system.Rules.TryRegister( ruleId, order,
				context => JobCatalogStartup.For( scene ) == system && denies( context ), out registration );
		}

		/// <summary>Read current host occupancy and check optional job policy without reserving a seat.
		/// A failed occupancy lookup returns false without a rule denial.</summary>
		public static bool CanEnterJob( Scene scene, Connection actor, string jobId, out RuleDenial? denial )
		{
			denial = null;
			return Rp.Jobs.TryGetOccupancy( scene, jobId, out var occupied, out _ )
				&& CanEnterJob( scene, actor, jobId, occupied, out denial );
		}

		/// <summary>Check current policy, capacity and vetoes without reserving a slot or changing sessions.
		/// False with no rule denial means a prerequisite failed. Always check the boolean result.</summary>
		public static bool CanEnterJob( Scene scene, Connection actor, string jobId, int occupied, out RuleDenial? denial )
		{
			denial = null;
			var system = JobCatalogStartup.For( scene );
			return system != null && system.CanEnter( actor, jobId, occupied, out denial );
		}
	}
}
