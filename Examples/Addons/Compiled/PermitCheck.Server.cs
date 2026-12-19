using System.Linq;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>
/// Government example: gate an addon action on a city permit and the current emergency, and list the laws in force.
/// Host only: off the dedicated host <c>Rp.Government</c> answers "no" and <c>Rp.Laws</c> answers empty.
/// </summary>
internal static class PermitCheck
{
	/// <summary>True when <paramref name="player"/> may open a market stall: the "business" permit and no emergency.</summary>
	internal static bool MayTrade( Connection player, out string reason )
	{
		if ( !Rp.Government.HasPermit( player, "business" ) )
		{
			reason = "You need a business permit from City Hall.";
			return false;
		}

		if ( Rp.Government.Emergency( Game.ActiveScene ) != DrnEmergencyKind.None )
		{
			reason = "Stalls are closed during a city emergency.";
			return false;
		}

		reason = null;
		return true;
	}

	/// <summary>One line per law in force, for a noticeboard or a log.</summary>
	internal static string LawsInForce( Scene scene ) =>
		string.Join( "\n", Rp.Laws.GetAll( scene ).Select( law => $"{law.Id}: {law.Text}" ) );
}
