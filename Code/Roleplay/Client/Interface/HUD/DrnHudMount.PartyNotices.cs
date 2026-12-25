#if !SERVER
using System;
using System.Collections.Generic;

namespace DarkRPNext.Client;

// Party invites (D-51, D-52): the host pushes the invitee's party state; each invite not shown yet becomes a notification card.
internal sealed partial class DrnHudMount
{
	private static bool partyInvitesHeard;
	// Party and expiry: a later invite to the same party has a new expiry, so it shows again.
	private static readonly HashSet<(string Party, long Expires)> partyInvitesShown = new();
	internal const float PartyInviteSeconds = 12;

	private static void ShowPartyInvites()
	{
		if ( GameManager.LocalPartyState?.Invites is not { } invites ) return;
		foreach ( var invite in invites )
			if ( partyInvitesShown.Add( (invite.PartyId, invite.ExpiresUnix) ) )
				DrnNotify.Show( DrnNotifyKind.Info, "Party invite", PartyInviteLine( invite, DrnControls.Label( DrnControl.PartyMenu ) ),
					key: $"party-invite:{invite.PartyId}", icon: "group_add", seconds: PartyInviteSeconds );
	}

	internal static string PartyInviteLine( DrnPartyInvite invite, string key )
	{
		var answer = string.IsNullOrWhiteSpace( key ) || key.Equals( "Off", StringComparison.OrdinalIgnoreCase )
			? "Open Party in the menu to answer."
			: $"Press {key} to answer.";
		return $"{invite.FromName} invited you to {invite.PartyName}. {answer}";
	}

	// Once per load; removing first keeps a hotload from adding the handler twice. An invite already waiting shows at once.
	private static void HearPartyInvites()
	{
		if ( partyInvitesHeard ) return;
		partyInvitesHeard = true;
		GameManager.LocalPartyChanged -= ShowPartyInvites;
		GameManager.LocalPartyChanged += ShowPartyInvites;
		ShowPartyInvites();
	}
}
#endif
