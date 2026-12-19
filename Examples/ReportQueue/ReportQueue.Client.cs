#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext.Api;
using Sandbox;
using Sandbox.UI;

namespace CityExamples;

/// <summary>Private report controls. The host checks permissions and sends private replies.</summary>
public sealed class ReportQueue : Panel
{
	private Panel owner;
	private Connection local;
	private Guid session;
	private long account;
	private bool french;
	private object controls;
	private Action refreshReview;
	private enum Directory { Unclaimed, Claimed, Reviews, Awaiting, Answered, Open, Pending, Closed, Withdrawn, Trail, Help, MyHelpClaims, History, Waiting, WaitingHelp, OwnHelp, OwnDetails, Count }
	private string historyFilter = "resolved";
	private readonly int[] pages = new int[(int)Directory.Count];
	private GameManager manager;
	private Scene scene;
	private bool attached;
	private Label feedback;
	private Label reporterStatus;
	private IDisposable reporterRead;
	private object reporterCheck;
	private string reporterLanguage;
	private Label resolutionStatus;
	private object resolutionCheck;
	private IDisposable resolutionRead;
	private string resolutionLanguage;
	private Label accessStatus;
	private ReportActions.StaffChoiceGuard accessGuard;
	private IDisposable accessRead;
	private Label queueStatus;
	private ReportActions.StaffChoiceGuard queueGuard;
	private IDisposable queueRead;
	private string queueLanguage;
	private Panel auditRows;
	private ReportActions.StaffChoiceGuard auditGuard;
	private IDisposable auditRead;
	private TextEntry reportId;
	private TextEntry receipt;
	private sealed record AnswerSelection( string Receipt );
	private AnswerSelection selectedAnswer;
	private ReportActions.PendingDetailGuard detailGuard;
	private object detailVersion;
	private TextEntry subject;
	private ReportPlayer pickedPlayer;
	private Action checkPlayer;
	private TextEntry clarification;
	private IDisposable authorRequest;
	private Action checkAuthorRequest;
	private object answerRevision = new();
	private TextEntry staffDraft;
	private Label draftFeedback;
	private ReportActions.StaffChoiceGuard limitsGuard;
	private IDisposable limitsRead;
	private string limitsLanguage;
	private (int Maximum, int Wait)? sendLimits;
	private Panel pending;
	private object pendingVersion;
	private ReportActions.StaffChoiceGuard bulkGuard;
	private IDisposable bulkRead;
	private string unknownResult;
	private double bulkStarted;
	private string bulkLanguage;
	private Guid lastOldestRequest;
	private Guid lastHelpRequest;

	private static bool French => Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;

	/// <summary>Call once on a private menu visit. Keep the returned instance until that visit ends.</summary>
	public static bool TryAttach( Panel parent, out ReportQueue menu )
	{
		menu = null;
		var openingScene = Game.ActiveScene;
		var openingManager = GameManager.Current;
		var openingLocal = Connection.Local;
		if ( !parent.IsValid() || parent.IsDeleting || parent.Children.OfType<ReportQueue>().Any( q => !q.IsDeleting )
			|| !Application.IsFocused || !LiveSession( openingScene, openingManager, openingLocal ) )
			return false;

		var view = parent.AddChild<ReportQueue>();
		try
		{
			view.owner = parent;
			view.scene = openingScene;
			view.manager = openingManager;
			view.local = openingLocal;
			view.session = openingLocal.Id;
			view.account = openingLocal.SteamId.Value;
			view.Build();
			if ( !view.Current() ) return false;
			view.attached = true;
			menu = view;
			return true;
		}
		finally
		{
			if ( menu is null ) view.Detach();
		}
	}

	private static bool LiveSession( Scene scene, GameManager manager, Connection local ) =>
		!Application.IsDedicatedServer && Networking.IsActive && !Networking.IsHost && !Game.IsOnMenu
		&& scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor && ReferenceEquals( Game.ActiveScene, scene )
		&& manager != null && ReferenceEquals( manager, GameManager.Current ) && manager.Scene == scene
		&& local is { IsActive: true } && ReferenceEquals( local, Connection.Local )
		&& ReferenceEquals( Connection.Find( local.Id ), local ) && Connection.All.Contains( local );

	private bool Current() => this.IsValid() && !IsDeleting && owner.IsValid() && !owner.IsDeleting
		&& ReferenceEquals( Parent, owner ) && LiveSession( scene, manager, local )
		&& session != Guid.Empty && local.Id == session && local.SteamId.Value == account
		&& Owns( reportId ) && Owns( receipt ) && Owns( subject ) && Owns( clarification ) && Owns( feedback )
		&& Owns( staffDraft ) && Owns( draftFeedback );

	private bool Owns( Panel child ) => child.IsValid() && !child.IsDeleting && ReferenceEquals( child.Parent, this );

	public override void Tick()
	{
		base.Tick();
		if ( !attached ) return;
		if ( !Current() ) { Detach(); return; }
		RetireInvalidDetails();
		if ( french != French ) RebuildLanguage();
		checkAuthorRequest?.Invoke();
		if ( reporterCheck != null && reporterLanguage != Game.Language?.SelectedCode ) ClearReporterOptions();
		if ( resolutionCheck != null && resolutionLanguage != Game.Language?.SelectedCode ) ClearResolutionPreference();
		if ( accessGuard is { IsCurrent: false } ) ClearAccess();
		if ( limitsGuard != null && (!limitsGuard.IsCurrent || limitsLanguage != Game.Language?.SelectedCode) ) ClearSendLimits();
		if ( queueGuard != null && (!queueGuard.IsCurrent || queueLanguage != Game.Language?.SelectedCode) ) ClearQueueSnapshot();
		if ( auditGuard is { IsCurrent: false } ) ClearAudit();
		CheckBulkReview();
		checkPlayer?.Invoke();
	}

	private void RebuildLanguage()
	{
		ClearSnapshots( keepAnswer: true );
		var drafts = (Case: reportId.Text, Receipt: receipt.Text, Answer: clarification.Text, Subject: subject.Text, Staff: staffDraft.Text);
		RetireBulkReview();
		attached = false;
		checkPlayer = null;
		pending = null;
		refreshReview = null;
		controls = null;
		DeleteChildren( true );
		if ( !this.IsValid() || IsDeleting ) return;
		Build( drafts.Case, drafts.Receipt, drafts.Answer, drafts.Subject, drafts.Staff );
		if ( !Current() ) { Detach(); return; }
		attached = true;
		RetireInvalidDetails();
	}

	public void Detach()
	{
		attached = false;
		ClearSnapshots();
		RetireBulkReview();
		if ( !this.IsValid() || IsDeleting ) return;
		Delete( true );
	}

	public override void Delete( bool immediate = false )
	{
		// Retire callbacks before an external close begins its outro or a replacement attaches.
		attached = false;
		ClearSnapshots();
		RetireBulkReview();
		lastOldestRequest = Guid.Empty;
		lastHelpRequest = Guid.Empty;
		checkPlayer = null;
		pickedPlayer = null;
		pending = null;
		if ( this.IsValid() && !IsDeleting )
		{
			foreach ( var field in new[] { reportId, receipt, clarification, subject, staffDraft } )
			{
				if ( !Owns( field ) ) continue;
				field.OnTextEdited = null;
				field.Text = "";
			}
		}
		base.Delete( immediate );
	}

	public override void OnDeleted()
	{
		attached = false;
		ClearSnapshots();
		RetireBulkReview();
		refreshReview = null;
		controls = null;
		owner = null;
		local = null;
		manager = null;
		scene = null;
		reportId = receipt = clarification = subject = staffDraft = null;
		draftFeedback = null;
		checkPlayer = null;
		pickedPlayer = null;
		pending = null;
		feedback = null;
		base.OnDeleted();
	}

	private void Build( string caseId = "", string ownId = "", string answer = "", string playerId = "", string draft = "" )
	{
		french = French;
		controls = new object();
		Style.Set( "flex-direction:column; gap:8px; padding:16px; overflow:scroll; background-color:#142333; color:white; pointer-events:all;" );
		AddChild<Label>().Text = "Staff review / Examen par la modération";
		Click( french ? "Vérifier mes droits de modération" : "Check my staff access", CheckAccess );
		accessStatus = AddChild<Label>();
		accessStatus.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		Click( french ? "Consulter mes droits dans F6" : "Read my access in F6", () => ReportActions.RequestMyStaffAccess( French ) );
		Click( french ? "Vérifier les alertes de la file de modération" : "Check queue alerts", () =>
		{
			var language = french;
			var visit = controls;
			ReportActions.RequestStaffQueueAlerts( language );
			if ( attached && ReferenceEquals( visit, controls ) && language == French && Current() )
				PrivateResult();
		} );
		AddPreferenceButtons( ReportActions.SetStaffQueueAlerts,
			french ? "Activer les alertes de la file de modération" : "Enable staff queue alerts",
			french ? "Désactiver les alertes de la file de modération" : "Disable staff queue alerts" );
		Click( french ? "Consulter les totaux de l’audit (F6)" : "Read audit totals (F6)",
			() => ReportActions.RequestStaffAudit( french ) );
		AddAuditHistory();
		AddDraftCounter( draft );
		Click( "Open staff composer / Rédiger un message au personnel", () =>
		{
			if ( !ReportActions.TryOpenStaffComposer() && Current() )
				feedback.Text = French ? "Ouverture indisponible. Vérifiez les menus ouverts."
					: "Composer unavailable. Check your open menus.";
		} );
		Click( "Message limits (F6) / Limites de messagerie (F6)", () => ReportActions.RequestStaffMessageStatus( French ) );
		Click( french ? "Consulter la file de signalements" : "Check report queue", CheckQueueSnapshot );
		queueStatus = AddChild<Label>();
		queueStatus.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		Click( french ? "Vérifier ma charge de travail (F6)" : "Check my workload (F6)",
			() => ReportActions.RequestMyClaimCapacity( french ) );
		Click( french ? "Consulter le prochain dossier à échéance" : "Review next expiring claim",
			() => ReportActions.RequestNextExpiringClaim( french ) );
		Click( "Oldest unclaimed / Plus ancien sans responsable", () => ReportActions.RequestOldestUnclaimed( French ) );
		Click( french ? "Consulter la plus ancienne demande d’aide sans responsable (F6)"
			: "Review oldest unclaimed still needing help (F6)", () => ReportActions.RequestOldestHelpReport( french ) );
		AddPages( Directory.Help, french ? "Demandes d’aide en cours" : "Still needs help", 342,
			ReportActions.TryRequestHelpQueue );
		AddPages( Directory.Unclaimed, "List unclaimed IDs / Lister les ID en attente de prise en charge", 342,
			ReportActions.TryRequestUnclaimedPage );
		AddPages( Directory.Claimed, "My claimed report / Signalement que je traite", 1024, ReportActions.TryRequestClaimedPage );
		AddBulkReview( french ? "Vérifier mes prises en charge à libérer" : "Review my claims for release", BulkKind.Claims );
		AddPages( Directory.MyHelpClaims, french ? "Mes dossiers nécessitant encore de l’aide (F6)"
			: "My claims still needing help (F6)", 1024, ReportActions.TryRequestMyHelpClaims );
		AddBulkReview( french ? "Vérifier uniquement les dossiers nécessitant encore de l’aide avant de les libérer"
			: "Review help claims for release", BulkKind.HelpClaims );
		AddChild<Label>().Text = french
			? "Pour relire un dossier, saisissez son ID complet dans le champ de modération et choisissez « Consulter par ID »."
			: "To revisit a case, enter its full ID in the staff field and choose Review by ID.";
		AddPages( Directory.Reviews, french ? "Mes demandes de deuxième avis reçues" : "My second review inbox", 342,
			ReportActions.TryRequestMyReviewRequests );
		var inbox = NewSection();
		Click( french ? "Choisir une demande reçue à marquer comme vue" : "Choose an inbox request to mark as seen",
			() => ChooseInboxResponse( inbox, decline: false ) );
		Click( french ? "Aide impossible · Choisir une demande à refuser" : "Unable to help · Choose an inbox request to decline",
			() => ChooseInboxResponse( inbox, decline: true ) );
		AddBulkReview( french ? "Vérifier les invitations à retirer sans prévenir" : "Review invitations to dismiss silently", BulkKind.Inbox );
		AddBulkReview( french ? "Vérifier mes demandes envoyées à annuler" : "Review outgoing requests to cancel", BulkKind.Outgoing );
		Panel pauseStatus = null;
		Click( french ? "Vérifier ma disponibilité pour les deuxièmes avis" : "Check my second-review availability",
			() => CheckReviewPause( pauseStatus ) );
		pauseStatus = NewSection();
		Click( french ? "Suspendre les nouvelles demandes de deuxième avis pendant 5 minutes"
			: "Pause new second-review requests for 5 minutes",
			() => StaffNotifications( ReportActions.PauseReviewRequestsForFiveMinutes ) );
		AddPreferenceButtons( ReportActions.SetReviewAvailability,
			french ? "Reprendre les nouvelles demandes maintenant" : "Resume new review requests now",
			french ? "Suspendre les nouvelles demandes sans limite de temps" : "Pause new review requests indefinitely" );
		AddPages( Directory.Awaiting, french ? "En attente de réponse" : "Awaiting reply", 342,
			ReportActions.TryRequestAwaitingClaims );
		AddBulkReview( french ? "Vérifier les dossiers en attente de réponse à libérer"
			: "Review claims awaiting a reply for release", BulkKind.AwaitingClaims );
		AddPages( Directory.Answered, "My answered claims / Réponses à mes demandes de précision", 342,
			ReportActions.TryRequestAnsweredClaims );
		AddBulkReview( french ? "Vérifier les dossiers à libérer après réponse"
			: "Review answered claims for release", BulkKind.AnsweredClaims );
		AddPreferenceButtons( ReportActions.SetClaimAnswerAlerts,
			french ? "Activer les alertes de réponse" : "Enable answer alerts",
			french ? "Désactiver les alertes de réponse" : "Disable answer alerts" );
		Click( french ? "Vérifier mes notifications de modération (F6)" : "Check my staff notifications (F6)",
			() => StaffNotifications( ReportActions.RequestStaffNotificationStatus ) );
		Click( french ? "Recevoir en français les alertes de file et de réponse déjà actives"
			: "Use English for active queue and answer alerts",
			() => StaffNotifications( ReportActions.SetStaffAlertLanguage ) );
		Click( french ? "Désactiver les alertes de file et de réponse" : "Stop queue and answer alerts",
			() => StaffNotifications( ReportActions.StopStaffAlerts ) );
		Click( french ? "Suspendre les alertes de file et de réponse et les nouvelles demandes de deuxième avis"
			: "Pause queue and answer alerts and new second-review invitations",
			() => StaffNotifications( ReportActions.PauseStaffNotifications ) );

		void StaffNotifications( Action<bool> change )
		{
			var visit = controls;
			var language = french;
			change( language );
			if ( attached && ReferenceEquals( visit, controls ) && language == French && Current() )
				PrivateResult();
		}
		AddChild<Label>().Text = "Enter the full ID from F6 / Saisissez l’ID complet affiché dans F6";
		reportId = Field( "Report ID / ID du signalement" );
		reportId.Text = caseId;
		AddCaseControls();

		AddChild<Label>().Text = "My own report / Mon signalement";
		Click( french ? "Vérifier les options de signalement" : "Check reporter options", CheckReporterOptions );
		reporterStatus = AddChild<Label>();
		reporterStatus.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		Click( french ? "Bilan de mes signalements ouverts (F6)" : "My open report totals (F6)",
			() => ReportActions.RequestOwnSummary( french ) );
		Click( french ? "Mes limites de signalement (F6)" : "My report submission limits (F6)",
			() => ReportActions.RequestOwnCapacity( french ) );
		AddPlayerLookup( playerId );
		Click( french ? "Vérifier mes alertes de clôture" : "Check my closure alerts", CheckResolutionPreference );
		resolutionStatus = AddChild<Label>();
		resolutionStatus.Style.Set( "white-space:normal; flex-shrink:0;" );
		AddPreferenceButtons( (enabled, language) =>
			{
				ClearResolutionPreference();
				ReportActions.SetReportResolutionAlerts( enabled, language );
			},
			french ? "Activer les alertes de clôture pour cette session" : "Enable closure alerts for this session",
			french ? "Désactiver les alertes de clôture" : "Disable closure alerts" );
		Click( "Latest open receipt / Dernier reçu en cours", () => ReportActions.RequestLatestOwnReport( French ) );
		AddPages( Directory.Open, "Find my open receipts / Retrouver mes reçus en cours", int.MaxValue / 3,
			ReportActions.TryRequestOwnOpenReports );
		AddPages( Directory.Pending, "My pending clarification requests / Mes demandes de précision en attente", int.MaxValue / 3,
			ReportActions.TryRequestPendingReportDetails );
		AddChild<Label>().Text = "My resolved reports / Mes signalements résolus";
		AddPages( Directory.Closed, "Find my retained receipts / Retrouver mes reçus conservés", 22,
			ReportActions.TryRequestOwnClosedReports );
		AddChild<Label>().Text = "My withdrawn reports / Mes signalements retirés";
		AddPages( Directory.Withdrawn, "Find my withdrawal receipts / Retrouver mes reçus de retrait", 22,
			ReportActions.TryRequestOwnWithdrawnReports );
		AddChild<Label>().Text = "Receipt lookup / Recherche par reçu";
		receipt = Field( "My receipt / Mon reçu" );
		receipt.Text = ownId;
		AddReceiptPicker( Directory.OwnHelp, french ? "Mes signalements encore en attente d’aide" : "My open reports still needing help",
			ReportActions.TryRequestOwnHelpChoices );
		AddReceiptPicker( Directory.OwnDetails, french ? "Choisir une demande de précision en attente" : "Pick a request awaiting my clarification",
			ReportActions.TryRequestPendingDetailChoices );
		Click( "Check my progress / Vérifier le suivi", () =>
		{
			if ( !ReportActions.TryRequestOwnProgress( receipt.Text, French ) ) InvalidId();
		} );
		AddGuidanceRead();
		AddAuthorControls( answer );
		feedback = AddChild<Label>();
		feedback.Tokenize = false;
	}

	private void RetireInvalidDetails()
	{
		if ( detailGuard is not { IsCurrent: false } ) return;
		detailGuard = null;
		if ( detailVersion != null && ReferenceEquals( detailVersion, pendingVersion ) ) CancelPending();
		var picked = selectedAnswer;
		selectedAnswer = null;
		if ( picked != null && Owns( receipt ) && receipt.Text == picked.Receipt ) receipt.Text = "";
	}

	private void ClearSnapshots( bool keepAnswer = false )
	{
		RetireAuthorRequest();
		ClearSendLimits();
		detailVersion = null;
		if ( !keepAnswer || selectedAnswer == null )
		{
			detailGuard?.Dispose();
			detailGuard = null;
			selectedAnswer = null;
		}
		ClearQueueSnapshot();
		ClearResolutionPreference();
		ClearReporterOptions();
		ClearAudit();
		ClearAccess();
	}

	private void AddDraftCounter( string draft )
	{
		var visit = controls;
		staffDraft = Field( french ? "Brouillon local uniquement" : "Local draft only" );
		staffDraft.MaxLength = 1024;
		staffDraft.Text = draft;
		draftFeedback = AddChild<Label>();
		draftFeedback.Style.Set( "white-space:pre-wrap; flex-shrink:0;" );
		ShowDraftLength();
		staffDraft.OnTextEdited = _ =>
		{
			if ( attached && ReferenceEquals( visit, controls ) && Current() ) ShowDraftLength();
		};
		Click( french ? "Vérifier les limites sans envoyer le brouillon" : "Check limits without sending draft", CheckSendLimits );
	}

	private void ShowDraftLength()
	{
		var length = staffDraft.Text?.Length ?? 0;
		var local = french ? "Brouillon local • Aucun envoi" : "Local draft • Nothing sent";
		if ( sendLimits is not { } limits || limitsGuard?.IsCurrent != true || limitsLanguage != Game.Language?.SelectedCode )
		{
			draftFeedback.Text = $"{local} • {length} UTF-16";
			if ( limitsGuard?.IsCurrent == true && limitsLanguage == Game.Language?.SelectedCode )
				draftFeedback.Text += french ? " • Limites demandées. Réessai possible." : " • Limits requested. You can retry.";
			return;
		}
		var excess = length - limits.Maximum;
		var over = excess > 0 ? (french ? $" • {excess} en trop" : $" • {excess} over limit") : "";
		var wait = limits.Wait == -1 ? (french ? "indisponible" : "unavailable") : $"{limits.Wait} ms";
		draftFeedback.Text = $"{local} • {length}/{limits.Maximum} UTF-16{over}\n" + (french
			? $"Délai lors de la vérification • {wait}. Le serveur vérifie chaque envoi."
			: $"Wait at last check • {wait}. The server checks each send.");
	}

	private void ClearSendLimits()
	{
		limitsGuard?.Dispose();
		limitsGuard = null;
		limitsRead?.Dispose();
		limitsRead = null;
		limitsLanguage = null;
		sendLimits = null;
		if ( attached && Current() ) ShowDraftLength();
	}

	private void CheckSendLimits()
	{
		ClearSendLimits();
		var visit = controls;
		var language = french;
		var guard = limitsGuard = new ReportActions.StaffChoiceGuard();
		limitsLanguage = Game.Language?.SelectedCode;
		bool Active() => attached && ReferenceEquals( controls, visit ) && ReferenceEquals( limitsGuard, guard )
			&& guard.IsCurrent && language == French && limitsLanguage == Game.Language?.SelectedCode && Current();
		ShowDraftLength();
		var sent = ReportActions.TryRequestStaffSendLimits( language, (maximum, wait) =>
		{
			if ( !Active() ) return;
			sendLimits = (maximum, wait);
			ShowDraftLength();
		}, out var read );
		if ( !Active() ) { read?.Dispose(); return; }
		limitsRead = read;
		if ( sent ) return;
		ClearSendLimits();
		feedback.Text = language ? "Limites indisponibles." : "Limits unavailable.";
	}

	private void ClearQueueSnapshot()
	{
		queueGuard?.Dispose();
		queueGuard = null;
		queueRead?.Dispose();
		queueRead = null;
		queueLanguage = null;
		if ( Owns( queueStatus ) ) queueStatus.Text = "";
	}

	private void CheckQueueSnapshot()
	{
		ClearQueueSnapshot();
		if ( !Owns( queueStatus ) ) return;
		var guard = queueGuard = new ReportActions.StaffChoiceGuard();
		var visit = controls;
		var language = french;
		queueLanguage = Game.Language?.SelectedCode;
		bool Active() => attached && ReferenceEquals( visit, controls ) && ReferenceEquals( guard, queueGuard )
			&& guard.IsCurrent && language == French && queueLanguage == Game.Language?.SelectedCode
			&& Current() && Owns( queueStatus );
		queueStatus.Text = language ? "Lecture demandée. Vous pouvez réessayer." : "Queue requested. You can retry.";
		var sent = ReportActions.TryRequestQueueSnapshot( language, (open, unclaimed, unclaimedHelp, oldestSeconds) =>
		{
			if ( !Active() ) return;
			var age = oldestSeconds == -1 ? (language ? "indisponible" : "unavailable") : $"{oldestSeconds} s";
			queueStatus.Text = language
				? $"Dernière vérification • {open} ouverts • {unclaimed} sans responsable, dont {unclaimedHelp} nécessitant encore de l’aide\nÂge du plus ancien signalement ouvert • {age}"
				: $"Last check • {open} open • {unclaimed} unclaimed, including {unclaimedHelp} still needing help\nOldest open report • {age}";
		}, out var request );
		if ( !Active() ) { request?.Dispose(); return; }
		queueRead = request;
		if ( sent ) return;
		ClearQueueSnapshot();
		feedback.Text = language ? "File indisponible." : "Queue unavailable.";
	}

	private void ClearResolutionPreference()
	{
		resolutionCheck = null;
		resolutionLanguage = null;
		resolutionRead?.Dispose();
		resolutionRead = null;
		if ( Owns( resolutionStatus ) ) resolutionStatus.Text = "";
	}

	private void CheckResolutionPreference()
	{
		ClearResolutionPreference();
		if ( !Owns( resolutionStatus ) ) return;
		var visit = controls;
		var check = resolutionCheck = new object();
		var language = french;
		resolutionLanguage = Game.Language?.SelectedCode;
		bool Active() => attached && ReferenceEquals( visit, controls ) && ReferenceEquals( check, resolutionCheck )
			&& language == French && resolutionLanguage == Game.Language?.SelectedCode && Current() && Owns( resolutionStatus );
		resolutionStatus.Text = language ? "Vérification demandée. Vous pouvez réessayer." : "Status requested. You can retry.";
		var sent = ReportActions.TryRequestResolutionPreference( enabled =>
		{
			if ( !Active() ) return;
			resolutionStatus.Text = language
				? $"Dernière vérification • Alertes de clôture {(enabled ? "activées" : "désactivées")} pour cette session. Le serveur vérifie chaque dossier."
				: $"Last check • Closure alerts {(enabled ? "on" : "off")} for this session. The server checks each report.";
		}, out var request );
		if ( !Active() ) { request?.Dispose(); return; }
		resolutionRead = request;
		if ( sent ) return;
		ClearResolutionPreference();
		feedback.Text = language ? "État des alertes indisponible." : "Alert status unavailable.";
	}

	private void ClearReporterOptions()
	{
		reporterCheck = null;
		reporterLanguage = null;
		reporterRead?.Dispose();
		reporterRead = null;
		if ( Owns( reporterStatus ) ) reporterStatus.Text = "";
	}

	private void CheckReporterOptions()
	{
		ClearReporterOptions();
		if ( !Owns( reporterStatus ) ) return;
		var visit = controls;
		var check = reporterCheck = new object();
		var language = french;
		reporterLanguage = Game.Language?.SelectedCode;
		bool Active() => attached && ReferenceEquals( visit, controls ) && ReferenceEquals( check, reporterCheck )
			&& language == French && reporterLanguage == Game.Language?.SelectedCode && Current() && Owns( reporterStatus );
		reporterStatus.Text = language ? "Vérification demandée. Vous pouvez réessayer." : "Options requested. You can retry.";
		var sent = ReportActions.TryRequestReporterOptions( (enabled, lookup, help, clarify, withdraw) =>
		{
			if ( !Active() ) return;
			string Flag( bool value ) => language ? (value ? "oui" : "non") : (value ? "yes" : "no");
			reporterStatus.Text = language
				? $"Dernière vérification • Nouveaux signalements {Flag( enabled )} • Consulter mes signalements {Flag( lookup )}\nMise à jour du besoin d’aide {Flag( help )} • Précisions {Flag( clarify )} • Retrait {Flag( withdraw )}\nLe serveur vérifie chaque dossier séparément."
				: $"Last check • New reports {Flag( enabled )} • Look up my reports {Flag( lookup )}\nUpdate help needs {Flag( help )} • Clarifications {Flag( clarify )} • Withdrawal {Flag( withdraw )}\nThe server checks each report separately.";
		}, out var request );
		if ( !Active() ) { request?.Dispose(); return; }
		reporterRead = request;
		if ( sent ) return;
		ClearReporterOptions();
		feedback.Text = language ? "Options indisponibles." : "Options unavailable.";
	}

	private void ClearAudit()
	{
		auditGuard?.Dispose();
		auditGuard = null;
		auditRead?.Dispose();
		auditRead = null;
		if ( Owns( auditRows ) ) auditRows.DeleteChildren( true );
	}

	private void AddAuditHistory()
	{
		var auditControls = NewSection();
		auditRows = NewSection();
		var filters = NewSection();
		var pageControls = NewSection();
		object revision = null;
		var language = french;
		var visit = controls;
		var labels = new[]
		{
			("claimed", language ? "Prises en charge" : "Claims"),
			("released", language ? "Libérations" : "Releases"),
			("withdrawn", language ? "Retraits" : "Withdrawals"),
			("resolved", language ? "Toutes les clôtures" : "All resolutions"),
			("handled", language ? "Traité" : "Handled"),
			("duplicate", language ? "Doublon" : "Duplicate"),
			("no_action", language ? "Sans suite" : "No action"),
			("unspecified", language ? "Résultat non précisé" : "Unspecified outcome")
		};
		Click( auditControls, language ? "Afficher les totaux conservés ici" : "Show retained totals here", () => CheckTotals( false ) );
		Click( auditControls, language ? "Afficher les résultats des clôtures" : "Show resolution outcomes", () => CheckTotals( true ) );

		void SelectFilter( string key )
		{
			historyFilter = key;
			pages[(int)Directory.History] = 1;
			Render();
		}

		void CheckTotals( bool outcomesOnly )
		{
			ClearAudit();
			if ( !Owns( auditRows ) ) return;
			var guard = auditGuard = new ReportActions.StaffChoiceGuard();
			bool Active() => attached && ReferenceEquals( visit, controls ) && ReferenceEquals( guard, auditGuard )
				&& guard.IsCurrent && language == French && Current() && Owns( auditRows ) && Owns( pageControls );
			var hint = auditRows.AddChild<Label>();
			hint.Style.Set( "white-space:normal; flex-shrink:0;" );
			hint.Text = language ? "Lecture demandée. Vous pouvez réessayer." : "Totals requested. You can retry.";
			void Count( string key, string title, int value )
			{
				Click( auditRows, $"{title} • {value}", () =>
				{
					if ( Active() ) SelectFilter( key );
				} );
			}
			void ShowOutcomes( int handled, int duplicate, int noAction, int unspecified )
			{
				if ( !Active() || !hint.IsValid() || hint.IsDeleting ) return;
				hint.Text = language ? "Clôtures parmi les 64 dernières actions conservées. Les retraits sont exclus."
					: "Resolutions among the last 64 retained actions. Withdrawals are excluded.";
				Count( "handled", language ? "Traité" : "Handled", handled );
				Count( "duplicate", language ? "Doublon" : "Duplicate", duplicate );
				Count( "no_action", language ? "Sans suite" : "No action", noAction );
				Count( "unspecified", language ? "Anciennes clôtures sans résultat précisé" : "Legacy resolutions without a recorded outcome", unspecified );
			}
			void ShowTotals( int claims, int releases, int resolutions, int withdrawn )
			{
				if ( !Active() || !hint.IsValid() || hint.IsDeleting ) return;
				hint.Text = language ? "Cette scène • 64 actions au maximum. Choisissez un filtre, puis lisez la page."
					: "This scene • Up to 64 retained actions. Select a filter, then read the page.";
				Count( "claimed", language ? "Prises en charge" : "Claims", claims );
				Count( "released", language ? "Libérations" : "Releases", releases );
				Count( "resolved", language ? "Clôtures" : "Resolutions", resolutions );
				Count( "withdrawn", language ? "Retraits" : "Withdrawals", withdrawn );
			}
			IDisposable request;
			var sent = outcomesOnly
				? ReportActions.TryRequestResolutionCounts( ShowOutcomes, out request )
				: ReportActions.TryRequestStaffAuditCounts( ShowTotals, out request );
			if ( !Active() ) { request?.Dispose(); return; }
			auditRead = request;
			if ( sent ) return;
			ClearAudit();
			feedback.Text = language ? "Totaux indisponibles." : "Totals unavailable.";
		}

		void Render()
		{
			var version = revision = new object();
			filters.DeleteChildren( true );
			var selected = historyFilter;
			foreach ( var (key, label) in labels )
			{
				Click( filters, (key == selected ? "✓ " : "") + label, () =>
				{
					if ( !ReferenceEquals( revision, version ) || selected != historyFilter || !Owns( pageControls ) ) return;
					SelectFilter( key );
				}, key == selected );
			}
			BindPages( Directory.History, pageControls, language ? "Lire l’historique filtré (F6)"
				: "Read filtered history (F6)", 16, (page, locale) =>
				ReferenceEquals( visit, controls ) && ReferenceEquals( revision, version ) && selected == historyFilter && language == locale
				&& ReportActions.TryRequestFilteredHistoryPage( page, selected, locale ) );
		}
		Render();
	}

	private void AddPreferenceButtons( Action<bool, bool> request, string enable, string disable )
	{
		var language = french;
		var token = controls;
		bool SameVisit() => attached && ReferenceEquals( controls, token ) && language == French && Current();
		void Send( bool enabled )
		{
			if ( !SameVisit() || pending != null ) return;
			request( enabled, language );
			if ( SameVisit() ) PrivateResult();
		}

		Click( enable, () => Send( true ) );
		Click( disable, () => Send( false ) );
	}

	private delegate bool ReceiptLookup( int page, bool french, Action<IReadOnlyList<string>> receive, out IDisposable request );
	private delegate bool ClaimAction( string id, bool french, Action<bool> receive, out IDisposable request );

	private void AddReceiptPicker( Directory directory, string label, ReceiptLookup lookup )
	{
		var navigation = NewSection();
		var rows = NewSection();
		var visit = controls;
		BindPages( directory, navigation, label, int.MaxValue / 3, (page, language) =>
		{
			if ( !Owns( rows ) ) return false;
			var draft = receipt.Text;
			var locale = Game.Language?.SelectedCode;
			var version = pendingVersion = new object();
			pending = rows;
			var guard = detailGuard ??= new ReportActions.PendingDetailGuard();
			detailVersion = version;
			bool SamePage() => attached && ReferenceEquals( controls, visit ) && Current() && Owns( rows )
				&& language == French && locale == Game.Language?.SelectedCode && guard.IsCurrent
				&& receipt.Text == draft && pages[(int)directory] == page;
			bool Active() => SamePage() && ReferenceEquals( pending, rows ) && ReferenceEquals( pendingVersion, version );
			var message = rows.AddChild<Label>();
			message.Text = language ? "Lecture des reçus…" : "Reading receipts…";
			Click( rows, language ? "Annuler" : "Cancel", CancelPending, confirmation: true );
			var sent = lookup( page, language, ids =>
			{
				if ( !Active() ) return;
				if ( ids.Count == 0 )
				{
					message.Text = language ? "Aucun reçu sur cette page." : "No receipts on this page.";
					return;
				}
				message.Text = directory == Directory.OwnDetails
					? (language ? "Choisissez un reçu, vérifiez le suivi, puis relisez votre précision avant de l’envoyer."
						: "Pick a receipt, check progress, then review your clarification before sending.")
					: (language ? "Choisissez un reçu, puis cliquez sur « Vérifier le suivi »."
						: "Pick a receipt, then click Check my progress.");
				foreach ( var id in ids )
				{
					Click( rows, (language ? "Choisir · " : "Select · ") + id, () =>
					{
						if ( !SamePage() || !ValidId( id ) ) return;
						RetireAuthorRequest();
						selectedAnswer = null;
						receipt.Text = id;
						if ( guard is { IsCurrent: true } && attached && ReferenceEquals( controls, visit )
							&& Current() && receipt.Text == id ) selectedAnswer = new AnswerSelection( id );
					}, confirmation: true );
				}
			}, out var read );
			if ( !Active() ) { read?.Dispose(); return false; }
			// Use the pending panel's disposal path without attaching a staff access guard.
			bulkRead = read;
			if ( !sent )
			{
				CancelPending();
				if ( SamePage() ) feedback.Text = language ? "Reçus indisponibles." : "Receipts unavailable.";
			}
			return sent;
		}, inline: true );
	}

	private void AddGuidanceRead()
	{
		var section = NewSection();
		Click( french ? "Lire le conseil associé à mon reçu" : "Read guidance for my receipt", () =>
		{
			if ( !Owns( section ) ) return;
			var id = receipt.Text;
			if ( !ValidId( id ) ) { InvalidId(); return; }
			var visit = controls;
			var language = french;
			var locale = Game.Language?.SelectedCode;
			var version = pendingVersion = new object();
			pending = section;
			var guard = detailGuard ??= new ReportActions.PendingDetailGuard();
			detailVersion = version;
			var message = section.AddChild<Label>();
			message.Style.Set( "white-space:normal; flex-shrink:0;" );
			message.Text = language ? "Lecture du conseil…" : "Checking saved guidance…";
			Click( section, language ? "Fermer" : "Close", CancelPending, confirmation: true );
			bool Active() => attached && Current() && guard.IsCurrent && ReferenceEquals( visit, controls ) && receipt.Text == id
				&& ReferenceEquals( pending, section ) && ReferenceEquals( version, pendingVersion )
				&& language == French && locale == Game.Language?.SelectedCode && Owns( section )
				&& message.IsValid() && !message.IsDeleting && ReferenceEquals( message.Parent, section );
			var unavailable = language ? "Conseil indisponible." : "Guidance unavailable.";
			var sent = ReportActions.TryRequestOwnGuidance( id, topic =>
			{
				if ( !Active() ) return;
				message.Text = topic switch
				{
					"inventory" => language ? "Guide de la ville › Inventaire" : "City guide › Inventory",
					"garage" => language ? "Guide de la ville › Boutique › Garage" : "City guide › Shop › Garage",
					"appearance" => language ? "Guide de la ville › Métiers › Modifier l’apparence" : "City guide › Jobs › Change appearance",
					"jobs" => language ? "Guide de la ville › Métiers" : "City guide › Jobs",
					_ => unavailable
				};
			}, out var read );
			if ( !Active() ) { read?.Dispose(); return; }
			bulkRead = read;
			if ( !sent ) message.Text = unavailable;
		} );
	}

	private void RetireAuthorRequest()
	{
		checkAuthorRequest = null;
		authorRequest?.Dispose();
		authorRequest = null;
	}

	private enum AuthorAction { Withdraw, Clarify, NeedHelp, EndHelp }

	// Only one confirmed change can own the receipt while awaiting a reply.
	private void SubmitAuthorReview( string id, AnswerSelection selection, AuthorAction action, string text = null )
	{
		if ( checkAuthorRequest != null ) return;
		var withdraw = action == AuthorAction.Withdraw;
		var help = action is AuthorAction.NeedHelp or AuthorAction.EndHelp;
		var visit = controls;
		var edit = answerRevision;
		var language = french;
		var locale = Game.Language?.SelectedCode;
		var started = RealTime.NowDouble;
		bool Waiting()
		{
			if ( checkAuthorRequest != Check ) return false;
			if ( !attached || !ReferenceEquals( controls, visit ) || !Current() || language != French
				|| locale != Game.Language?.SelectedCode || receipt.Text != id || !ReferenceEquals( selection, selectedAnswer )
				|| (selection != null && detailGuard?.IsCurrent != true) )
			{
				RetireAuthorRequest();
				return false;
			}
			var now = RealTime.NowDouble;
			if ( now >= started && now < started + 10 ) return true;
			RetireAuthorRequest();
			feedback.Text = language ? "Délai dépassé. Vérifiez le suivi avant tout nouvel envoi."
				: "Timed out. Check progress before sending again.";
			return false;
		}
		void Check() => Waiting();
		void Receive( bool accepted )
		{
			if ( !Waiting() ) return;
			RetireAuthorRequest();
			if ( help )
			{
				if ( !accepted )
					feedback.Text = language ? "Modification refusée. Reçu conservé. Vérifiez le suivi."
						: "Help change declined. Receipt kept. Check progress.";
				else if ( action == AuthorAction.NeedHelp )
					feedback.Text = language ? "Le serveur confirme que vous avez encore besoin d’aide."
						: "The host confirmed you still need help.";
				else
					feedback.Text = language ? "Le serveur confirme que vous n’avez plus besoin d’aide."
						: "The host confirmed you no longer need help.";
				return;
			}
			if ( !accepted )
			{
				feedback.Text = withdraw
					? (language ? "Retrait refusé. Reçu conservé. Vérifiez le suivi." : "Withdrawal declined. Receipt kept. Check progress.")
					: (language ? "Précision refusée. Brouillon conservé." : "Clarification declined. Draft kept.");
				return;
			}
			selectedAnswer = null;
			if ( withdraw )
			{
				receipt.Text = "";
				feedback.Text = language ? "Retrait confirmé par le serveur." : "Withdrawal confirmed by the host.";
				return;
			}
			if ( ReferenceEquals( edit, answerRevision ) && clarification.Text == text ) clarification.Text = "";
			feedback.Text = language ? "Précision acceptée par le serveur." : "Clarification accepted by the host.";
		}
		checkAuthorRequest = Check;
		feedback.Text = language ? "En attente de la réponse du serveur…" : "Waiting for the host’s reply…";
		var sent = action switch
		{
			AuthorAction.Withdraw => ReportActions.TryWithdrawOwnReport( id, language, Receive, out authorRequest ),
			AuthorAction.Clarify => ReportActions.TryAddClarification( id, text, language, Receive, out authorRequest ),
			AuthorAction.NeedHelp or AuthorAction.EndHelp => ReportActions.TrySetReportHelpNeeded(
				id, action == AuthorAction.NeedHelp, language, Receive, out authorRequest ),
			_ => false
		};
		if ( !sent && Waiting() )
		{
			RetireAuthorRequest();
			feedback.Text = help
				? (language ? "Modification indisponible. Reçu conservé." : "Help change unavailable. Receipt kept.")
				: withdraw
				? (language ? "Retrait indisponible. Reçu conservé." : "Withdrawal unavailable. Receipt kept.")
				: (language ? "Envoi indisponible. Vérifiez le texte et le reçu." : "Unable to send. Check the text and receipt.");
		}
	}

	private void AddAuthorControls( string answer )
	{
		clarification = Field( "My private clarification / Ma précision privée" );
		clarification.MaxLength = 241;
		clarification.Text = answer;
		var token = controls;
		void Edited( bool receiptChanged )
		{
			if ( !attached || !ReferenceEquals( token, controls ) || !Current() ) return;
			answerRevision = new object();
			if ( receiptChanged )
			{
				RetireAuthorRequest();
				selectedAnswer = null;
			}
			CancelPending();
			feedback.Text = "";
		}
		receipt.OnTextEdited = _ => Edited( true );
		clarification.OnTextEdited = _ => Edited( false );
		var reply = NewSection();
		void ReviewHelp( bool needed )
		{
			if ( checkAuthorRequest != null )
			{
				feedback.Text = french ? "Envoi déjà en attente." : "A submission is already pending.";
				return;
			}
			var id = receipt.Text;
			if ( !ValidId( id ) ) { InvalidId(); return; }
			var language = french;
			var locale = Game.Language?.SelectedCode;
			var selection = selectedAnswer;
			if ( selection != null && (selection.Receipt != id || detailGuard?.IsCurrent != true) ) return;
			var choice = needed
				? (language ? "J’ai encore besoin d’aide" : "I still need help")
				: (language ? "Je n’ai plus besoin d’aide" : "I no longer need help");
			reply.AddChild<Label>().Text = language
				? "Le dossier reste ouvert. Votre précision ne sera pas envoyée."
				: "The report stays open. Your clarification stays unsent.";
			Confirm( reply, id, (language ? "Confirmer • " : "Confirm • ") + choice, () =>
			{
				if ( receipt.Text != id || language != French || locale != Game.Language?.SelectedCode
					|| !ReferenceEquals( selection, selectedAnswer ) || (selection != null && detailGuard?.IsCurrent != true) ) return;
				SubmitAuthorReview( id, selection, needed ? AuthorAction.NeedHelp : AuthorAction.EndHelp );
			} );
			if ( selection != null ) detailVersion = pendingVersion;
		}
		Click( french ? "Je n’ai plus besoin d’aide" : "I no longer need help", () => ReviewHelp( false ) );
		Click( french ? "J’ai encore besoin d’aide" : "I still need help", () => ReviewHelp( true ) );
		Click( french ? "Revoir le retrait de mon signalement" : "Review withdrawal of my report", () =>
		{
			if ( checkAuthorRequest != null )
			{
				feedback.Text = french ? "Envoi déjà en attente." : "A submission is already pending.";
				return;
			}
			var id = receipt.Text;
			if ( !ValidId( id ) ) { InvalidId(); return; }
			var language = french;
			var locale = Game.Language?.SelectedCode;
			var selection = selectedAnswer;
			if ( selection != null && (selection.Receipt != id || detailGuard?.IsCurrent != true) ) return;
			reply.AddChild<Label>().Text = language
				? "Retirer ce signalement s’il est encore ouvert et sans responsable ? Votre précision ne sera pas envoyée."
				: "Withdraw this report if still open and unclaimed? Your clarification stays unsent.";
			Confirm( reply, id, language ? "Confirmer le retrait" : "Confirm withdrawal", () =>
			{
				if ( receipt.Text != id || language != French || locale != Game.Language?.SelectedCode
					|| !ReferenceEquals( selection, selectedAnswer ) || (selection != null && detailGuard?.IsCurrent != true) ) return;
				SubmitAuthorReview( id, selection, AuthorAction.Withdraw );
			} );
			if ( selection != null ) detailVersion = pendingVersion;
		} );
		Click( "Review my clarification / Relire ma précision", () =>
		{
			if ( checkAuthorRequest != null )
			{
				feedback.Text = french ? "Envoi déjà en attente." : "A submission is already pending.";
				return;
			}
			var id = receipt.Text;
			var text = clarification.Text;
			var selection = selectedAnswer;
			if ( selection != null && (selection.Receipt != id || detailGuard?.IsCurrent != true) ) return;
			if ( !ValidId( id ) )
			{
				InvalidId();
				return;
			}
			if ( string.IsNullOrWhiteSpace( text ) || text.Length > 240 )
			{
				InvalidText();
				return;
			}
			var preview = reply.AddChild<Label>();
			preview.Tokenize = false;
			preview.Style.Set( "white-space:pre-wrap; word-break:break-all; flex-shrink:0;" );
			preview.Text = text;
			Confirm( reply, id, "Send my clarification / Envoyer ma précision", () =>
			{
				if ( receipt.Text != id || clarification.Text != text || !ReferenceEquals( selection, selectedAnswer ) ) return;
				if ( selection != null && detailGuard?.IsCurrent != true ) return;
				SubmitAuthorReview( id, selection, AuthorAction.Clarify, text );
			} );
			if ( selection != null ) detailVersion = pendingVersion;
		} );
	}

	private const long IndividualBase = 0x0110000100000000L;
	private bool OtherPlayer( long id ) => id > IndividualBase && id <= IndividualBase + uint.MaxValue && id != account;

	private sealed record ReportPlayer( Connection Actor, Guid Session, long Account, string Name )
	{
		internal string Number => Account.ToString( System.Globalization.CultureInfo.InvariantCulture );
		internal string Caption( ReportPlayer[] players, bool french )
		{
			var id = Number;
			var suffix = id[^5..];
			while ( suffix.Length < id.Length && players.Any( p => p.Account != Account
				&& p.Number.EndsWith( suffix, StringComparison.Ordinal ) ) )
				suffix = id[(id.Length - suffix.Length - 1)..];
			var name = new string( (Name ?? "").Where( c => !char.IsControl( c )
				&& char.GetUnicodeCategory( c ) != System.Globalization.UnicodeCategory.Format ).Take( 32 ).ToArray() ).Trim();
			if ( name.Length > 0 && char.IsHighSurrogate( name[^1] ) ) name = name[..^1];
			return $"…{suffix} · " + (name.Length == 0 ? (french ? "Joueur" : "Player") : name);
		}
	}

	private bool Online( ReportPlayer player ) => player.Session != Guid.Empty && player.Session != session
		&& player.Actor.IsActive && !player.Actor.IsHost && player.Actor.Id == player.Session
		&& ReferenceEquals( Connection.Find( player.Session ), player.Actor )
		&& player.Actor.SteamId.Value == player.Account && OtherPlayer( player.Account )
		&& player.Actor.DisplayName == player.Name && Connection.All.Contains( player.Actor )
		&& Connection.All.Count( c => c.SteamId.Value == player.Account ) == 1;

	private void AddPlayerLookup( string playerId )
	{
		var field = subject = Field( french ? "SteamID64 de l’autre joueur" : "Other player's SteamID64" );
		field.MaxLength = 18; // An overlong paste must not become a valid 17-digit prefix.
		field.Text = playerId;
		var hint = AddChild<Label>();
		hint.Style.Set( "white-space:normal; flex-shrink:0;" );
		var visit = controls;
		var language = french;
		bool Active() => attached && ReferenceEquals( visit, controls ) && Current() && language == French
			&& ReferenceEquals( field, subject ) && Owns( hint );
		var picker = NewSection();
		object revision = null;
		void CloseChoices()
		{
			revision = null;
			if ( Owns( picker ) ) picker.DeleteChildren( true );
		}
		void Changed()
		{
			CloseChoices();
			var old = pickedPlayer;
			pickedPlayer = null;
			if ( old != null && field.Text == old.Number ) field.Text = "";
			hint.Text = language ? "Joueur indisponible. Choisissez à nouveau." : "Player unavailable. Choose again.";
		}
		bool StillCurrent() => pickedPlayer == null || (field.Text == pickedPlayer.Number && Online( pickedPlayer ));
		checkPlayer = () => { if ( Active() && !StillCurrent() ) Changed(); };
		field.OnTextEdited = _ =>
		{
			if ( !Active() ) return;
			pickedPlayer = null;
			CloseChoices();
			hint.Text = "";
		};
		Click( language ? "Choisir un joueur en ligne" : "Choose online player", () =>
		{
			if ( !Active() || !Owns( picker ) || field.Disabled || !field.IsVisible ) return;
			CloseChoices();
			if ( !string.IsNullOrEmpty( field.Text ) )
			{
				hint.Text = language ? "Effacez d’abord le SteamID64." : "Clear the SteamID64 first.";
				return;
			}
			var players = Connection.All.Select( c => new ReportPlayer( c, c.Id, c.SteamId.Value, c.DisplayName ) )
				.Where( Online ).OrderBy( p => p.Name, StringComparer.OrdinalIgnoreCase ).ThenBy( p => p.Account ).ToArray();
			hint.Text = players.Length > 0 ? "" : language ? "Aucun autre joueur en ligne." : "No other players online.";
			var token = revision = new object();
			foreach ( var player in players )
			{
				Click( picker, player.Caption( players, language ), () =>
				{
					if ( !Active() || !ReferenceEquals( token, revision ) || !string.IsNullOrEmpty( field.Text )
						|| field.Disabled || !field.IsVisible ) return;
					if ( !Online( player ) ) { Changed(); return; }
					CloseChoices();
					field.Text = player.Number;
					pickedPlayer = player;
					hint.Text = language ? "Joueur sélectionné. Lancez la recherche." : "Player selected. Check reports when ready.";
				} );
			}
			if ( players.Length > 0 ) Click( picker, language ? "Annuler" : "Cancel", CloseChoices );
		} );
		Click( language ? "Vérifier mes signalements ouverts pour ce joueur" : "Check my open reports for this player", () =>
		{
			if ( !Active() || field.Disabled || !field.IsVisible ) return;
			if ( !StillCurrent() ) { Changed(); return; }
			var text = field.Text;
			if ( text is not { Length: 17 } || text.Any( c => c is < '0' or > '9' )
				|| !long.TryParse( text, out var target ) || !OtherPlayer( target ) )
			{
				hint.Text = language ? "Saisissez les 17 chiffres du SteamID64 d’un autre joueur."
					: "Enter another player’s 17-digit SteamID64.";
				return;
			}
			var sent = ReportActions.TryRequestOwnReportsForPlayer( text, language );
			if ( !Active() || field.Text != text ) return;
			hint.Text = sent ? (language ? "Consultez la réponse privée (F6)." : "Check the private reply (F6).")
				: (language ? "Recherche indisponible." : "Lookup unavailable.");
		} );
	}

	private void ClearAccess()
	{
		accessGuard?.Dispose();
		accessGuard = null;
		accessRead?.Dispose();
		accessRead = null;
		if ( accessStatus.IsValid() && !accessStatus.IsDeleting ) accessStatus.Text = "";
	}

	private void CheckAccess()
	{
		ClearAccess();
		if ( !Owns( accessStatus ) ) return;
		var visit = controls;
		var language = french;
		var guard = accessGuard = new ReportActions.StaffChoiceGuard();
		bool Active() => attached && ReferenceEquals( visit, controls ) && ReferenceEquals( guard, accessGuard )
			&& guard.IsCurrent && language == French && Current() && Owns( accessStatus );
		accessStatus.Text = language ? "Vérification demandée. Vous pouvez réessayer." : "Checking my access. You can retry.";
		var sent = ReportActions.TryRequestStaffAccessSnapshot( (read, resolve, message, audit) =>
		{
			if ( !Active() ) return;
			string Flag( bool value ) => language ? (value ? "oui" : "non") : (value ? "yes" : "no");
			accessStatus.Text = language
				? $"Dernière vérification • Lecture {Flag( read )} • Résolution {Flag( resolve )} • Droits requis pour la prise en charge {Flag( read && resolve )}\nMessages au personnel {Flag( message )} • Audit {Flag( audit )}\nLa clôture simple exige le droit de résolution. Pour préciser un résultat, il faut aussi le droit de lecture et un dossier à votre charge."
				: $"Last check • Read {Flag( read )} • Resolve {Flag( resolve )} • Claim prerequisites met {Flag( read && resolve )}\nStaff messages {Flag( message )} • Audit {Flag( audit )}\nClosing a report requires Resolve. Adding an outcome also requires Read and your active claim.";
		}, out var request );
		if ( !Active() ) { request?.Dispose(); return; }
		accessRead = request;
		if ( !sent )
		{
			ClearAccess();
			feedback.Text = language ? "Vérification indisponible." : "Access check unavailable.";
		}
	}

	private void AddCaseControls()
	{
		AddChild<Label>().Text = french
			? "Sans responsable et ouverts depuis au moins 5 min. Choisir un ID remplace seulement le champ ci-dessus."
			: "Unclaimed and open for at least 5 minutes. Picking an ID only replaces the field above.";
		var allNavigation = NewSection();
		var allRows = NewSection();
		var helpNavigation = NewSection();
		var helpRows = NewSection();
		var review = NewSection();
		var prompt = NewSection();
		var trail = NewSection();
		var token = controls;
		object reviewVersion = null;
		AddWaitingPicker( allNavigation, allRows, Directory.Waiting, false, french ? "Tous les dossiers en attente" : "All waiting cases" );
		AddWaitingPicker( helpNavigation, helpRows, Directory.WaitingHelp, true, french ? "En attente d’aide uniquement" : "Waiting cases needing help only" );
		void BindReview()
		{
			if ( !Owns( review ) ) return;
			var version = reviewVersion = new object();
			var id = reportId.Text;
			review.DeleteChildren( true );
			var ordinary = lastOldestRequest;
			var help = lastHelpRequest;
			var languageAtReview = french;
			bool SameCase() => attached && Current() && ReferenceEquals( controls, token ) && Owns( prompt )
				&& ReferenceEquals( version, reviewVersion ) && reportId.Text == id && languageAtReview == French;

			void SubmitClosure( string outcome )
			{
				if ( !SameCase() ) return;
				var guard = BeginStaffReview( prompt );
				feedback.Text = french ? "En attente du serveur…" : "Waiting for the host…";
				void Receive( bool accepted )
				{
					if ( !ReferenceEquals( guard, bulkGuard ) || !SameCase() || !CheckBulkReview() ) return;
					CancelPending();
					if ( !SameCase() ) return;
					if ( !accepted )
					{
						feedback.Text = french ? "Clôture refusée. Vérifiez à nouveau ce dossier."
							: "Closure refused. Review this case again.";
						return;
					}
					reportId.Text = "";
					CaseChanged();
					feedback.Text = french ? $"Signalement clôturé • {id}" : $"Report closed • {id}";
				}
				IDisposable observer;
				var sent = outcome is null
					? ReportActions.TryResolveGeneric( id, languageAtReview, Receive, out observer )
					: ReportActions.TryResolveWithOutcome( id, outcome, languageAtReview, Receive, out observer );
				if ( !ReferenceEquals( guard, bulkGuard ) ) { observer?.Dispose(); return; }
				bulkRead = observer;
				if ( sent ) return;
				CancelPending();
				if ( SameCase() ) feedback.Text = french ? "Demande indisponible." : "Request unavailable.";
			}

			void ReviewOldest( bool helpOnly, bool retry )
			{
				var previous = helpOnly ? help : ordinary;
				Guid Latest() => helpOnly ? lastHelpRequest : lastOldestRequest;
				bool SameReview() => ReferenceEquals( version, reviewVersion ) && reportId.Text == id
					&& languageAtReview == French && previous == Latest();
				if ( !SameReview() || !Owns( prompt ) || (retry && previous == Guid.Empty) ) return;
				var scope = helpOnly
					? (french ? "Plus ancien sans responsable nécessitant encore de l’aide uniquement."
						: "Only the oldest unclaimed report still needing help.")
					: (french ? "Plus ancien sans responsable dans toute la file." : "Oldest unclaimed report in the full queue.");
				prompt.AddChild<Label>().Text = scope + (retry
					? (french ? " Réessayer la même demande." : " Retry the same request.")
					: (french ? " Le serveur choisit à réception et ignore l’ID saisi."
						: " The host chooses on arrival and ignores the typed ID."));
				var label = retry ? (french ? "Confirmer le nouvel essai" : "Confirm retry")
					: (french ? "Confirmer la prise du plus ancien" : "Confirm oldest claim");
				if ( helpOnly ) label = retry ? (french ? "Réessayer pour l’aide" : "Confirm help-only retry")
					: (french ? "Confirmer la prise pour l’aide" : "Confirm help-only claim");
				Confirm( prompt, null, label, () =>
				{
					if ( !SameReview() ) return;
					var nonce = retry ? previous : Guid.NewGuid();
					if ( helpOnly ) lastHelpRequest = nonce;
					else lastOldestRequest = nonce;
					var requested = helpOnly
						? ReportActions.TryClaimOldestHelpReport( nonce, languageAtReview )
						: ReportActions.TryClaimOldestReport( nonce, languageAtReview );
					if ( !attached || !Current() || !ReferenceEquals( controls, token ) || languageAtReview != French
						|| !ReferenceEquals( version, reviewVersion ) || Latest() != nonce ) return;
					BindReview();
					if ( requested ) PrivateResult();
				} );
			}
			Click( review, french ? "Revoir la prise du plus ancien" : "Review oldest claim",
				() => ReviewOldest( helpOnly: false, retry: false ) );
			if ( ordinary != Guid.Empty )
				Click( review, french ? "Revoir le nouvel essai" : "Review retry of last oldest claim",
					() => ReviewOldest( helpOnly: false, retry: true ) );
			Click( review, french ? "Revoir la prise du plus ancien nécessitant de l’aide" : "Review help-only claim",
				() => ReviewOldest( helpOnly: true, retry: false ) );
			if ( help != Guid.Empty )
				Click( review, french ? "Revoir le nouvel essai pour l’aide" : "Review help-only retry",
					() => ReviewOldest( helpOnly: true, retry: true ) );

			Click( review, french ? "Vérifier la disponibilité d’un deuxième avis" : "Check second opinion availability", () =>
			{
				if ( !ReferenceEquals( version, reviewVersion ) || reportId.Text != id || languageAtReview != French ) return;
				if ( !ReportActions.TryRequestReportAssistanceStatus( id, languageAtReview ) ) { InvalidId(); return; }
				if ( attached && Current() && ReferenceEquals( controls, token ) && ReferenceEquals( version, reviewVersion )
					&& reportId.Text == id && languageAtReview == French )
					feedback.Text = french ? "Consultez la réponse privée. Aucune demande de deuxième avis envoyée."
						: "Check the private reply. No second opinion was requested.";
			} );

			Click( review, "Review by ID / Consulter par ID", () =>
			{
				if ( !ReferenceEquals( version, reviewVersion ) || reportId.Text != id ) return;
				if ( !ReportActions.TryRequestReview( id, French ) ) { InvalidId(); return; }
				if ( !attached || !Current() || french != French || !ReferenceEquals( controls, token )
					|| !ReferenceEquals( version, reviewVersion ) || reportId.Text != id || !Owns( prompt ) ) return;
				prompt.AddChild<Label>().Text = french
					? "Vérifiez dans F6 que vous traitez ce signalement avant de continuer."
					: "Check in F6 that this case is assigned to you before continuing.";
				Confirm( prompt, id, "Request clarification / Demander une précision", () =>
				{
					if ( ReferenceEquals( version, reviewVersion ) && reportId.Text == id
						&& ReportActions.TryRequestReportDetails( id, French ) ) PrivateResult();
				} );

				Click( prompt, french ? "Revoir la demande de deuxième avis" : "Review second opinion request", () =>
				{
					if ( !SameCase() ) return;
					prompt.AddChild<Label>().Text = languageAtReview
						? "Demander un deuxième avis aux autres membres habilités ? Seul l’ID figure dans le message prédéfini. Vous gardez le dossier sans prolongation."
						: "Ask other eligible staff for a second opinion? The fixed message includes only this report ID. Your claim stays with you and keeps its deadline.";
					Confirm( prompt, id, languageAtReview ? "Demander un deuxième avis" : "Request second opinion", () =>
					{
						if ( !SameCase() || !ReportActions.RequestReportAssistance( id, languageAtReview ) || !SameCase() ) return;
						feedback.Text = languageAtReview
							? "Deuxième avis demandé. La réception reste à confirmer."
							: "Second opinion requested. Delivery is unconfirmed.";
					} );
				}, confirmation: true );

				void OfferGuidance( string topic, string label )
				{
					bool SendTip( string report, bool language, Action<bool> receive, out IDisposable request ) =>
						ReportActions.TrySendGuidance( report, topic, language, receive, out request );
					Click( prompt, (french ? "Revoir le conseil • " : "Review guidance • ") + label, () =>
					{
						if ( !SameCase() ) return;
						BeginStaffReview( prompt );
						prompt.AddChild<Label>().Text = french
							? "Envoyer un conseil privé à l’auteur et laisser le signalement ouvert ?"
							: "Send a private guide hint to the reporter and leave the case open?";
						Confirm( prompt, id, (french ? "Envoyer le conseil • " : "Send guidance • ") + label,
							() => SubmitCaseAction( SendTip,
								french ? $"Conseil enregistré • {label}" : $"Guidance recorded • {label}",
								french ? "Conseil non enregistré. Vérifiez ce dossier." : "Guidance not recorded. Check this case.",
								french ? "Enregistrement du conseil non confirmé. Vérifiez ce dossier."
									: "Guidance outcome unknown. Check this case." ) );
					}, confirmation: true );
				}

				OfferGuidance( "inventory", french ? "Inventaire" : "Inventory" );
				OfferGuidance( "garage", "Garage" );
				OfferGuidance( "appearance", french ? "Apparence" : "Appearance" );
				OfferGuidance( "jobs", french ? "Métiers" : "Jobs" );

				void OfferOutcome( string outcome, string label )
				{
					Click( prompt, (french ? "Revoir la clôture • " : "Review closure • ") + label, () =>
					{
						if ( !SameCase() ) return;
						BeginStaffReview( prompt );
						var confirm = (french ? "Confirmer la clôture • " : "Confirm closure • ") + label;
						Confirm( prompt, id, confirm, () => SubmitClosure( outcome ) );
					}, confirmation: true );
				}

				OfferOutcome( "handled", french ? "Traité" : "Handled" );
				OfferOutcome( "duplicate", french ? "Doublon" : "Duplicate" );
				OfferOutcome( "no_action", french ? "Sans suite" : "No action" );
			} );

			// Each confirmation binds one exact case and one action. The host checks eligibility.
			void OfferCaseAction( string title, string question, string confirm, Func<string, bool, bool> request,
				string cancelLabel = null )
			{
				Click( review, title, () =>
				{
					if ( !SameCase() ) return;
					if ( !ValidId( id ) ) { InvalidId(); return; }
					prompt.AddChild<Label>().Text = question;
					Confirm( prompt, id, confirm, () =>
					{
						if ( !SameCase() ) return;
						if ( !request( id, languageAtReview ) ) { InvalidId(); return; }
						if ( SameCase() ) PrivateResult();
					}, cancelLabel );
				} );
			}
			OfferCaseAction( french ? "Vérifier l’annulation de mes demandes de deuxième avis" : "Review cancellation of my second opinion requests",
				french ? "Annuler toutes mes demandes de deuxième avis en attente pour ce signalement ? Je garde la prise en charge."
					: "Cancel all my outstanding second opinion requests for this report? I keep the claim.",
				french ? "Confirmer l’annulation des demandes" : "Confirm request cancellation", ReportActions.TryCancelReviewRequests,
				french ? "Garder les demandes" : "Keep requests" );
			OfferCaseAction( french ? "Vérifier le retrait sans notification" : "Review silent inbox dismissal",
				french ? "Retirer cette demande de ma boîte sans prévenir le responsable ? La prise en charge reste inchangée."
					: "Dismiss this request from my inbox without notifying the claimant? The claim stays unchanged.",
				french ? "Retirer de ma boîte" : "Dismiss from my inbox", ReportActions.TryDismissReviewRequest );
			void SubmitCaseAction( ClaimAction send, string success, string refusal, string unknown )
			{
				if ( !SameCase() ) return;
				var guard = BeginStaffReview( prompt );
				unknownResult = unknown;
				feedback.Text = french ? "En attente du serveur…" : "Waiting for the host…";
				void Receive( bool accepted )
				{
					if ( !ReferenceEquals( guard, bulkGuard ) || !SameCase() || !CheckBulkReview() ) return;
					CancelPending();
					if ( SameCase() ) feedback.Text = accepted ? success : refusal;
				}
				var sent = send( id, languageAtReview, Receive, out var observer );
				if ( !ReferenceEquals( guard, bulkGuard ) ) { observer?.Dispose(); return; }
				bulkRead = observer;
				if ( !SameCase() ) { CancelPending(); return; }
				if ( sent ) return;
				CancelPending();
				if ( SameCase() ) feedback.Text = french ? "Demande indisponible." : "Request unavailable.";
			}

			void OfferClaim( string title, string question, string confirm, ClaimAction send, string success, string refusal,
				string unknown = null )
			{
				Click( review, title, () =>
				{
					if ( !SameCase() ) return;
					if ( !ValidId( id ) ) { InvalidId(); return; }
					BeginStaffReview( prompt );
					prompt.AddChild<Label>().Text = question;
					Confirm( prompt, id, confirm, () => SubmitCaseAction( send, success, refusal, unknown ) );
				} );
			}
			OfferClaim( french ? "Vérifier la prise en charge" : "Review shift claim",
				french ? "Comparez cet ID avec la liste des signalements sans responsable dans F6."
					: "Match this ID to the unclaimed list in F6.",
				french ? "Confirmer la prise en charge" : "Confirm claim", ReportActions.TryClaimReport,
				french ? "Prise en charge confirmée." : "Claim accepted.",
				french ? "Prise en charge refusée. Vérifiez si le dossier est encore disponible."
					: "Claim declined. Check whether the case is still available." );
			OfferClaim( french ? "Vérifier l’accusé de réception" : "Review acknowledgment",
				french ? "Accuser réception de ce signalement sans le clôturer ?"
					: "Acknowledge receipt of this report and keep it open?",
				french ? "Accuser réception" : "Confirm acknowledgment", ReportActions.TryAcknowledgeReport,
				french ? "Accusé de réception enregistré." : "Acknowledgment recorded.",
				french ? "Aucun nouvel accusé de réception. Vérifiez ce dossier." : "No new acknowledgment recorded. Check this case.",
				french ? "Accusé de réception non confirmé. Vérifiez ce dossier." : "Acknowledgment outcome unknown. Check this case." );
			OfferClaim( french ? "Revoir la fin de ma prise en charge" : "Review claim release",
				french ? "Laisser ce signalement ouvert pour un autre membre de l’équipe ?"
					: "Release your claim and leave this report open for another reviewer?",
				french ? "Libérer le signalement" : "Confirm release", ReportActions.TryReleaseReportClaim,
				french ? "Fin de prise en charge confirmée." : "Claim released.",
				french ? "Libération refusée. Vérifiez la prise en charge." : "Release declined. Check the current claim." );

			Click( review, french ? "Vérifier le temps restant pour ce dossier" : "Check my time left on this claim", () =>
			{
				if ( !SameCase() ) return;
				if ( !ValidId( id ) ) { InvalidId(); return; }
				var guard = BeginStaffReview( prompt );
				var status = prompt.AddChild<Label>();
				status.Text = french ? "Vérification en cours…" : "Checking claim time…";
				bool Active() => ReferenceEquals( guard, bulkGuard ) && ReferenceEquals( pending, prompt )
					&& SameCase() && CheckBulkReview() && status.IsValid() && !status.IsDeleting;
				var sent = ReportActions.TryRequestClaimWindow( id, seconds =>
				{
					if ( !Active() ) return;
					status.Text = seconds switch
					{
						0 => french ? "Durée indisponible." : "Claim time unavailable.",
						-1 => french ? "Prise en charge sans expiration." : "This claim has no expiry.",
						_ => french ? $"Dernière estimation · {seconds} s restantes." : $"Last estimate · {seconds} seconds left."
					};
				}, out var read );
				if ( !Active() ) { read?.Dispose(); return; }
				bulkRead = read;
				if ( !sent ) status.Text = french ? "Durée indisponible." : "Claim time unavailable.";
			} );

			OfferClaim( french ? "Revoir le renouvellement" : "Review claim renewal",
				french
					? "Si le serveur le permet, renouvelez une seule fois votre prise en charge temporaire encore active. La durée initiale repart de maintenant, sans cumul."
					: "If enabled, renew your active timed claim once. The original duration starts again from now. Remaining time does not carry over.",
				french ? "Confirmer le renouvellement" : "Confirm renewal", ReportActions.TryRenewReportClaim,
				french ? "Prise en charge renouvelée." : "Claim renewed.",
				french ? "Renouvellement refusé. Vérifiez à nouveau votre prise en charge."
					: "Renewal declined. Review your current claim again." );

			// Resolve-only staff can review a known ID locally without requesting case contents.
			Click( review, french ? "Revoir la clôture sans catégorie" : "Review closure without a category", () =>
			{
				if ( !ReferenceEquals( version, reviewVersion ) || reportId.Text != id || !Owns( prompt ) ) return;
				if ( !ValidId( id ) ) { InvalidId(); return; }
				var language = french;
				BeginStaffReview( prompt );
				prompt.AddChild<Label>().Text = language
					? "Vérifiez l’ID. La confirmation demande la clôture sans catégorie et sans consulter le dossier."
					: "Check the ID. Confirming requests closure without a category or a case lookup.";
				var label = language ? "Confirmer la clôture sans catégorie" : "Confirm closure without a category";
				Confirm( prompt, id, label, () => SubmitClosure( null ) );
			} );
		}
		void BindCase( string id )
		{
			BindReview();
			BindPages( Directory.Trail, trail, "Read report trail / Historique du signalement", 16, (page, french) =>
			{
				if ( reportId.Text != id ) return false;
				if ( ReportActions.TryRequestReportTrail( id, page, french ) ) return true;
				InvalidId();
				return false;
			} );
		}

		refreshReview = BindReview;
		BindCase( reportId.Text );
		reportId.OnTextEdited = _ => CaseChanged();
		void CaseChanged()
		{
			if ( !attached || !ReferenceEquals( controls, token ) || !Current() || !Owns( review ) || !Owns( trail ) ) return;
			CancelPending();
			feedback.Text = "";
			pages[(int)Directory.Trail] = 1;
			BindCase( reportId.Text );
		}

		void AddWaitingPicker( Panel navigation, Panel rows, Directory list, bool helpOnly, string label )
		{
			BindPages( list, navigation, label, 342, (page, language) =>
			{
				if ( !Owns( rows ) ) return false;
				var draft = reportId.Text;
				var guard = BeginStaffReview( rows );
				bool SamePage() => attached && ReferenceEquals( controls, token ) && Current() && Owns( rows )
					&& language == French && page == pages[(int)list] && reportId.Text == draft;
				Click( rows, language ? "Annuler" : "Cancel", CancelPending, confirmation: true );
				var sent = ReportActions.TryRequestWaitingChoices( page, helpOnly, language, ids =>
				{
					if ( !SamePage() || !ReferenceEquals( guard, bulkGuard ) || !ReferenceEquals( rows, pending )
						|| !CheckBulkReview() ) return;
					if ( ids.Count == 0 )
					{
						CancelPending();
						feedback.Text = language ? "Aucun dossier sur cette page." : "No cases on this page.";
						return;
					}
					foreach ( var id in ids )
					{
						Click( rows, (language ? "Choisir · " : "Select · ") + id, () =>
						{
							if ( !SamePage() || !ValidId( id ) ) return;
							reportId.Text = id;
							CaseChanged();
						}, confirmation: true );
					}
				}, out var read );
				if ( !ReferenceEquals( guard, bulkGuard ) ) { read?.Dispose(); return false; }
				bulkRead = read;
				if ( !sent )
				{
					CancelPending();
					feedback.Text = language ? "File indisponible." : "Queue unavailable.";
				}
				return sent;
			}, inline: true );
		}
	}

	private void RetireBulkReview()
	{
		bulkGuard?.Dispose();
		bulkGuard = null;
		bulkRead?.Dispose();
		bulkRead = null;
		unknownResult = null;
		bulkLanguage = null;
	}

	private bool CheckBulkReview()
	{
		if ( bulkGuard is null ) return true;
		var now = RealTime.NowDouble;
		if ( bulkGuard.IsCurrent && Owns( pending ) && bulkLanguage == Game.Language?.SelectedCode
			&& now >= bulkStarted && now < bulkStarted + 10 ) return true;
		var unknown = unknownResult;
		CancelPending();
		if ( attached && Current() ) feedback.Text = unknown ?? (french
			? "Vérification expirée ou indisponible. Réessayez."
			: "Review expired or unavailable. Review again." );
		return false;
	}

	private ReportActions.StaffChoiceGuard BeginStaffReview( Panel section )
	{
		var guard = bulkGuard = new ReportActions.StaffChoiceGuard();
		bulkLanguage = Game.Language?.SelectedCode;
		bulkStarted = RealTime.NowDouble;
		pending = section;
		pendingVersion = new object();
		return guard;
	}

	private void CheckReviewPause( Panel section )
	{
		if ( !Owns( section ) ) return;
		var visit = controls;
		var language = french;
		var guard = BeginStaffReview( section );
		var message = section.AddChild<Label>();
		message.Style.Set( "white-space:normal; flex-shrink:0;" );
		message.Text = language ? "Vérification de la disponibilité…" : "Checking availability…";
		Click( section, language ? "Fermer" : "Close", CancelPending, confirmation: true );
		bool Active() => attached && Current() && ReferenceEquals( controls, visit ) && language == French
			&& ReferenceEquals( pending, section ) && ReferenceEquals( bulkGuard, guard ) && CheckBulkReview()
			&& message.IsValid() && !message.IsDeleting && ReferenceEquals( message.Parent, section );
		var unavailable = language ? "Disponibilité inconnue." : "Could not verify availability.";
		var sent = ReportActions.TryRequestReviewPause( language, seconds =>
		{
			if ( !Active() ) return;
			var state = seconds switch
			{
				-1 => language ? "Pause sans limite de temps." : "Paused indefinitely.",
				0 => language ? "Disponible pour de nouvelles demandes." : "Available for new requests.",
				> 0 => language ? $"Pause en cours • {seconds} s restantes." : $"Paused • {seconds} s remaining.",
				_ => unavailable
			};
			message.Text = (language ? "Dernière vérification • " : "Last check • ") + state;
		}, out var read );
		if ( !Active() ) { read?.Dispose(); return; }
		bulkRead = read;
		if ( !sent ) message.Text = unavailable;
	}

	private void ChooseInboxResponse( Panel section, bool decline )
	{
		if ( !Owns( section ) ) return;
		var page = pages[(int)Directory.Reviews];
		var visit = controls;
		var language = french;
		var guard = BeginStaffReview( section );
		var message = section.AddChild<Label>();
		message.Text = language ? $"Lecture de ma boîte · page {page}" : $"Checking my inbox · page {page}";
		Click( section, language ? "Annuler" : "Cancel", CancelPending, confirmation: true );
		bool SamePage() => attached && Current() && ReferenceEquals( visit, controls ) && Owns( section )
			&& language == French && page == pages[(int)Directory.Reviews];
		var sent = ReportActions.TryRequestReviewRequestChoices( page, language, ids =>
		{
			if ( !SamePage() || !ReferenceEquals( guard, bulkGuard ) || !ReferenceEquals( pending, section )
				|| !CheckBulkReview() ) return;
			if ( ids.Count == 0 )
			{
				CancelPending();
				if ( SamePage() ) feedback.Text = language ? "Aucune demande sur cette page." : "No requests on this page.";
				return;
			}
			message.Text = decline
				? (language ? "Prévenir en privé le responsable que vous ne pouvez pas aider et retirer cette demande de votre boîte. Le dossier reste à sa charge."
					: "Privately tell the claimant you cannot help and dismiss the request from your inbox. They keep the claim.")
				: (language ? "Prévenir le responsable que vous avez vu la demande. Elle reste dans votre boîte et le dossier ne change pas de responsable."
					: "Tell the claimant you saw the request. It stays in your inbox and the claim stays with them.");
			var label = decline ? (language ? "Prévenir et retirer · " : "Notify and dismiss · ")
				: (language ? "Confirmer la lecture · " : "Confirm seen · ");
			foreach ( var id in ids )
			{
				if ( !ValidId( id ) ) continue;
				Click( section, label + id, () =>
				{
					if ( !SamePage() || !ValidId( id ) ) return;
					var requested = decline ? ReportActions.TryDeclineReviewRequest( id, language )
						: ReportActions.TryAcknowledgeReviewRequest( id, language );
					if ( requested && SamePage() ) PrivateResult();
				}, confirmation: true );
			}
		}, out var read );
		if ( !ReferenceEquals( guard, bulkGuard ) ) { read?.Dispose(); return; }
		bulkRead = read;
		if ( sent ) return;
		CancelPending();
		if ( SamePage() ) feedback.Text = language ? "Boîte indisponible." : "Inbox unavailable.";
	}

	private enum BulkKind { Inbox, Outgoing, Claims, HelpClaims, AnsweredClaims, AwaitingClaims }

	private void ConfirmBulkReview( Panel section, BulkKind kind, Guid token, int count )
	{
		if ( !Owns( section ) ) return;
		var visit = controls;
		var guard = BeginStaffReview( section );
		feedback.Text = french ? "En attente du résultat…" : "Waiting for the host’s result…";
		void Receive( int changed )
		{
			if ( !ReferenceEquals( guard, bulkGuard ) || !ReferenceEquals( visit, controls )
				|| !ReferenceEquals( pending, section ) || !attached || !Current()
				|| french != French || !CheckBulkReview() ) return;
			CancelPending();
			if ( changed == -1 )
			{
				feedback.Text = french ? "Demande refusée. Vérifiez à nouveau la sélection."
					: "Request declined. Review the selection again.";
				return;
			}
			if ( changed > count )
			{
				feedback.Text = french ? "Résultat invalide. Vérifiez la sélection." : "Invalid result. Check the selection.";
				return;
			}
			feedback.Text = kind switch
			{
				BulkKind.Inbox => french ? $"Invitations retirées de ma boîte · {changed} sur {count}."
					: $"Invitations dismissed · {changed} of {count} reviewed.",
				BulkKind.Outgoing => french ? $"Dossiers dont les demandes ont été annulées · {changed} sur {count}."
					: $"Reports with requests cancelled · {changed} of {count} reviewed.",
				_ => french ? $"Prises en charge libérées · {changed} sur {count} examinées."
					: $"Claims released · {changed} of {count} reviewed."
			};
		}
		IDisposable observer = null;
		var submitted = kind switch
		{
			BulkKind.Inbox => ReportActions.TryConfirmReviewDismissal( token, french, Receive, out observer ),
			BulkKind.Outgoing => ReportActions.TryConfirmReviewCancellation( token, french, Receive, out observer ),
			BulkKind.Claims or BulkKind.HelpClaims or BulkKind.AnsweredClaims or BulkKind.AwaitingClaims =>
				ReportActions.TryConfirmClaimRelease( token, french, Receive, out observer ),
			_ => false
		};
		if ( !ReferenceEquals( guard, bulkGuard ) ) { observer?.Dispose(); return; }
		bulkRead = observer;
		if ( submitted ) return;
		CancelPending();
		feedback.Text = french ? "Demande indisponible. Vérifiez à nouveau la sélection."
			: "Request unavailable. Review the selection again.";
	}

	private void AddBulkReview( string label, BulkKind kind )
	{
		Panel section = null;
		Click( label, () => BeginBulkReview( section, kind ) );
		section = NewSection();
	}

	private void BeginBulkReview( Panel section, BulkKind kind )
	{
		if ( !Owns( section ) ) return;
		var visit = controls;
		var guard = BeginStaffReview( section );
		section.AddChild<Label>().Text = kind switch
		{
			BulkKind.AwaitingClaims => french ? "Vérification des dossiers en attente de réponse…" : "Checking claims awaiting a reply…",
			BulkKind.AnsweredClaims => french ? "Vérification des dossiers avec réponse…" : "Checking answered claims…",
			BulkKind.Claims => french ? "Vérification de mes prises en charge…" : "Checking my claims…",
			BulkKind.HelpClaims => french ? "Vérification des dossiers nécessitant encore de l’aide…" : "Checking claims still needing help…",
			BulkKind.Outgoing => french ? "Vérification des demandes envoyées…" : "Checking outgoing requests…",
			_ => french ? "Vérification des invitations…" : "Checking invitations…"
		};
		Click( section, french ? "Annuler" : "Cancel", CancelPending, confirmation: true );

		void Receive( Guid token, int count )
		{
			if ( !ReferenceEquals( guard, bulkGuard ) || !ReferenceEquals( visit, controls )
				|| !ReferenceEquals( pending, section ) || !attached || !Current() || !Owns( section )
				|| french != French || !CheckBulkReview() ) return;
			if ( count == 0 )
			{
				CancelPending();
				feedback.Text = kind switch
				{
					BulkKind.AwaitingClaims => french ? "Aucun dossier en attente de réponse à libérer." : "No claims awaiting a reply to release.",
					BulkKind.AnsweredClaims => french ? "Aucun dossier avec réponse à libérer." : "No answered claims to release.",
					BulkKind.Claims => french ? "Aucune prise en charge active." : "No active claims.",
					BulkKind.HelpClaims => french ? "Aucun dossier admissible." : "No qualifying help claims.",
					BulkKind.Outgoing => french ? "Aucune demande envoyée en attente." : "No pending outgoing requests.",
					_ => french ? "Aucune invitation en attente." : "No pending invitations."
				};
				return;
			}
			section.DeleteChildren( true );
			if ( !ReferenceEquals( guard, bulkGuard ) || !attached || !Current() || !CheckBulkReview() ) return;
			pendingVersion = new object();
			if ( kind is BulkKind.Claims or BulkKind.HelpClaims or BulkKind.AnsweredClaims or BulkKind.AwaitingClaims )
			{
				var (message, confirm) = kind switch
				{
					BulkKind.AwaitingClaims => (french ? $"Dossiers en attente de réponse à libérer · {count}. Vous gardez les dossiers qui reçoivent une réponse avant confirmation."
						: $"Claims awaiting a reply · {count}. You keep any that receive a reply before confirmation.",
						french ? "Libérer uniquement ces dossiers en attente de réponse" : "Release only these claims still awaiting a reply"),
					BulkKind.AnsweredClaims => (french ? $"Dossiers avec réponse à libérer · {count}. Vous gardez les dossiers en attente de réponse."
						: $"Answered claims to release · {count}. You keep claims awaiting a reply.",
						french ? "Libérer uniquement ces dossiers avec réponse" : "Release only these answered claims"),
					BulkKind.HelpClaims => (french ? $"Dossiers à libérer · {count}. Seuls les dossiers sans réponse nécessitant encore de l’aide seront libérés."
						: $"Claims to release · {count}. Only reviewed claims still needing help without an answer will be released.",
						french ? "Libérer uniquement ces dossiers d’aide" : "Release only these help claims"),
					_ => (french ? $"Prises en charge à libérer · {count}. Les dossiers restent ouverts. Les nouvelles prises en charge sont exclues."
						: $"Claims to release · {count}. Reports stay open. New claims are excluded.",
						french ? "Confirmer la libération" : "Confirm reviewed release")
				};
				section.AddChild<Label>().Text = message;
				Click( section, french ? "Conserver mes prises en charge" : "Keep my claims",
					() => ReportActions.TryAbandonClaimRelease( token ), confirmation: true );
				Click( section, confirm, () => ConfirmBulkReview( section, kind, token, count ), confirmation: true );
			}
			else if ( kind == BulkKind.Outgoing )
			{
				section.AddChild<Label>().Text = french
					? $"Dossiers avec des demandes de deuxième avis à annuler · {count}. Je garde la prise en charge."
					: $"Reports with outgoing second-review requests to cancel · {count}. I keep the claims.";
				Click( section, french ? "Conserver mes demandes" : "Keep outgoing requests",
					() => ReportActions.TryAbandonReviewCancellation( token ), confirmation: true );
				Click( section, french ? "Confirmer l’annulation" : "Confirm cancellation", () =>
				{
					ConfirmBulkReview( section, kind, token, count );
				}, confirmation: true );
			}
			else
			{
				section.AddChild<Label>().Text = french
					? $"Invitations à retirer de ma boîte uniquement · {count}. Les dossiers restent ouverts."
					: $"Invitations to dismiss from my inbox only · {count}. Reports stay open.";
				Click( section, french ? "Conserver mes invitations" : "Keep invitations",
					() => ReportActions.TryAbandonReviewDismissal( token ), confirmation: true );
				Click( section, french ? "Confirmer le retrait" : "Confirm dismissal", () =>
				{
					ConfirmBulkReview( section, kind, token, count );
				}, confirmation: true );
			}
		}

		IDisposable read;
		var sent = kind switch
		{
			BulkKind.AwaitingClaims => ReportActions.TryRequestAwaitingClaimRelease( Receive, out read ),
			BulkKind.AnsweredClaims => ReportActions.TryRequestAnsweredClaimRelease( Receive, out read ),
			BulkKind.Claims => ReportActions.TryRequestClaimRelease( Receive, out read ),
			BulkKind.HelpClaims => ReportActions.TryRequestHelpClaimRelease( Receive, out read ),
			BulkKind.Outgoing => ReportActions.TryRequestReviewCancellation( Receive, out read ),
			_ => ReportActions.TryRequestReviewDismissal( Receive, out read )
		};
		if ( !sent )
		{
			if ( !ReferenceEquals( guard, bulkGuard ) ) return;
			CancelPending();
			feedback.Text = french ? "Vérification indisponible." : "Review unavailable.";
			return;
		}
		if ( ReferenceEquals( guard, bulkGuard ) ) bulkRead = read;
		else read.Dispose();
	}

	private void Confirm( Panel section, string id, string label, Action send, string cancelLabel = null )
	{
		pending = section;
		pendingVersion = new object();
		if ( id != null ) section.AddChild<Label>().Text = $"ID · {id}";
		Click( section, cancelLabel ?? "Cancel / Annuler", CancelPending, confirmation: true );
		Click( section, label, send, confirmation: true );
	}

	private void CancelPending()
	{
		detailVersion = null;
		RetireBulkReview();
		var old = pending;
		pending = null;
		pendingVersion = null;
		if ( old != null && Owns( old ) ) old.DeleteChildren( true );
	}

	private void PrivateResult() => feedback.Text = French
		? "Consultez la réponse privée (F6)." : "Check the private reply (F6).";

	private void InvalidText() => feedback.Text = French
		? "Saisissez de 1 à 240 caractères en texte brut." : "Enter 1–240 plain text characters.";

	private Panel NewSection()
	{
		var section = AddChild<Panel>();
		section.Style.Set( "flex-direction:column; gap:6px; flex-shrink:0;" );
		return section;
	}

	// Each section owns its cursor. Navigation never rebuilds the fields or reads a report.
	private void AddPages( Directory list, string label, int maximum, Func<int, bool, bool> request ) =>
		BindPages( list, NewSection(), label, maximum, request );

	private void BindPages( Directory list, Panel section, string label, int maximum, Func<int, bool, bool> request, bool inline = false )
	{
		var visit = controls;
		var language = french;
		bool SameView() => attached && ReferenceEquals( visit, controls ) && language == French && Current() && Owns( section );

		void Navigate( int page )
		{
			refreshReview?.Invoke();
			if ( SameView() ) ShowPage( page );
		}

		void ShowPage( int page )
		{
			pages[(int)list] = page;
			// Retire all callbacks for this page, including a queued read after navigating back.
			section.DeleteChildren( true );
			section.AddChild<Label>().Text = $"Page {page}";
			Click( section, "Previous / Précédente", () => Navigate( page - 1 ), page == 1 );
			Click( section, "Next / Suivante", () => Navigate( page + 1 ), page == maximum );
			Click( section, label, () =>
			{
				refreshReview?.Invoke();
				if ( !SameView() || pages[(int)list] != page ) return;
				if ( request( page, language ) && !inline && SameView() && pages[(int)list] == page ) PrivateResult();
			} );
		}

		ShowPage( Math.Clamp( pages[(int)list], 1, maximum ) );
	}

	private TextEntry Field( string placeholder )
	{
		var field = AddChild<TextEntry>();
		field.Placeholder = placeholder;
		field.Multiline = false;
		// Retain an extra character so an overlong paste cannot become a valid receipt.
		field.MaxLength = 33;
		field.Style.Set( "background-color:#091521; color:white; padding:10px; flex-shrink:0; pointer-events:all;" );
		return field;
	}

	private static bool ValidId( string id ) =>
		id is { Length: 32 } && Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty;

	private void InvalidId() => feedback.Text = French
		? "Saisissez un ID non nul de 32 chiffres hexadécimaux sans tirets."
		: "Enter a nonzero 32-digit hexadecimal ID without dashes.";

	private void Click( string label, Action activate ) => Click( this, label, activate );

	private void Click( Panel section, string label, Action activate, bool disabled = false, bool confirmation = false )
	{
		var token = controls;
		var version = pendingVersion;
		var button = section.AddChild<Button>();
		button.Disabled = disabled;
		button.Text = label;
		button.Style.Set( "background-color:#245967; color:white; padding:10px; flex-shrink:0; pointer-events:all; cursor:pointer;" );
		button.AddEventListener( "onclick", () =>
		{
			if ( !attached || !ReferenceEquals( controls, token ) || !Application.IsFocused || !button.IsValid() || button.IsDeleting ) return;
			if ( !Current() ) { Detach(); return; }
			RetireInvalidDetails();
			if ( french != French ) { RebuildLanguage(); return; }
			if ( confirmation && (!ReferenceEquals( pending, section ) || !ReferenceEquals( version, pendingVersion )) ) return;
			if ( confirmation && !CheckBulkReview() ) return;
			if ( disabled || button.Disabled || !ReferenceEquals( button.Parent, section )
				|| (!ReferenceEquals( section, this ) && !Owns( section ))
				|| button.AncestorsAndSelf.Any( panel => panel.IsDeleting || !panel.IsVisible || panel.HasClass( "disabled" ) ) )
				return;
			feedback.Text = "";
			// Consume the current confirmation before dispatch, even on double-click or reentry.
			CancelPending();
			if ( !attached || !Current() || pending != null || !ReferenceEquals( controls, token ) || french != French ) return;
			activate();
		} );
	}
}
#endif
