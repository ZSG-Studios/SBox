using System.Linq;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Plain text for a trusted server view. Query again each time the view opens.</summary>
internal static class CivicDirectory
{
	/// <summary>Show the current rules in enactment order. Page numbers are temporary.</summary>
	internal static string Render( Scene scene )
	{
		var laws = Rp.Laws.GetAll( scene );
		if ( laws.Count == 0 ) return "No active laws available.";

		return string.Join( "\n", laws.Select( ( law, index ) => $"{index + 1}. {law.Id} — {law.Text}" ) );
	}

	/// <summary>Refresh a selection by exact ID, even if the previous page has moved.</summary>
	internal static string RenderSelection( Scene scene, string id )
	{
		return Rp.Laws.TryGet( scene, id, out var law )
			? $"{law.Id} — {law.Text}"
			: "Law unavailable.";
	}
}
