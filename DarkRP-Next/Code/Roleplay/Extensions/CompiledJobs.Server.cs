using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		public static partial class Server
		{
			/// <summary>Stage public metadata on the dedicated game thread. Dispose before replacing a registration.</summary>
			public static bool TryRegisterJob( AddonJob job, out IDisposable registration, out string error )
				=> CompiledJobs.TryRegister( job, out registration, out error );
		}
	}
}

namespace DarkRPNext
{
	internal static class CompiledJobs
	{
		private static readonly Dictionary<string, Registration> Active = new( StringComparer.Ordinal );
		internal static IEnumerable<AddonJob> Entries => Active.Values.Select( entry => entry.Job );

		// Borrowed identity for approval checks. Only the registering addon owns disposal.
		internal static IDisposable Find( string id )
			=> id is not null && Active.TryGetValue( id, out var entry ) ? entry : null;

		internal static bool TryRegister( AddonJob job, out IDisposable registration, out string error )
		{
			registration = null;
			error = "Job registration requires a dedicated server.";
			if ( !Application.IsDedicatedServer ) return false;

			try
			{
				if ( !AddonJobCatalog.TryMerge( ResourceLibrary.GetAll<JobResource>(), Entries.Append( job ),
					new[] { "drn.citizen", "drn.courier" }, out _, out error ) ) return false;

				// A failed refresh can retain a mounted approval after its asset disappears.
				// Masking it with a temporary handle would reopen admission on disposal.
				if ( Api.Rp.Server.TryGetApprovedJob( Game.ActiveScene, job.Id, out _, out _ ) )
				{
					error = $"Withdraw the existing approval for {job.Id} and refresh before registering it.";
					return false;
				}
			}
			catch ( Exception )
			{
				error = "Job registration failed.";
				return false;
			}

			var entry = new Registration( job );
			Active.Add( job.Id, entry );
			registration = entry;
			return true;
		}

		private sealed class Registration : IDisposable
		{
			public AddonJob Job { get; }

			public Registration( AddonJob job ) => Job = job;

			public void Dispose()
			{
				if ( Active.TryGetValue( Job.Id, out var current ) && ReferenceEquals( current, this ) )
					Active.Remove( Job.Id );
			}
		}
	}
}
