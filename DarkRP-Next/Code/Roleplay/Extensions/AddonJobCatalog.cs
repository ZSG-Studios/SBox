using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext
{
	/// <summary>Public job metadata. The server decides availability, actions and pay.</summary>
	[AssetType( Name = "City RP Job", Extension = "drnjob", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class JobResource : GameResource
	{
		public int SchemaVersion { get; set; }
		public string JobId { get; set; }
		public string DisplayName { get; set; }

		/// <summary>Optional: equal to this resource's own ID to replace another mounted addon's entry with that ID, once the server owner approves it in darkrp/addons/replacements.json. Empty otherwise.</summary>
		public string Replaces { get; set; }
	}

	/// <summary>Immutable copy independent of the mounted asset's lifetime.</summary>
	public readonly record struct AddonJob( string Id, string DisplayName );

	/// <summary>Build after mounts complete. Retain the previous snapshot on failure.</summary>
	public static class AddonJobCatalog
	{
		/// <summary>Last successful snapshot in this process. Initially empty.</summary>
		public static IReadOnlyList<AddonJob> Current { get; private set; } = Array.Empty<AddonJob>();

		/// <summary>Refresh on the game thread. On the host, commit approvals and metadata together.</summary>
		public static bool TryRefresh( out string error )
		{
			try
			{
				if ( !TryDiscover( new[] { "drn.citizen", "drn.courier" }, out var candidate, out error ) )
					return false;

#if SERVER
				// The loader keeps its old policy on failure. Only the reference swap may follow success.
				if ( !JobCatalogStartup.TryApprove( candidate, out error ) ) return false;
#endif
				Current = candidate;
				return true;
			}
			catch ( Exception )
			{
				error = "Job discovery failed.";
				return false;
			}
		}

		/// <summary>Preview mounted resources and, on the server, staged compiled jobs.</summary>
		public static bool TryDiscover( IEnumerable<string> reservedIds, out IReadOnlyList<AddonJob> jobs, out string error )
		{
			try
			{
#if SERVER
				// Mount callbacks can replace the scene catalog or complete a newer refresh during enumeration.
				var scene = Game.ActiveScene;
				var owner = JobCatalogStartup.For( scene );
				var previous = Current;
				if ( !TryMerge( ResourceLibrary.GetAll<JobResource>(), CompiledJobs.Entries, reservedIds, out jobs, out error ) )
					return false;

				if ( ReferenceEquals( scene, Game.ActiveScene ) && ReferenceEquals( owner, JobCatalogStartup.For( scene ) )
					&& ReferenceEquals( previous, Current ) ) return true;

				jobs = Array.Empty<AddonJob>();
				error = "Job catalog changed during discovery. Refresh again.";
				return false;
#else
				return TryBuild( ResourceLibrary.GetAll<JobResource>(), reservedIds, out jobs, out error );
#endif
			}
			catch ( Exception )
			{
				jobs = Array.Empty<AddonJob>();
				error = "Job discovery failed.";
				return false;
			}
		}

		/// <summary>Validate only the supplied resources, independently of process registrations.</summary>
		public static bool TryBuild( IEnumerable<JobResource> resources, IEnumerable<string> reservedIds,
			out IReadOnlyList<AddonJob> jobs, out string error )
		{
			try
			{
				return TryMerge( resources, Array.Empty<AddonJob>(), reservedIds, out jobs, out error );
			}
			catch ( Exception )
			{
				jobs = Array.Empty<AddonJob>();
				error = "Job discovery failed.";
				return false;
			}
		}

		internal static bool TryMerge( IEnumerable<JobResource> resources, IEnumerable<AddonJob> compiled,
			IEnumerable<string> reservedIds, out IReadOnlyList<AddonJob> jobs, out string error )
		{
			jobs = Array.Empty<AddonJob>();
			error = "Missing job resources or reserved IDs.";
			if ( resources is null || reservedIds is null ) return false;
			resources = AddonReplacements.Apply( "job", resources, x => x?.JobId, x => x?.Replaces, out var replaceError );
			if ( resources is null ) { error = replaceError; return false; }

			var used = new HashSet<string>( reservedIds, StringComparer.OrdinalIgnoreCase );
			var candidate = new List<AddonJob>();
			var mounted = resources.Select( x => (Job: new AddonJob( x?.JobId, x?.DisplayName ), Version: x?.SchemaVersion ?? 0) );
			var combined = mounted.Concat( compiled.Select( job => (Job: job, Version: 1) ) );
			foreach ( var (job, version) in combined.OrderBy( x => x.Job.Id, StringComparer.Ordinal )
				.ThenBy( x => x.Version ).ThenBy( x => x.Job.DisplayName, StringComparer.Ordinal ) )
			{
				error = "Expected a job ID of the form pack.job.";
				if ( !AddonMetadata.ValidId( job.Id ) ) return false;

				var id = job.Id;
				error = $"Unsupported schema for {id}. Expected version 1.";
				if ( version != 1 ) return false;

				error = $"Invalid display name for {id}.";
				var name = job.DisplayName;
				if ( string.IsNullOrWhiteSpace( name ) || name.Length > 48 || name != name.Trim()
					|| name.Any( c => char.IsControl( c ) || c is '<' or '>' ) ) return false;

				error = $"Duplicate or reserved job ID {id}.";
				if ( !used.Add( id ) ) return false;
				candidate.Add( job );
			}

			jobs = candidate.AsReadOnly();
			error = null;
			return true;
		}

	}
}
