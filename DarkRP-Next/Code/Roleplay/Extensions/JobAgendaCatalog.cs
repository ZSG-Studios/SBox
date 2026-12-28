namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using Sandbox;

	/// <summary>Build a detached snapshot from trusted current job IDs. Never changes the job catalog.</summary>
	public static class JobAgendaCatalog
	{
		/// <summary>Read current mounts after job discovery. Repeat after jobs or packs change.</summary>
		public static bool TryDiscover( IEnumerable<string> currentJobIds,
			out IReadOnlyList<JobAgenda> agendas, out string error ) =>
			TryBuild( ResourceLibrary.GetAll<JobAgendaResource>(), currentJobIds, out agendas, out error );

		/// <summary>Return one entry per referenced job in ordinal order, or an empty list on failure.</summary>
		public static bool TryBuild( IEnumerable<JobAgendaResource> resources, IEnumerable<string> currentJobIds,
			out IReadOnlyList<JobAgenda> agendas, out string error )
		{
			agendas = Array.Empty<JobAgenda>();
			error = "Missing job agendas or current job IDs.";
			if ( resources is null || currentJobIds is null ) return false;

			var known = new HashSet<string>( StringComparer.Ordinal );
			error = "Invalid or repeated current job ID.";
			foreach ( var id in currentJobIds )
				if ( !AddonMetadata.ValidId( id ) || !known.Add( id ) ) return false;

			var candidate = new List<JobAgenda>();
			foreach ( var resource in resources.OrderBy( item => item?.JobId, StringComparer.Ordinal ) )
			{
				error = "Expected a canonical job ID and plain instructions of 1 to 240 UTF-16 units.";
				if ( !JobAgenda.TryRead( resource, out var agenda ) ) return false;

				if ( !known.Contains( agenda.JobId ) )
				{
					error = $"Unknown job for agenda {agenda.JobId}.";
					return false;
				}
				if ( candidate.Count > 0 && candidate[^1].JobId == agenda.JobId )
				{
					error = $"Duplicate agenda for {agenda.JobId}.";
					return false;
				}
				candidate.Add( agenda );
			}

			agendas = candidate.AsReadOnly();
			error = null;
			return true;
		}
	}
}
