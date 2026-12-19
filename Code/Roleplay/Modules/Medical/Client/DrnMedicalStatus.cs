#if !SERVER
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Medical's status chips on the HUD (DrnStatusEffects, source <c>medical</c>), read from the host's pushes. An on-duty
/// paramedic sees "EMS call · {patient}" for the call they accepted, or "EMS calls · N waiting" while calls wait. The
/// downed state and care offers have their own HUD cards, so they add no chip. Presentation only: the host decides.
/// </summary>
internal static class DrnMedicalStatus
{
	internal const string Source = "medical";

	internal static IEnumerable<DrnStatusEffect> Current()
	{
		var calls = GameManager.LocalEmsCalls;
		if ( calls is null || calls.Count == 0 ) yield break;
		var me = Connection.Local?.SteamId.Value ?? 0;
		var mine = calls.FirstOrDefault( c => c.State == DrnEmsCallState.Accepted && me != 0 && c.Responder == me );
		if ( mine.Id != System.Guid.Empty )
		{
			yield return new DrnStatusEffect( "medical.ems-call", DrnStatusSeverity.Warning, float.NaN, "emergency",
				Clip( $"EMS call · {mine.PatientName}", 40 ), "Go to the patient and revive them. Directions are in City · Places." );
			yield break;
		}
		var waiting = calls.Count( c => c.State == DrnEmsCallState.Waiting );
		if ( waiting > 0 )
			yield return new DrnStatusEffect( "medical.ems-waiting", DrnStatusSeverity.Warning, float.NaN, "emergency",
				waiting == 1 ? "EMS call waiting" : $"EMS calls · {waiting} waiting", "Accept one on the Business page, Care tab." );
	}

	private static string Clip( string text, int max ) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
#endif
