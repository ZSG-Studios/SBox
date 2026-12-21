#if !SERVER
using System.Globalization;
using Sandbox.UI;
using Participant = DarkRPNext.Client.CityOverlay.Participant;

namespace DarkRPNext.Client;

/// <summary>Transient private reply or report detail. The report form lives on the Reports page. No chat, cookies or console output.</summary>
public sealed class ReportPanel : PanelComponent, Component.ISceneStage
{
	private const string InvalidReport = "Check the other player's active SteamID64 and enter 1–240 plain text characters.";
	private CityOverlay.Audience audience;
	private long viewerAccount;
	private string message;
	private string language;
	private Label heading;
	private Label body;
	private Panel replyFocus;
	private Guid reportId;
	private Participant reporterAtOpen;
	private Label reporterNotice;
	private Label reportedPlayerCaption;
	private bool? claimedByViewerAtRead;
	private CityOverlay.RecipientRow reportedPlayer;
	private Button reviewAction;
	private Button progressAction;
	private Label progressHint;
	private string progressRoute, progressUnconfirmed, manualProgressRoute;
	private double progressUntil;
	private Guid existingReceipt;
	private CityOverlay progressOwner;
	private Button dismissAction;
	private Label repliesHint;
	private Label resolutionHint;
	private const int ReasonLimit = 240;
	private enum ReasonIssue { None, Blank, TooLong, Markup, NonPlain }
	private double expires;
	private bool closed;

	internal static void Open( GameManager manager, string message, Action<string, string> submit, Guid reportId = default )
	{
		// The report form lives on the M menu's Reports page now; this panel only shows the host's replies and report details.
		if ( submit != null ) { DrnReportsPage.OpenForm(); return; }
		// The host paced a request out: send it again instead of showing "Busy" (DrnReportLink).
		if ( reportId == Guid.Empty && DrnStaffReplies.TakeBusy( message ) ) return;
		if ( reportId == Guid.Empty && DrnReportsPage.TakeReply( message ) ) return;
		if ( DrnStaffReplies.Take( reportId, message ) ) return;
		DisplayPrivate( manager, message, reportId );
	}

	// The host already identified this receipt. It cannot answer a pending form or staff action.
	internal static void OpenOwnProgress( GameManager manager, string message ) =>
		DisplayPrivate( manager, message, Guid.Empty );

	private static void DisplayPrivate( GameManager manager, string message, Guid reportId )
	{
		var scene = Game.ActiveScene;
		if ( Connection.Local is not { } local || !CityOverlay.HasLiveRecipient( manager, local.Id ) ) return;
		var recipient = new CityOverlay.Audience( manager, local, local.Id );
		var originalAccount = local.SteamId.Value;
		var panels = scene.GetAllComponents<ReportPanel>().ToArray();
		var previousOverlay = CityOverlay.ActiveOverlay( scene );
		foreach ( var previous in panels )
			previous.Close();
		// Closing an older panel can synchronously open a newer reply.
		if ( !CanHandOff( scene, recipient, originalAccount, previousOverlay ) ) return;

		// Retire already rendered actions even if this report closes before the next tick.
		foreach ( var replies in scene.GetAllComponents<PrivateReplies>() ) replies.CollapseForReport();
		foreach ( var composer in scene.GetAllComponents<StaffComposer>() ) composer.InvalidateActions();
		if ( !CanHandOff( scene, recipient, originalAccount, previousOverlay ) ) return;

		var overlay = new GameObject( true, "Private report" )
		{
			Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked
		};
		overlay.AddComponent<ScreenPanel>().ZIndex = 300;
		var view = overlay.AddComponent<ReportPanel>();
		view.audience = recipient;
		view.viewerAccount = originalAccount;
		view.message = message;
		if ( reportId == Guid.Empty ) view.progressOwner = CityOverlay.ActiveOverlay( scene );
		if ( !string.IsNullOrEmpty( message ) ) view.reportId = reportId;
		view.expires = RealTime.NowDouble + 30;
		if ( view.reportId != Guid.Empty || AssignmentHeading( message ) != null )
			GameManager.StaffChoicesInvalidated += view.RetireStaffReceipt;
	}

	private void RetireStaffReceipt()
	{
		if ( !ValidSession() || (reportId == Guid.Empty && AssignmentHeading( message ) == null) ) return;
		Close();
	}

	protected override void OnTreeFirstBuilt()
	{
		if ( !ValidSession() ) return;
		Panel.StyleSheet.Load( DrnThemedPanel.ComponentSheet );
		Panel.StyleSheet.Load( "/Roleplay/Modules/Moderation/Client/ReportPanel.scss" );
		DrnThemeSheet.Bind( Panel, ref themePalette );
		Panel.AddClass( "drn-scrim" );
		Panel.AddClass( "drn-report-form" );
		var card = Panel.AddChild<Panel>();
		card.AddClass( "report-card" );
		card.AddClass( "drn-surface" );
		if ( reportId != Guid.Empty ) card.AddClass( "report-detail" );
		heading = card.AddChild<Label>();
		heading.AddClass( "report-heading" );
		heading.AddClass( "drn-heading" );
		// Native selection lets staff copy the displayed reference without invoking ReviewDisplayedReport.
		heading.Selectable = reportId != Guid.Empty;
		var content = card.AddChild<Panel>();
		content.AddClass( "report-scroll" );
		if ( reportId != Guid.Empty )
		{
			reportedPlayer = ReportedPlayerAtOpen( content );
			if ( reportedPlayer != null )
			{
				reportedPlayerCaption = Caption( content );
				reportedPlayerCaption.AddClass( "target-review" );
			}
		}
		body = content.AddChild<Label>();
		// Resolve only known status strings ourselves. A leading # in private text is literal.
		body.Tokenize = false;
		body.AddClass( "report-body" );
		body.AddClass( "drn-card" );
		body.Selectable = true;
		if ( reportId == Guid.Empty && TryResolutionReceipt( message, out _, out _ ) )
		{
			body.AddClass( "receipt" );
			resolutionHint = Caption( content );
		}
		// Staff details hand the case to the Reports page's staff queue.
		var canReview = reportId != Guid.Empty;
		var canReadProgress = reportId == Guid.Empty &&
			(PairRefusal( message, out existingReceipt ) || TrySubmissionReceipt( message, out existingReceipt )) &&
			existingReceipt != Guid.Empty;
		if ( canReadProgress )
		{
			body.AddClass( "receipt" );
			card.AddClass( "report-receipt" );
			progressHint = Caption( content );
		}
		if ( Scene.GetAllComponents<PrivateReplies>().Any( reader => reader.HasCoveredList ) )
			repliesHint = Caption( content );
		var footer = card.AddChild<Panel>();
		footer.AddClass( "report-footer" );
		footer.AddClass( "drn-footer" );
		if ( canReview ) reviewAction = ActionButton( footer, ReviewDisplayedReport, true );
		if ( canReadProgress ) progressAction = ActionButton( footer, ReadExistingReceipt, true );
		dismissAction = ActionButton( footer, DismissReport );
		RefreshText();
	}

	private static bool ExactAccount( string account ) => account is { Length: > 0 and <= 19 } &&
		account[0] != '0' && account.All( c => c is >= '0' and <= '9' ) && long.TryParse( account, out _ );

	private bool OtherAccount( string account ) =>
		ExactAccount( account ) && account != viewerAccount.ToString( CultureInfo.InvariantCulture );

	private static bool IsSubmissionReceipt( string text ) => TrySubmissionReceipt( text, out _, canonical: false );

	private static bool TrySubmissionReceipt( string text, out Guid receipt, bool canonical = true )
	{
		receipt = Guid.Empty;
		const string en = "Report received. ID ";
		const string fr = "Signalement reçu. ID ";
		if ( text == null ) return false;
		var prefix = text.StartsWith( en, StringComparison.Ordinal ) ? en : fr;
		if ( text.Length != prefix.Length + 32 || !text.StartsWith( prefix, StringComparison.Ordinal ) ||
			!Guid.TryParseExact( text[prefix.Length..], "N", out var id ) || id == Guid.Empty ||
			canonical && text != prefix + id.ToString( "N" ) ) return false;
		receipt = id;
		return true;
	}

	private void DismissReport()
	{
		if ( !ValidSession() ) return;
		Close();
	}

	private static string DismissText() => ReportText( "close", "Close   ·   Esc" );

	// The private refusal is untyped. Accept only the two complete host formats,
	// never a reference embedded in a staff review or player-authored text.
	private static bool PairRefusal( string text, out Guid receipt )
	{
		receipt = Guid.Empty;
		const string en = "You already have an open report for this player.";
		const string fr = "Vous avez déjà un signalement ouvert pour ce joueur.";
		if ( text == en || text == fr ) return true;
		if ( string.IsNullOrEmpty( text ) ) return false;
		var prefix = text.StartsWith( fr, StringComparison.Ordinal )
			? fr + " Référence existante : " : en + " Existing receipt: ";
		if ( text.Length != prefix.Length + 32 || !text.StartsWith( prefix, StringComparison.Ordinal ) ||
			!Guid.TryParseExact( text[prefix.Length..], "N", out var id ) || id == Guid.Empty ||
			text != prefix + id.ToString( "N" ) ) return false;
		receipt = id;
		return true;
	}

	// SendReportReview puts the typed case ID and numeric accounts before any user text.
	// Match only that header. Never look for identities in a reason or clarification.
	private CityOverlay.RecipientRow ReportedPlayerAtOpen( Panel card )
	{
		if ( message == null || Connection.Local is not { } local ) return null;
		var lines = message.Split( '\n', 4 );
		if ( lines.Length != 4 || lines[1] != $"ID {reportId:N}" ) return null;
		var french = lines[2].StartsWith( "De ", StringComparison.Ordinal );
		var prefix = french ? "De " : "From ";
		if ( !lines[2].StartsWith( prefix, StringComparison.Ordinal ) ||
			!lines[3].StartsWith( french ? "Motif : " : "Reason: ", StringComparison.Ordinal ) ) return null;
		var pair = lines[2][prefix.Length..].Split( french ? "  •  À propos de " : "  •  About ", StringSplitOptions.None );
		if ( pair.Length != 2 || !ExactAccount( pair[0] ) || !OtherAccount( pair[1] ) ) return null;
		// The host identifies only the viewer's own claim. Never resolve another staff name from the roster.
		var title = lines[0];
		if ( title.StartsWith( french ? "Signalement ouvert " : "Open report ", StringComparison.Ordinal ) )
		{
			if ( title.EndsWith( french ? " | Pris en charge par vous" : " | Claimed by you", StringComparison.Ordinal ) )
				claimedByViewerAtRead = true;
			else if ( title.EndsWith( french ? " | Déjà pris en charge" : " | Already claimed", StringComparison.Ordinal ) )
				claimedByViewerAtRead = false;
		}
		else if ( title.StartsWith( french ? "Mes signalements en cours " : "My claimed report ", StringComparison.Ordinal ) ||
			title.StartsWith( french ? "Mes signalements nécessitant encore de l’aide " : "My claims still needing help ", StringComparison.Ordinal ) )
			claimedByViewerAtRead = true;
		var roster = CityOverlay.CaptureRecipients( local );
		if ( OtherAccount( pair[0] ) )
		{
			reporterAtOpen = roster.FirstOrDefault( candidate => candidate.Number == pair[0] && candidate.Current );
			reporterNotice = Caption( card );
			reporterNotice.Style.Display = DisplayMode.None;
		}
		var player = roster.FirstOrDefault( candidate => candidate.Number == pair[1] );
		if ( player == null || !player.Current || string.IsNullOrWhiteSpace( player.Client.DisplayName ) ) return null;
		return CityOverlay.RecipientChoices( roster, new[] { player } ).Single();
	}

	// SendReportReview emits a single-line reason, then optional help status, then the request state.
	// Never infer state from the reason, the reply body or an aggregate count in the heading.
	private bool ClarificationPendingAtRead()
	{
		if ( reportId == Guid.Empty || message == null ) return false;
		var lines = message.Split( '\n', 7 );
		if ( lines.Length < 5 || lines[1] != $"ID {reportId:N}" ) return false;
		var french = lines[2].StartsWith( "De ", StringComparison.Ordinal );
		if ( !lines[2].StartsWith( french ? "De " : "From ", StringComparison.Ordinal ) ||
			!lines[3].StartsWith( french ? "Motif : " : "Reason: ", StringComparison.Ordinal ) ) return false;
		var noHelp = french ? "La personne ayant fait ce signalement ne demande plus d’aide." : "The reporter no longer needs help.";
		var index = lines[4] == noHelp ? 5 : 4;
		return lines.Length > index && lines[index] == (french ? "En attente d’une précision." : "Clarification pending.");
	}

	private void RefreshReporterNotice()
	{
		if ( reporterAtOpen != null || !reporterNotice.IsValid() || reportId == Guid.Empty || message == null ) return;
		reporterNotice.Text = DrnMenu.FrenchSelected()
			? "Session de l’auteur non vérifiée. Vérifiez le dossier et son attribution par ID avant tout suivi."
			: "Reporter session unverified. Check the case and assignment by ID before following up.";
		reporterNotice.Style.Display = DisplayMode.Flex;
	}

	private void RefreshReportedPlayerCaption()
	{
		if ( !reportedPlayerCaption.IsValid() || reportId == Guid.Empty || message == null ) return;
		// Losing the original roster match says nothing about case status or a replacement connection.
		if ( reportedPlayer != null && !reportedPlayer.Target.Current ) reportedPlayer = null;
		reportedPlayerCaption.Text = reportedPlayer != null
			? (DrnMenu.FrenchSelected() ? "Joueur signalé · Nom à l’ouverture" : "Reported player · Name when opened") + " · " + reportedPlayer.Label
			: DrnMenu.FrenchSelected()
				? "Joueur signalé non vérifié. Vous pouvez lire le signalement ci-dessous. Vérifiez son statut par ID avant d’agir."
				: "Reported player no longer verified. You can read the saved report below. Check its status by ID before acting.";
	}

	private void ClearReportedPlayer()
	{
		reporterAtOpen = null;
		if ( reporterNotice.IsValid() )
		{
			reporterNotice.Text = "";
			reporterNotice.Style.Display = DisplayMode.None;
		}
		reporterNotice = null;
		reportedPlayer = null;
		if ( !reportedPlayerCaption.IsValid() ) return;
		reportedPlayerCaption.Text = "";
		reportedPlayerCaption.Style.Display = DisplayMode.None;
	}

	private void RefreshReceiptAction()
	{
		// Only the receipt's progress check is tied to the overlay it covered. Staff details hand off to the Reports page.
		var action = progressAction;
		if ( reportId != Guid.Empty || !action.IsValid() ) return;
		var current = ReferenceEquals( CityOverlay.ActiveOverlay( Scene ), progressOwner );
		if ( progressHint.IsValid() )
		{
			if ( !current ) progressUntil = 0;
			var waiting = progressUntil > RealTime.NowDouble;
			var hint = !current ? manualProgressRoute : progressUntil == 0 ? progressRoute : waiting
				? (DrnMenu.FrenchSelected() ? "Ce reçu · En attente du statut privé" : "This receipt · Waiting for private status")
				: progressUnconfirmed;
			if ( progressHint.Text != hint ) progressHint.Text = hint;
		}
		var display = current ? DisplayMode.Flex : DisplayMode.None;
		if ( action.Style.Display != display ) action.Style.Display = display;
		if ( !current && (InputFocus.Next ?? InputFocus.Current) == action )
		{
			var returnToClose = InputFocus.Current == action && InputFocus.Next == null && dismissAction.IsValid() &&
				!Input.EscapePressed && !Input.Keyboard.Pressed( "TAB" ) && !Input.Keyboard.Pressed( "ENTER" ) && !Input.Pressed( "Chat" );
			action.Blur();
			if ( returnToClose && InputFocus.Next == null && !HasForeignFocus() ) dismissAction.Focus();
		}
	}

	private void ReadExistingReceipt()
	{
		if ( !ValidSession() || reportId != Guid.Empty || existingReceipt == Guid.Empty ||
			!progressAction.IsValid() || HasForeignFocus() || Input.EscapePressed ||
			!ReferenceEquals( CityOverlay.ActiveOverlay( Scene ), progressOwner ) ) return;
		// The private response has no request token. Never infer success from dispatch.
		progressUntil = RealTime.NowDouble + 10;
		GameManager.ReadOwnReportProgress( existingReceipt.ToString( "N" ), DrnMenu.FrenchSelected() );
	}

	private void ReviewDisplayedReport()
	{
		if ( !ValidSession() || reportId == Guid.Empty || HasForeignFocus() || Input.EscapePressed ) return;
		var id = reportId;
		Close();
		DrnReportsPage.OpenCase( id.ToString( "N" ) );
	}

	private static string AssignmentHeading( string text ) => text switch
	{
		"Report claimed." or "Vous avez pris en charge ce signalement." or
		"Already claimed by you." or "Vous prenez déjà en charge ce signalement." =>
			DrnMenu.FrenchSelected() ? "À votre charge lors de la réponse" : "Claimed by you",
		"Report already claimed." or "Signalement déjà pris en charge." =>
			DrnMenu.FrenchSelected() ? "Un autre membre du personnel traitait ce dossier" : "Assigned to another reviewer at last check",
		_ => null
	};

	// Only classify complete host statuses. Staff case bodies remain literal.
	private static bool IsClarificationRequest( string text )
	{
		const string en = "Could you add a clarification to your report? ID ";
		const string fr = "Pouvez-vous ajouter une précision à votre signalement ? ID ";
		if ( text == null ) return false;
		var prefix = text.StartsWith( en, StringComparison.Ordinal ) ? en : fr;
		return text.Length == prefix.Length + 32 && text.StartsWith( prefix, StringComparison.Ordinal ) &&
			Guid.TryParseExact( text[prefix.Length..], "N", out var id ) && id != Guid.Empty && text == prefix + id.ToString( "N" );
	}

	private static string ReportStage( string text )
	{
		if ( string.IsNullOrEmpty( text ) ) return null;
		if ( AssignmentHeading( text ) is { } assignment )
			return (DrnMenu.FrenchSelected() ? "Personnel · " : "Staff · ") + assignment;
		if ( PairRefusal( text, out var priorReceipt ) && priorReceipt != Guid.Empty )
			return DrnMenu.FrenchSelected()
				? "Reçu existant · Aucun nouveau signalement créé"
				: "Existing receipt · No new report filed";
		if ( IsClarificationRequest( text ) )
			return DrnMenu.FrenchSelected() ? "Précision demandée · Votre signalement existant" : "Clarification requested from you · Your existing report";
		if ( IsSubmissionReceipt( text ) )
			return ReportText( "receivedHeading", "Report received · Submission receipt" );
		if ( text is "Clarification requested." or "Précision demandée." )
			return DrnMenu.FrenchSelected() ? "Personnel · Demande enregistrée, sans réponse incluse" : "Staff · Request recorded, no reply included";
		if ( IsClarificationProgress( text ) )
			return DrnMenu.FrenchSelected() ? "Suivi lors de la vérification · Vérifiez le reçu concerné" : "Status at last check · Verify the report ID";
		if ( text is "Report already acknowledged." or "Réception du signalement déjà confirmée." )
			return DrnMenu.FrenchSelected() ? "Accusé de réception déjà enregistré" : "Previous acknowledgement on record";
		if ( text is "Review request declined and removed from your inbox." or "Demande déclinée et retirée de votre boîte." )
			return DrnMenu.FrenchSelected() ? "Deuxième avis · Invitation déclinée" : "Second review · Invitation declined";
		if ( text is "Acknowledged. The request remains in your inbox." or "Réception confirmée. La demande reste dans votre boîte." )
			return DrnMenu.FrenchSelected() ? "Deuxième avis · Réception confirmée" : "Second review · Invitation acknowledged";
		if ( text is "Request dismissed from your inbox only." or "Demande retirée de votre boîte de réception uniquement." )
			return DrnMenu.FrenchSelected() ? "Deuxième avis · Retrait de la boîte uniquement" : "Second review · Inbox dismissal only";
		if ( text is "Review request unavailable." or "Demande indisponible." )
			return DrnMenu.FrenchSelected() ? "Deuxième avis · Invitation indisponible" : "Second review · Invitation unavailable";
		if ( text is "Report acknowledged." or "Réception du signalement confirmée." ||
			IsAcknowledgedProgress( text ) )
			return ReportText( "ackHeading", "Acknowledged · Case still open" );
		if ( text is "No matching open report." or "Aucun signalement ouvert correspondant." )
			return DrnMenu.FrenchSelected() ? "Aucun dossier ouvert correspondant" : "No matching open case";
		if ( text is "Report resolved." or "Signalement résolu." )
			return DrnMenu.FrenchSelected() ? "Action du personnel · Dossier clos" : "Staff action · Case closed";
		if ( TryResolutionReceipt( text, out _, out var outcome ) )
		{
			if ( outcome is "No action" or "Sans suite" )
				return DrnMenu.FrenchSelected() ? "Signalement clos · Sans suite" : "Report closed · No action";
			return ReportText( "resolutionHeading", "Final decision · Report resolved" );
		}
		return null;
	}

	private static bool IsAcknowledgedProgress( string text ) =>
		MatchesProgress( text, "Your report has been acknowledged.", "La réception de votre signalement a été confirmée." );

	private static bool IsClarificationProgress( string text ) =>
		MatchesProgress( text, "A clarification has been requested for your report.", "Une précision est demandée pour votre signalement." );

	private static bool MatchesProgress( string text, string en, string fr )
	{
		if ( !text.StartsWith( en, StringComparison.Ordinal ) && !text.StartsWith( fr, StringComparison.Ordinal ) ) return false;
		var lines = text.Split( '\n' );
		if ( lines.Length > 3 ) return false;
		var french = lines[0] == fr;
		if ( !french && lines[0] != en ) return false;
		var next = 1;
		if ( lines.Length > 1 && lines[1] == (french ? "Vous avez indiqué ne plus avoir besoin d’aide." :
			"You indicated you no longer need help.") ) next++;
		if ( next == lines.Length ) return true;
		if ( next + 1 != lines.Length ) return false;
		return french
			? lines[next] is "Consultez la rubrique Inventaire du guide de la ville." or "Dans le guide de la ville, ouvrez Boutique puis le garage."
				or "Dans le guide de la ville, ouvrez Métiers puis Modifier l’apparence." or "Consultez la rubrique Métiers du guide de la ville."
			: lines[next] is "See Inventory in the city guide." or "In the city guide, go to Shop and choose Open garage."
				or "In the city guide, go to Jobs and choose Change appearance." or "See Jobs in the city guide.";
	}

	private static bool TryResolutionReceipt( string text, out Guid receipt, out string outcome )
	{
		receipt = Guid.Empty;
		outcome = null;
		if ( string.IsNullOrEmpty( text ) ) return false;
		const string en = "Your report has been resolved. ID ";
		const string fr = "Votre signalement a été résolu. ID ";
		var french = text.StartsWith( fr, StringComparison.Ordinal );
		var prefix = french ? fr : en;
		var end = prefix.Length + 32;
		if ( text.Length < end || !text.StartsWith( prefix, StringComparison.Ordinal ) ||
			!Guid.TryParseExact( text[prefix.Length..end], "N", out var id ) || id == Guid.Empty ||
			text[prefix.Length..end] != id.ToString( "N" ) ) return false;
		var suffix = text[end..];
		var known = french ? suffix is "" or " | Traité" or " | Doublon" or " | Sans suite"
			: suffix is "" or " | Handled" or " | Duplicate" or " | No action";
		if ( !known ) return false;
		receipt = id;
		if ( suffix.Length > 0 ) outcome = suffix[3..];
		return true;
	}

	private string shownReplyLanguage;

	// Key-free: replies are reopened with "Read replies", never a named key (Client UI bddce7a). Other languages keep their translation.
	private void RefreshReplyHint( bool force )
	{
		if ( !repliesHint.IsValid() ) return;
		if ( !force && language == shownReplyLanguage ) return;
		shownReplyLanguage = language;
		repliesHint.Text = language?.StartsWith( "en", StringComparison.OrdinalIgnoreCase ) == true
			? "After closing, choose “Read replies” to resume your filtered list before replies expire."
			: ReportText( "returnReplies", "After closing, choose “Read replies” to resume your filtered list before replies expire." );
	}

	private void RefreshText()
	{
		language = Game.Language?.SelectedCode;
		RefreshReplyHint( true );
		// A typed report body can contain the same words as a denial.
		heading.Text = (reportId == Guid.Empty ? message switch
		{
			"Audit access denied." or "Accès à l’audit refusé." => DrnMenu.FrenchSelected() ? "Accès aux totaux de l’audit refusé" : "Access denied to audit totals",
			"Report access denied." or "Accès aux signalements refusé." => DrnMenu.FrenchSelected() ? "Accès refusé pour cette action de modération" : "Access denied for this staff action",
			_ => ReportStage( message )
		} : null) ?? ReportText( "update", "Private report update" );
		// A claim receipt also carries a report ID. Only the matching host detail header introduces a reason.
		if ( reportId != Guid.Empty && message != null &&
			(message.Contains( $"\nID {reportId:N}\nFrom " ) || message.Contains( $"\nID {reportId:N}\nDe " )) )
			heading.Text = ClarificationPendingAtRead()
				? (DrnMenu.FrenchSelected() ? "Précision en attente lors de la consultation" : "Clarification pending at last check")
				: (DrnMenu.FrenchSelected() ? "Ouvert lors de la consultation · Motif du signalement" : "Open at last check · Reporter’s reason");
		if ( claimedByViewerAtRead is bool mine )
			heading.Text += mine
				? (DrnMenu.FrenchSelected() ? " · À votre charge lors de la consultation" : " · Claimed by you at last check")
				: (DrnMenu.FrenchSelected() ? " · Pris en charge par un autre membre lors de la consultation" : " · Claimed by another staff member at last check");
		RefreshReporterNotice();
		RefreshReportedPlayerCaption();
		if ( reportId != Guid.Empty ) heading.Text += $"\n{ReportText( "desk.id", DrnMenu.FrenchSelected() ? "ID du dossier du personnel" : "Staff case ID" )}\n{reportId:N}";
		var status = reportId != Guid.Empty ? message : StatusText( message );
		if ( reportId == Guid.Empty && resolutionHint.IsValid() && TryResolutionReceipt( message, out var receipt, out var outcome ) )
		{
			status = ReportText( "desk.receiptId", "My report ID" ) + "\n" + receipt.ToString( "N" );
			var category = outcome switch
			{
				"Handled" or "Traité" => ReportText( "desk.handled", "Handled" ),
				"Duplicate" or "Doublon" => ReportText( "desk.duplicate", "Duplicate" ),
				"No action" or "Sans suite" => ReportText( "desk.noAction", "No action" ),
				_ => null
			};
			status += "\n\n" + (category != null
				? $"{ReportText( "desk.outcome", "Outcome" )} · {category}"
				: (DrnMenu.FrenchSelected() ? "Ce reçu ne précise pas de catégorie." : "No category shown on this receipt."));
			var archive = ReportText( "desk.groupPersonal", "My reports" ) + " → " + ReportText( "desk.tabArchive", "Archive" );
			resolutionHint.Text = DrnMenu.FrenchSelected()
				? $"Copiez cet ID avant de fermer ou retrouvez-le dans {archive} s’il est encore conservé. Ce dossier reste clos. Pour un nouveau signalement indépendant, ouvrez Signalements → Signaler un joueur dans le guide."
				: $"Copy this ID before closing or find it in {archive} while retained. This case stays closed. For a separate report, open View reports → Report a player in the guide.";
		}
		if ( progressAction.IsValid() )
		{
			var route = PersonalReceiptRoute();
			manualProgressRoute = DrnMenu.FrenchSelected()
				? $"Suivi indisponible ici. Notez cet ID avant de fermer, puis saisissez-le dans {route}."
				: $"Progress unavailable here. Note this ID before closing, then enter it in {route}.";
			progressRoute = DrnMenu.FrenchSelected()
				? $"Seul l’ID affiché sera vérifié. Pour un autre reçu, ouvrez {route}."
				: $"Only the displayed ID will be checked. For another receipt, open {route}.";
			progressUnconfirmed = DrnMenu.FrenchSelected()
				? $"Statut non confirmé. Réessayez ici ou notez cet ID avant de fermer pour le saisir dans {route}."
				: $"Status unconfirmed. Check again here or note this ID before closing and enter it later in {route}.";
			progressAction.Text = DrnMenu.FrenchSelected() ? "Vérifier mon reçu de signalement" : "Check progress on my receipt";
		}
		RefreshReceiptAction();
		if ( reviewAction.IsValid() ) reviewAction.Text = ReportText( "review", "Review this report" );
		replyFocus = null;
		if ( body.Text != status ) body.Text = status;
		dismissAction.Text = DismissText();
	}

	// Match SessionReports.Plain before trimming. StaffText.Plain has stricter spacing rules.
	internal static bool ValidReportText( string text ) => CheckReason( text ) == ReasonIssue.None;

	private static ReasonIssue CheckReason( string text )
	{
		if ( text is null || text.Length == 0 ) return ReasonIssue.Blank;
		if ( text.Length > ReasonLimit ) return ReasonIssue.TooLong;
		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] is '<' or '>' ) return ReasonIssue.Markup;
			if ( char.GetUnicodeCategory( text, i ) is UnicodeCategory.Control or UnicodeCategory.Format
				or UnicodeCategory.Surrogate or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator )
				return ReasonIssue.NonPlain;
			if ( char.IsSurrogatePair( text, i ) ) i++;
		}
		return string.IsNullOrWhiteSpace( text ) ? ReasonIssue.Blank : ReasonIssue.None;
	}

	private static string PersonalReceiptRoute() =>
		$"{ReportText( "desk.groupPersonal", "My reports" )} → {ReportText( "desk.tabReceipt", "Receipt" )}";

	private static string ReportText( string suffix, string english )
	{
#if SANDBOX
		var key = "drn.report." + suffix;
		var phrase = Game.Language?.GetPhrase( key );
		if ( !string.IsNullOrWhiteSpace( phrase ) && phrase != key ) return phrase;
#endif
		return english;
	}

	private static string AcknowledgmentRecovery( string reply )
	{
		if ( reply is not ("Acknowledgment unavailable." or "Accusé de réception indisponible.") ) return null;
		var read = ReportText( "desk.readId", "Read by ID" );
		return DrnMenu.FrenchSelected()
			? $"Accusé de réception indisponible. Dans « {read} », vérifiez que le dossier d’origine est ouvert et toujours à votre charge avant de réessayer."
			: $"Acknowledgment unavailable. Use “{read}” to check that the original case is open and still assigned to you before trying again.";
	}

	// Only complete status replies are localized. Typed reports bypass this method.
	private static string StatusText( string reply )
	{
		const string receipt = "Report received. ID ";
		if ( reply == null ) return "";
		if ( AcknowledgmentRecovery( reply ) is { } recovery ) return recovery;
		if ( IsClarificationRequest( reply ) )
			return reply + (DrnMenu.FrenchSelected()
				? "\nDans Signalements, vérifiez cet ID. Votre précision reste un brouillon tant que vous ne choisissez pas de l’envoyer."
				: "\nIn View reports, check this ID before replying. Your clarification stays a draft until you choose to send it.");
		if ( PairRefusal( reply, out var existing ) && existing == Guid.Empty )
		{
			var open = ReportText( "desk.tabOpen", "Open" );
			var mine = ReportText( "desk.groupPersonal", "My reports" );
			return DrnMenu.FrenchSelected()
				? $"Vous avez déjà un signalement ouvert pour ce joueur. Aucun ID fourni. Si disponible, consultez {mine} → {open} et vérifiez le reçu avant de le choisir."
				: $"You already have an open report for this player. No ID was provided. If available, check {mine} → {open} and verify the receipt before selecting it.";
		}
		if ( reply.Length == receipt.Length + 32 && reply.StartsWith( receipt, StringComparison.Ordinal )
			&& Guid.TryParseExact( reply[receipt.Length..], "N", out _ ) )
			return ReportText( "received", "Report received. ID" ) + " " + reply[receipt.Length..];

		// Match the complete server receipt in either language, including canonical digits and punctuation.
		const string dismissed = "Requests dismissed from your inbox only: ";
		const string dismissedFrench = "Demandes retirées de votre boîte uniquement : ";
		var prefix = reply.StartsWith( dismissed, StringComparison.Ordinal ) ? dismissed :
			reply.StartsWith( dismissedFrench, StringComparison.Ordinal ) ? dismissedFrench : null;
		if ( prefix != null && reply.Length > prefix.Length + 1 &&
			int.TryParse( reply[prefix.Length..^1], out var removed ) && removed >= 0 && reply == $"{prefix}{removed}." )
			return ReportText( "staff.dismissedCount", "Invitations removed from your inbox only" ) + " · " + removed;

		if ( reply.StartsWith( "Wait ", StringComparison.Ordinal ) && reply.IndexOf( ' ', 5 ) is > 5 and var end
			&& int.TryParse( reply[5..end], out var seconds ) && seconds > 1 && reply == $"Wait {seconds} seconds between reports." )
			return ReportText( "wait", "Wait {0} seconds between reports." ).Replace( "{0}", seconds.ToString() );

		return reply switch
		{
			"Queue and answer alerts off." or "Alertes de file et de réponse désactivées." => ReportText( "staff.alertsOff", "Queue and answer alerts off." ),
			"You still need help. Your report remains open." or "Vous demandez toujours de l’aide. Le signalement reste ouvert." =>
				DrnMenu.FrenchSelected()
					? "La demande d’aide reste active et le signalement reste ouvert. Ce statut ne confirme pas une réponse du personnel."
					: "Help is still requested on this open report. This status does not confirm a staff response.",
			"You no longer need help. Your report remains open." or "Vous ne demandez plus d’aide. Le signalement reste ouvert." =>
				DrnMenu.FrenchSelected()
					? "Vous ne demandez plus d’aide. Le signalement reste ouvert."
					: "You are no longer requesting help. The report remains open.",
			"Guidance sent." or "Conseil envoyé." => ReportText( "desk.tipRecorded", "Guide tip recorded. Delivery is unconfirmed." ),
			"Report acknowledged." or "Réception du signalement confirmée." => DrnMenu.FrenchSelected()
				? "Accusé de réception enregistré. Cette action n’envoie pas de réponse à l’auteur."
				: "Acknowledgment recorded. This action sends no reply to the reporter.",
			"Report already acknowledged." or "Réception du signalement déjà confirmée." => DrnMenu.FrenchSelected()
				? "Accusé de réception déjà enregistré. Aucune nouvelle réponse envoyée."
				: "Already acknowledged. This action sent no new reply.",
			"Report claimed." => ReportText( "staff.claimed", "Report claimed." ),
			"Already claimed by you." => ReportText( "staff.mine", "Already claimed by you." ),
			"Report already claimed." => ReportText( "staff.taken", "Report already claimed." ),
			"No report claimed by you on that page." => ReportText( "staff.emptyPage", "No report claimed by you on that page." ),
			"Report not claimed." => ReportText( "staff.unclaimed", "Report not claimed." ),
			"Report claim released." => ReportText( "staff.released", "Report claim released." ),
			"No matching open report." or "Aucun signalement ouvert correspondant." => DrnMenu.FrenchSelected()
				? "La clôture du dossier n’est pas confirmée. Vérifiez l’ID."
				: "This does not confirm closure. Check the ID.",
			"Report status unavailable." or "Statut du signalement indisponible." => DrnMenu.FrenchSelected()
				? $"Statut indisponible. Vérifiez votre reçu dans {ReportText( "desk.groupPersonal", "My reports" )} → {ReportText( "desk.tabReceipt", "Receipt" )}."
				: $"Status unavailable. Check your receipt under {ReportText( "desk.groupPersonal", "My reports" )} → {ReportText( "desk.tabReceipt", "Receipt" )}.",
			"Audit access denied." or "Accès à l’audit refusé." => DrnMenu.FrenchSelected()
				? "Aucun nouveau total reçu. Les chiffres précédents peuvent avoir changé. Un administrateur peut vérifier vos droits d’audit."
				: "No new totals were returned. Earlier counts may be out of date. An administrator can check your audit access.",
			"Report access denied." or "Accès aux signalements refusé." => DrnMenu.FrenchSelected()
				? "Un administrateur peut vérifier vos droits. Pour signaler un joueur sans droits de modération, ouvrez le menu DarkRP → Signalements → Signaler un joueur."
				: "An administrator can check your permissions. Filing a report requires no staff permissions. Open the DarkRP menu → View reports → Report a player.",
			"Wait 1 second between reports." => ReportText( "second", "Wait 1 second between reports." ),
			"New reports are disabled." => ReportText( "disabled", "New reports are disabled." ),
			"Report limit reached. Try again later." => ReportText( "full", "Report limit reached. Try again later." ),
			InvalidReport => ReportText( "invalid", "Check the other player's active SteamID64 and enter 1–240 plain text characters." ),
			_ => reply
		};
	}

	private static Label Caption( Panel parent )
	{
		var caption = parent.AddChild<Label>();
		caption.Tokenize = false;
		caption.AddClass( "caption" );
		caption.AddClass( "drn-label" );
		return caption;
	}

	private static Button ActionButton( Panel parent, Action action, bool primary = false )
	{
		var button = parent.AddChild<Button>();
		button.AddClass( primary ? "report-primary" : "report-action" );
		button.AddClass( "drn-btn" );
		if ( primary ) button.AddClass( "primary" );
		button.AddEventListener( "onclick", () =>
		{
			if ( CityOverlay.LeavingFocus( button ) ) return;
			action();
		} );
		return button;
	}

	private void FollowReply()
	{
		if ( !body.IsValid() || !body.Parent.IsValid() ) return;
		var card = body.Parent;
		var focus = InputFocus.Next ?? InputFocus.Current;
		if ( !focus.IsValid() ) replyFocus = null;
		else if ( focus != replyFocus && focus.Box.Rect != default && focus.AncestorsAndSelf.Contains( card ) )
		{
			if ( body.Box.Rect != default ) card.ScrollIntoView( body.Box.Rect );
			card.ScrollIntoView( focus.Box.Rect );
			replyFocus = focus;
		}
		// Keep the typed ID and actions in view while reading a long report.
		Panel reader = reportId == Guid.Empty ? card : body;
		if ( Input.Keyboard.Pressed( "UPARROW" ) || Input.Keyboard.Pressed( "PGUP" ) )
			reader.ScrollTo( reader.ScrollOffset + new Vector2( 0, -72 ) );
		else if ( Input.Keyboard.Pressed( "DOWNARROW" ) || Input.Keyboard.Pressed( "PGDN" ) )
			reader.ScrollTo( reader.ScrollOffset + new Vector2( 0, 72 ) );
	}

	internal static bool IsOpen( Scene scene ) =>
		scene.GetAllComponents<ReportPanel>().Any( view => view.ValidSession() );

	private static bool SameRecipient( Scene scene, CityOverlay.Audience recipient, long account ) =>
		scene.IsValid() && !scene.IsDestroyed && ReferenceEquals( scene, Game.ActiveScene ) &&
		ReferenceEquals( recipient.Owner, GameManager.Current ) && recipient.IsCurrent &&
		recipient.Local.SteamId.Value == account;

	private static bool CanHandOff( Scene scene, CityOverlay.Audience recipient, long account, CityOverlay destination ) =>
		SameRecipient( scene, recipient, account ) && !IsOpen( scene ) &&
		ReferenceEquals( destination, CityOverlay.ActiveOverlay( scene ) );

	private bool ValidSession()
	{
		if ( closed || audience == null ) return false;
		if ( SameRecipient( Scene, audience, viewerAccount ) && RealTime.NowDouble < expires ) return true;

		// A queued click or focus check may observe a disconnect before the next scene stage.
		// Retire the data now and leave object destruction to Close outside scene enumeration.
		Release();
		return false;
	}

	private bool HasForeignFocus( bool dismissing = false ) =>
		Outside( InputFocus.Current, dismissing ) || Outside( InputFocus.Next, dismissing );

	private bool Outside( Panel focus, bool dismissing )
	{
		if ( focus == null ) return false;
		// Escape may dismiss a report covering a focused city overlay. Never submit through it.
		if ( dismissing && CityOverlay.OwnsOverlayFocus( Scene, focus ) )
			return false;
		for ( var item = focus; item != null; item = item.Parent )
			if ( item == Panel ) return false;
		return true;
	}

	// Live palette, contrast and reduced motion for the form's drn-* classes.
	private StyleSheet themePalette;

	void Component.ISceneStage.Start()
	{
		if ( Panel.IsValid() ) DrnThemeSheet.Bind( Panel, ref themePalette );
		if ( !ValidSession() ) { Close(); return; }
		RefreshReceiptAction();
		if ( reporterAtOpen != null && !reporterAtOpen.Current )
		{
			// A new session cannot establish the status or ownership of this saved case.
			reporterAtOpen = null;
			RefreshReporterNotice();
		}
		if ( reportedPlayer != null && !reportedPlayer.Target.Current )
		{
			reportedPlayer = null;
			RefreshReportedPlayerCaption();
		}
		if ( dismissAction.IsValid() && language != Game.Language?.SelectedCode ) RefreshText();
		RefreshReplyHint( false );
		if ( HasForeignFocus( Input.EscapePressed ) ) return;
		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			DismissReport();
		}
		else FollowReply();
		Input.Suppressed = true;
	}

	private void Release( bool restoreReceipts = false )
	{
		GameManager.StaffChoicesInvalidated -= RetireStaffReceipt;
		if ( audience != null ) DrnMenu.ResumeAfterCover( Scene, restoreReceipts ? Panel : null );
		audience = null;
		viewerAccount = 0;
		message = null;
		replyFocus = null;
		reportId = Guid.Empty;
		var focused = InputFocus.Next ?? InputFocus.Current;
		if ( focused != null && (focused == dismissAction || focused == reviewAction || focused == progressAction) ) focused.Blur();
		progressUntil = 0;
		if ( progressHint.IsValid() ) progressHint.Text = "";
		progressHint = null;
		progressRoute = progressUnconfirmed = manualProgressRoute = null;
		progressOwner = null;
		existingReceipt = Guid.Empty;
		progressAction = null;
		reviewAction = null;
		dismissAction = null;
		if ( resolutionHint.IsValid() ) resolutionHint.Text = "";
		if ( repliesHint.IsValid() ) repliesHint.Text = "";
		resolutionHint = repliesHint = null;
		claimedByViewerAtRead = null;
		ClearReportedPlayer();
		reportedPlayerCaption = null;
		if ( heading.IsValid() ) heading.Text = "";
		if ( body.IsValid() ) body.Text = "";
		heading = body = null;
	}

	protected override void OnDestroy()
	{
		closed = true;
		Release();
		base.OnDestroy();
	}

	private void Close( bool restoreReceipts = false )
	{
		if ( closed ) return;
		closed = true;
		Release( restoreReceipts );
		Panel?.DeleteChildren();
		GameObject.Destroy();
	}
}
#endif

