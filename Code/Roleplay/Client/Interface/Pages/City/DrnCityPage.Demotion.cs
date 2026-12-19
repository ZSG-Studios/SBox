using System;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The City page's demotion vote card (Government's DrnGovernmentStatus.Demotion, P-19): who is up for
/// demotion, why, the tally and time left, and Yes / No for everyone but the target. Starting a vote lives on the
/// player card; this only shows and answers the running one. The host pushes the status on every ballot.</summary>
public partial class DrnCityPage
{
	private const string DemoteCard = "demote";

	private DrnDemotionVote? Demotion => govLoad == GovLoad.Ready ? gov.Demotion : null;

	private static string DemotionTitle( DrnDemotionVote vote ) =>
		$"Demote {(string.IsNullOrWhiteSpace( vote.TargetName ) ? "a player" : vote.TargetName)}" +
		(string.IsNullOrWhiteSpace( vote.Job ) ? "" : $" from {vote.Job}") + "?";

	private string DemotionDetail( DrnDemotionVote vote )
	{
		var by = string.IsNullOrWhiteSpace( vote.StartedBy ) ? "" : $"Started by {vote.StartedBy} · ";
		return $"{by}{DrnFormat.Duration( Left( vote.SecondsLeft ) )} left";
	}

	private static string DemotionTally( DrnDemotionVote vote ) =>
		$"Yes {DrnFormat.Number( vote.Yes )} · No {DrnFormat.Number( vote.No )} · {DrnFormat.Number( vote.Needed )} votes needed";

	private static string DemotionMine( DrnDemotionVote vote ) => vote.MyVote switch
	{
		1 => "You voted yes.",
		0 => "You voted no.",
		2 => "This vote is about you, so you can't vote.",
		_ => null,
	};

	private void VoteDemotion( bool yes ) => Act( DemoteCard, DrnGovernmentAction.DemoteVote, Guid.Empty, "", yes ? 1 : 0 );
}
