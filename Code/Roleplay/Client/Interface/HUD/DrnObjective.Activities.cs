using System;
using System.Collections.Generic;

namespace DarkRPNext.Client;

// Activities' HUD chips (Modules/Activities, 1b16448) under the objective card, top left: Away, the running event and an
// open prize draw. DrnActivities is host-fed and read-only; a feature the server has off reads as null/false and shows
// nothing. Entering a draw stays on the Activities card (Home) and rp_draw_enter.
public partial class DrnObjective
{
	/// <summary>One chip. Tone: 0 muted, 1 accent, 2 warning, 3 success. Progress 0–1, or -1 for no bar.</summary>
	internal readonly record struct Chip( string Icon, string Text, string Detail, int Tone, float Progress );

	private List<Chip> chips = new();

	internal static List<Chip> Chips()
	{
		var list = new List<Chip>( 3 );
		if ( !DrnActivities.Available || !GamePreferences.DrawHud ) return list;

		if ( DrnActivities.Away && !DrnActivities.AfkWarning )
			list.Add( new Chip( "bedtime", "Away", "Move to come back.", 2, -1 ) );

		if ( DrnActivities.Event is { } e )
		{
			var title = string.IsNullOrWhiteSpace( e.Title ) ? "Event" : e.Title.Trim();
			var left = DrnActivities.SecondsUntil( e.EndsAt );
			var text = left > 0 ? $"{title} · {DrnCustodyCard.Clock( left )}" : title;
			if ( !e.Eligible ) list.Add( new Chip( "emoji_events", text, "Not for your job", 0, -1 ) );
			else if ( e.Done ) list.Add( new Chip( "emoji_events", text, "Done", 3, -1 ) );
			else if ( e.Goal > 0 )
				list.Add( new Chip( "emoji_events", text, $"{Math.Clamp( e.Progress, 0, e.Goal ):N0} / {e.Goal:N0}", 1,
					Math.Clamp( e.Progress / (float)e.Goal, 0f, 1f ) ) );
			else list.Add( new Chip( "emoji_events", text, null, 1, -1 ) );
		}

		if ( DrnActivities.Draw is { } d )
		{
			var left = DrnActivities.SecondsUntil( d.ClosesAt );
			var head = d.Entered ? "Entered" : "Prize draw open";
			var text = $"{head} · {DrnFormat.Money( d.Prize )}" + (left > 0 ? $" · {DrnCustodyCard.Clock( left )}" : "");
			list.Add( new Chip( "confirmation_number", text, null, d.Entered ? 3 : 1, -1 ) );
		}
		return list;
	}

	// Revision covers every change from the host; the countdowns tick on whole seconds.
	private int ChipsHash()
	{
		var hash = new HashCode();
		hash.Add( DrnActivities.Revision );
		foreach ( var chip in chips ) hash.Add( chip );
		return hash.ToHashCode();
	}
}
