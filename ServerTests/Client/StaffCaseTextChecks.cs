using DarkRPNext.Client;

// Scoreboard 6d6afae: the staff Reports queue reads the host's case reply through DrnStaffCaseText (compiled unchanged).
// The texts below are built exactly as GameManager.Reports.Server builds its English case reply (heading, ID, details).
static class StaffCaseTextChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var id = Guid.NewGuid().ToString( "N" );
		string Reply( string heading, params string[] extra ) =>
			string.Join( "\n", new[] { heading, $"ID {id}", "From 76561198000000001  •  About 76561198000000002", "Reason: Random killing: shot me at spawn" }.Concat( extra ) );

		check( DrnStaffCaseText.Lines( "  a \n\n b\r\n  \nc" ).SequenceEqual( ["a", "b", "c"] ) && DrnStaffCaseText.Lines( null ).Length == 0,
			"case lines are the trimmed non-empty lines of the reply" );
		check( DrnStaffCaseText.Short( id ) == "#" + id[..8] && DrnStaffCaseText.Short( "abc" ) == "abc" && DrnStaffCaseText.Short( null ) == null,
			"a short case ID is # and the first eight characters; shorter IDs stay as they are" );
		check( DrnStaffCaseText.Parse( id, [] ) == null && DrnStaffCaseText.Parse( id, null ) == null, "an empty reply is no case" );

		var open = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "Open report 1 of 3", "Clarification pending." ) ) );
		check( open.Id == id && open.Heading == "Open report 1 of 3" && open.Reporter == 76561198000000001 && open.Target == 76561198000000002
			&& open.Reason == "Random killing: shot me at spawn" && open.Notes.SequenceEqual( ["Clarification pending."] )
			&& !open.Mine && !open.TakenByOther && !open.CanRenew,
			"an open case reads heading, both accounts and the reason; the ID line is skipped and other lines are notes" );

		var mine = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "Open report 2 of 3 | Claimed by you", "Claim remaining: 240s | Renewal available" ) ) );
		check( mine.Mine && !mine.TakenByOther && mine.CanRenew, "a case claimed by you with a renewal left is mine and renewable" );
		var used = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "Open report 2 of 3 | Claimed by you", "Claim remaining: 240s | Renewal used" ) ) );
		check( used.Mine && !used.CanRenew, "a used renewal is not renewable" );
		var taken = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "Open report 3 of 3 | Already claimed" ) ) );
		check( !taken.Mine && taken.TakenByOther && !taken.CanRenew, "a case another staff member claimed is taken by another" );
		var both = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "Open report 3 of 3 | Already claimed", "Claim remaining: 10s" ) ) );
		check( both.Mine && !both.TakenByOther, "a case with your own claim time left is never also taken by another" );
		var list = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "My claimed report 1 of 2 | Answered requests: 1" ) ) );
		check( list.Mine && !list.TakenByOther, "a case from your claimed list is mine" );
		var help = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "My claims still needing help 1/2", "Claim remaining: 30s" ) ) );
		check( help.Mine, "a claim still needing help is mine through its claim-remaining line" );

		var helpHeading = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "My claims still needing help 1/2" ) ) );
		check( helpHeading.Mine, "the help-only claimed list heading alone marks the case mine (0bec480)" );

		// 0bec480: French replies, built as the server builds them for French staff.
		string French( string heading, params string[] extra ) =>
			string.Join( "\n", new[] { heading, $"ID {id}", "De 76561198000000001  •  À propos de 76561198000000002", "Motif : Random killing: shot me at spawn" }.Concat( extra ) );
		var fr = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( French( "Signalement ouvert 1 sur 3", "En attente d’une précision." ) ) );
		check( fr.Reporter == 76561198000000001 && fr.Target == 76561198000000002 && fr.Reason == "Random killing: shot me at spawn"
			&& fr.Notes.SequenceEqual( ["En attente d’une précision."] ) && !fr.Mine && !fr.TakenByOther && !fr.CanRenew,
			"a French case reads both accounts and the reason; other lines are notes" );
		var frMine = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( French( "Signalement ouvert 2 sur 3 | Pris en charge par vous",
			"Prise en charge : 240 s restantes | Renouvellement disponible" ) ) );
		var frUsed = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( French( "Signalement ouvert 2 sur 3 | Pris en charge par vous",
			"Prise en charge : 240 s restantes | Renouvellement utilisé" ) ) );
		check( frMine.Mine && frMine.CanRenew && !frMine.TakenByOther && frUsed.Mine && !frUsed.CanRenew,
			"a French case claimed by you is mine; renewable only while the renewal is available" );
		var frTaken = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( French( "Signalement ouvert 3 sur 3 | Déjà pris en charge" ) ) );
		check( !frTaken.Mine && frTaken.TakenByOther, "a French case another staff member claimed is taken by another" );
		check( DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( French( "Mes signalements en cours 1 sur 2" ) ) ).Mine
			&& DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( French( "Mes signalements nécessitant encore de l’aide 1/2" ) ) ).Mine
			&& DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( French( "Signalement ouvert 1 sur 1", "Prise en charge : 5 s restantes" ) ) ).Mine,
			"French claimed-list headings and the French claim-time line mark the case mine" );
		var frTwo = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( French( "Signalement ouvert 1 sur 1", "Motif : second", "Reason: third" ) ) );
		check( frTwo.Reason == "Random killing: shot me at spawn" && frTwo.Notes.SequenceEqual( ["Motif : second", "Reason: third"] ),
			"only the first Reason or Motif line counts in either language" );

		// 0bec480: the case trail, as GameManager.Reports.Server sends it.
		check( DrnStaffCaseText.Trail( "Report trail 1/2\nClaimed by staff\nResolved" ).SequenceEqual( ["Claimed by staff", "Resolved"] )
			&& DrnStaffCaseText.Trail( "Historique du signalement 2/2\nRésolu" ).SequenceEqual( ["Résolu"] ),
			"a case trail gives its rows in English and French" );
		check( DrnStaffCaseText.Trail( "No report actions on this page." )?.Length == 0 && DrnStaffCaseText.Trail( "Aucune action sur cette page." )?.Length == 0
			&& DrnStaffCaseText.Trail( "Report trail 1/1" )?.Length == 0,
			"a trail with no actions is empty, never left loading" );
		check( DrnStaffCaseText.Trail( "Report history 1/3\nrow" ) == null && DrnStaffCaseText.Trail( "Report claimed." ) == null && DrnStaffCaseText.Trail( "" ) == null,
			"other replies (the whole history, staff statuses, nothing) are not a case trail" );

		// fd55934: each trail row ("{label} | {id:N} | {age}" from the server) shows without the 32-hex report ID.
		check( DrnStaffCaseText.TrailText( $"Claimed (latest retained claim change) | {id} | 312s ago" ) == "Claimed (latest retained claim change) · 312s ago"
			&& DrnStaffCaseText.TrailText( $"Résolu | {id} | il y a 5 s" ) == "Résolu · il y a 5 s"
			&& DrnStaffCaseText.TrailText( $"Released | {id} | Age unavailable" ) == "Released · Age unavailable",
			"a trail row drops the report ID and joins its label and age with \" · \"" );
		check( DrnStaffCaseText.TrailText( "Note | 0123456789abcdef | 2s ago" ) == "Note · 0123456789abcdef · 2s ago"
			&& DrnStaffCaseText.TrailText( $"Note | {id}x | 2s ago" ) == $"Note · {id}x · 2s ago"
			&& DrnStaffCaseText.TrailText( " |  | " ) == "" && DrnStaffCaseText.TrailText( null ) == "",
			"only an exact 32-hex ID is dropped; other parts stay, blank parts and null give nothing" );

		var twoReasons = DrnStaffCaseText.Parse( id, DrnStaffCaseText.Lines( Reply( "Open report 1 of 1", "Reason: forged second reason" ) ) );
		check( twoReasons.Reason == "Random killing: shot me at spawn" && twoReasons.Notes.SequenceEqual( ["Reason: forged second reason"] ),
			"only the first Reason line is the reason; a later one stays a note" );
		var spoof = DrnStaffCaseText.Parse( id, ["Open report 1 of 1", $"ID {id}", "From 1  •  About 2", "Reason: Claimed by you | Already claimed"] );
		check( !spoof.Mine && !spoof.TakenByOther, "claim words inside the reason never mark the case mine or taken" );
	}
}
