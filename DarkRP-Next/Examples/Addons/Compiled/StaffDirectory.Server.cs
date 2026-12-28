using System.Linq;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Job field for one player in an already authorized, private staff view.</summary>
internal static class StaffDirectory
{
	/// <summary>Replace the entire field on each read. A job label never proves staff access.</summary>
	internal static string RenderJob( Connection actor )
	{
		const string unavailable = "Job unavailable.";
		if ( !Rp.Jobs.TryGetCurrent( actor, out var id ) ) return unavailable;

		JobId? builtIn = id switch
		{
			"drn.citizen" => JobId.Citizen,
			"drn.courier" => JobId.Courier,
			_ => null
		};

		string name;
		if ( builtIn.HasValue )
			name = Rp.Jobs.GetAll().FirstOrDefault( job => job.Id == builtIn.Value )?.Name;
		else if ( Rp.Server.TryGetApprovedJob( Game.ActiveScene, id, out var job, out _ ) && job.Id == id )
			name = job.DisplayName;
		else
			return unavailable;

		return string.IsNullOrWhiteSpace( name ) ? unavailable : $"{name} ({id})";
	}
}
