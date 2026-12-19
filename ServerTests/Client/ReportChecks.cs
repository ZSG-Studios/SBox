using DarkRPNext.Client;
using Sandbox.UI;

namespace Sandbox.UI
{
	public partial class Panel
	{
		public bool IsDeleting { get; internal set; }
		public string Tooltip { get; set; }
		public Panel Style => this;
		public PanelStyleSheet StyleSheet { get; } = new();
		// Theme classes (drn-*) style a part; the row class stays its role (guidance, warning…), as before 11f6d8c.
		public void AddClass( string name ) { if ( !name.StartsWith( "drn-", StringComparison.Ordinal ) ) RowClass = name; SetClass( name, true ); }

		// Expose the logical form controls without descending into nested player search or status actions.
		internal Panel DraftScroll => Descendants.Single( node => node.HasClass( "report-scroll" ) );
        internal bool FixedButton( Panel button ) => Descendants.Single( node => node.HasClass( "report-footer" ) ).Descendants.Contains( button ) && ScrollCalls.Count == 0;
        internal IEnumerable<Panel> ReportParts() => Descendants.SelectMany( node => node.HasClass( "report-scroll" ) ? node.Descendants : new[] { node } ).SelectMany( child =>
			child.HasClass( "report-identity" ) || child.HasClass( "report-reason" ) || child.HasClass( "report-footer" )
				? child.Descendants : new[] { child } );
		public void Set( string css ) { }
		public T AddChild<T>() where T : Panel, new()
		{
			var child = new T { Parent = this };
			Descendants = [.. Descendants, child];
			return child;
		}
		public void DeleteChildren(bool immediate = false) => Descendants = [];
	}
	public class Label : Panel
	{
		public bool Selectable;
		public bool Tokenize { get; set; } = true;
		public string Text;
	}
	public sealed class PanelStyleSheet
	{
		internal string Path { get; private set; }
		public void Load( string path ) => Path = path;
	}
	public class Button : Panel
	{
		public string Text { get; set; }
		public string Icon { get; set; }
		// Model the engine's focused key-to-click mapping. Native input still needs MAIN.
		internal void Press( string key )
		{
			if ( InputFocus.Current == this && key is "Enter" or "Space" ) Click();
		}
	}
	public partial class Panel
	{
		public Action Click;
		internal Action ChangeText;
		public void AddEventListener( string name, Action handler )
		{
			if ( name == "onclick" ) Click += handler;
			if ( name == "onchange" ) ChangeText += handler;
		}
	}
}

public sealed partial class GameManager
{
	private readonly List<(string Target,string Reason,bool French)> submissions = [];
	private readonly List<Guid> reportTokens = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportDraft(string target,string reason,bool french,Guid request,bool capture = true)
	{
		reportTokens.Add(request);
		submissions.Add((target,reason,french));
	}
	private readonly List<(string Target,bool French)> subjectReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestMyReportsForPlayer(string account,bool french,bool capture = true) => subjectReads.Add((account,french));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReport(string target,string reason,bool capture = true) => submissions.Add((target,reason,false));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestFrenchReport(string target,string reason,bool capture = true) => submissions.Add((target,reason,true));
	internal static readonly List<bool> LatestReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestLatestOwnReport(bool french,bool capture = true) => LatestReads.Add(french);
	internal static readonly List<(int Page,bool French)> ReceiptReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestOwnOpenReports(int page,bool french,bool capture = true) => ReceiptReads.Add((page,french));
	internal void DeliverDetailsFeedback(Guid recipient,Guid request,string text) => ReceiveReportDetailsFeedback(recipient,request,text);
	internal void DeliverDeskReport(string message,Guid id) => ReceiveReportReply(Connection.Local.Id,message,id);
	internal readonly List<(string Id,bool Release,bool French,Guid Request)> ClaimCalls = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportClaimChange(string id,bool release,bool french,Guid request,bool capture = true) =>
		ClaimCalls.Add((id,release,french,request));
	internal void DeliverClaimChange(Guid recipient,Guid request,bool accepted) =>
		ReceiveReportClaimResult(recipient,request,accepted);
	internal readonly List<(string Id,bool French,Guid Request)> WithdrawalCalls = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestReportWithdrawal(string id,bool french,Guid request,bool capture = true) =>
		WithdrawalCalls.Add((id,french,request));
	internal void DeliverWithdrawal(Guid recipient,Guid request,bool accepted) =>
		ReceiveReportWithdrawalResult(recipient,request,accepted);
	// A private report reply from outside GameManager (TransientReplyChecks covers the reply chip with it).
	internal void DeliverReportReply(Guid recipient,string text) => ReceiveReportReply(recipient,text);
	internal void DeliverOwnStatus(Guid recipient,Guid id,bool available) =>
		ReceiveReportReply(recipient,"Private receipt",ownId:id,canWithdraw:available);
	internal static void CheckReportPanel( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new();
		var manager = Current = new();
		var local = Connection.Local = new( 601 );
		Connection.All = [local];
		const string reason = "private example";
		var before = Log.Messages.Count;
		void Deliver() => manager.ReceiveReportReply( local.Id, reason );
		void Tick() => ((Component.ISceneStage)scene.Report).Start();
		manager.ReceiveReportReply( Guid.NewGuid(), reason );
		check( scene.Report == null, "report for different recipient ignored" );
		Deliver();
		var view = scene.Report;
		view.RenderTree();
		var card = view.Panel.Descendants.Single();
		check( card.ReportParts().OfType<Label>().Single( label => label.Selectable ).Text == reason,
			"private report displayed to recipient" );
		RealTime.NowDouble += 30;
		Tick();
		check( scene.Report == null && view.Panel.Descendants.Length == 0, "private report cleared at expiry" );
		Deliver();
		Application.IsFocused = false;
		Tick();
		Application.IsFocused = true;
		check( scene.Report == null, "private reply dismissed on focus loss" );
		Deliver();
		Input.EscapePressed = true;
		Tick();
		check( scene.Report == null && !Input.EscapePressed, "Escape dismisses private reply" );
		{
			var sameCase = Guid.NewGuid().ToString("N");
			var firstAsk = Guid.NewGuid();
			var nextAsk = Guid.NewGuid();
			var sentAt = manager.ReviewedDetails.Count;
			var decisions = new List<(Guid Request,bool Accepted)>();
			void ObserveDetails(Guid request,bool accepted) => decisions.Add((request,accepted));
			ReportDetailsResult += ObserveDetails;
			try
			{
				RequestReportDetails(sameCase,false,firstAsk);
				RequestReportDetails(sameCase,false,nextAsk);
				check(manager.ReviewedDetails.Skip(sentAt).SequenceEqual([(sameCase,false,firstAsk),(sameCase,false,nextAsk)]),
					"separate requests for one case carry distinct correlation IDs");
				manager.ReceiveReportDetailsFeedback(Guid.NewGuid(),nextAsk,"Report access denied.");
				manager.ReceiveReportDetailsResult(Guid.NewGuid(),nextAsk,false);
				manager.ReceiveReportDetailsFeedback(local.Id,firstAsk,"Report access denied.");
				check(scene.Report == null && decisions.Count == 0,"wrong audience and superseded denial cannot consume the current request");
				manager.ReceiveReportDetailsFeedback(local.Id,nextAsk,"Clarification requested.");
				var confirmation = scene.Report;
				manager.ReceiveReportDetailsFeedback(local.Id,nextAsk,"Report access denied.");
				manager.ReceiveReportDetailsResult(local.Id,nextAsk,true);
				manager.ReceiveReportDetailsResult(local.Id,firstAsk,false);
				manager.ReceiveReportDetailsFeedback(local.Id,firstAsk,"Report access denied.");
				check(confirmation != null && scene.Report == confirmation && decisions.SequenceEqual([(nextAsk,true)]),
					"reverse same-case delivery preserves only the latest confirmation and decision");
				manager.ReceiveReportReply(local.Id,"Clarification request unavailable.");
				var plainReply = scene.Report;
				manager.ReceiveReportDetailsFeedback(local.Id,nextAsk,"Report access denied.");
				manager.ReceiveReportDetailsFeedback(local.Id,firstAsk,"Clarification requested.");
				manager.ReceiveReportDetailsResult(local.Id,nextAsk,false);
				check(plainReply != null && plainReply != confirmation && scene.Report == plainReply && decisions.Count == 1,
					"plain command response survives stale and duplicate reviewed replies");
				plainReply.ForceDestroy();
				var retiredAsk = Guid.NewGuid();
				RequestReportDetails(sameCase,false,retiredAsk);
				var replacement = new Connection(local.SteamId.Value) { Id = local.Id };
				try
				{
					Connection.Local = replacement;
					Connection.All = [replacement];
					manager.ReceiveReportDetailsFeedback(local.Id,retiredAsk,"Report access denied.");
					manager.ReceiveReportDetailsResult(local.Id,retiredAsk,false);
					check(scene.Report == null && decisions.Count == 1,
						"an identical account and ID cannot inherit another connection's pending feedback");
					var freshAsk = Guid.NewGuid();
					RequestReportDetails(sameCase,false,freshAsk);
					manager.RetireReportDetails(retiredAsk,replacement);
					manager.RetireReportDetails(freshAsk,local);
					manager.ReceiveReportDetailsResult(replacement.Id,freshAsk,true);
					check(decisions.SequenceEqual([(nextAsk,true),(freshAsk,true)]),
						"neither the prior request nor the retired owner can cancel the fresh connection's result");
				}
				finally
				{
					Connection.Local = local;
					Connection.All = [local];
				}
				InputFocus.Clear();
			}
			finally { ReportDetailsResult -= ObserveDetails; }
		}
		Deliver();
		Connection.Local = new( 601 );
		Connection.All = [Connection.Local];
		Tick();
		Deliver();
		check( scene.Report == null, "reconnect clears panel and rejects delayed reply" );
		manager.ReceiveReportReply( Connection.Local.Id, reason );
		check( scene.Report != null, "active reconnect receives a fresh report" );
		Connection.All = [];
		Tick();
		check( scene.Report == null, "departed local loses private report" );
		Connection.All = [Connection.Local];
		Current = new();
		manager.ReceiveReportReply( Connection.Local.Id, reason );
		check( scene.Report == null && Log.Messages.Count == before, "retired manager cannot render or log reply" );

		// b2f3168: the report form moved to the Reports rail page (DrnReportsPage.Form.cs). ReportPanel now only shows host
		// replies and report details. The ReportPanel draft-form checks that stood here (fields, limits, player picker,
		// counts, validation, send/cancel focus, refusal and timeout drafts, turnover) are retired: see
		// Docs/QA/CityHelpRetirement.md. These pin the handoff: a new report opens the page form and draws no window.
		int sent = 0;
		var formOpens = DrnReportsPage.FormOpens;
		var requestsBeforeForm = Requests.Count;
		ReportPanel.Open( Current, null, (_,_) => sent++ );
		check( DrnReportsPage.FormOpens == formOpens + 1 && scene.Report == null && sent == 0 && Requests.Count == requestsBeforeForm,
			"a new report opens the Reports page form once, draws no ReportPanel window and sends nothing" );
		DrnReportsPage.RepliesOffered.Clear();
		DrnReportsPage.FormTakesReplies = true;
		Current.ReceiveReportReply( Connection.Local.Id, "Report received. ID " + Guid.NewGuid().ToString( "N" ) );
		check( DrnReportsPage.RepliesOffered.Count == 1 && scene.Report == null,
			"a reply the open form takes is shown there, not in a ReportPanel window" );
		DrnReportsPage.FormTakesReplies = false;
		Current.ReceiveReportReply( Connection.Local.Id, reason );
		check( DrnReportsPage.RepliesOffered.Count == 2 && scene.Report != null,
			"a reply the form doesn't take still opens the ReportPanel reply" );
		scene.Report.ForceDestroy();
		DrnReportsPage.RepliesOffered.Clear();

		// 8490303..951a710: open staff pages take their own replies through DrnStaffReplies (real file) before any overlay.
		var staffCase = Guid.NewGuid();
		var staffSeen = new List<(Guid Id, string Text, string Page)>();
		var older = DrnStaffReplies.Listen( (id, text) => { staffSeen.Add( (id, text, "older") ); return true; } );
		var newer = DrnStaffReplies.Listen( (id, text) => { staffSeen.Add( (id, text, "newer") ); return id == staffCase; } );
		ReportPanel.Open( Current, "Report claimed.", null, staffCase );
		check( scene.Report == null && staffSeen.Count == 1 && staffSeen[0] == (staffCase, "Report claimed.", "newer"),
			"the newest open staff page takes its own reply first and no ReportPanel window opens" );
		staffSeen.Clear();
		ReportPanel.Open( Current, "Report claimed.", null, Guid.NewGuid() );
		check( scene.Report == null && staffSeen.Select( s => s.Page ).SequenceEqual( ["newer", "older"] ),
			"a reply the newest page declines is offered to the next open page" );
		older.Dispose();
		staffSeen.Clear();
		ReportPanel.Open( Current, "Report claimed.", null, Guid.NewGuid() );
		check( scene.Report != null && staffSeen.Select( s => s.Page ).SequenceEqual( ["newer"] ),
			"a closed staff page is no longer offered replies, and an untaken reply opens the ReportPanel window" );
		scene.Report.ForceDestroy();
		staffSeen.Clear();
		check( !DrnStaffReplies.Take( staffCase, "  " ) && staffSeen.Count == 0, "blank replies are never offered to staff pages" );
		newer.Dispose();
		check( !DrnStaffReplies.Take( staffCase, "Report claimed." ) && staffSeen.Count == 0, "with no staff page open nothing takes a reply" );

		var en = LocaleChecks.Read( "en" );
		var fr = LocaleChecks.Read( "fr" );
		var languageBefore = Game.Language;
		Game.Language = new( fr ) { SelectedCode = "fr" };
		InputFocus.Current = InputFocus.Next = null;
		foreach ( var (message, key) in new[] {
			("Report claimed.", "claimed"), ("Already claimed by you.", "mine"),
			("Report already claimed.", "taken"), ("Report not claimed.", "unclaimed"),
			("No report claimed by you on that page.", "emptyPage"), ("Report claim released.", "released"),
			("Vous avez pris en charge ce signalement.", null),
			("Vous ne prenez plus en charge ce signalement.", null), ("Signalement résolu.", null),
			("Reason: Report claimed.", null) } )
		{
			Current.ReceiveReportReply( Connection.Local.Id, message );
			scene.Report.RenderTree();
			var status = scene.Report.Panel.Descendants.Single().ReportParts().OfType<Label>().Single( l => l.Selectable );
			check( !status.Tokenize && status.Text == (key == null ? message : fr["drn.report.staff." + key]),
				"only exact untyped staff replies localize in French" );
		}
		foreach ( var (hostEnglish, hostFrench, displayEnglish, displayFrench) in new[] {
			("Report access denied.", "Accès aux signalements refusé.",
				"An administrator can check your permissions. Filing a report requires no staff permissions. Open the DarkRP menu → View reports → Report a player.",
				"Un administrateur peut vérifier vos droits. Pour signaler un joueur sans droits de modération, ouvrez le menu DarkRP → Signalements → Signaler un joueur."),
			("Report acknowledged.", "Réception du signalement confirmée.",
				"Acknowledgment recorded. This action sends no reply to the reporter.",
				"Accusé de réception enregistré. Cette action n’envoie pas de réponse à l’auteur."),
			("Report already acknowledged.", "Réception du signalement déjà confirmée.",
				"Already acknowledged. This action sent no new reply.",
				"Accusé de réception déjà enregistré. Aucune nouvelle réponse envoyée."),
			("No matching open report.", "Aucun signalement ouvert correspondant.",
				"This does not confirm closure. Check the ID.", // 1a7e19b: no desk list to return to
				"La clôture du dossier n’est pas confirmée. Vérifiez l’ID."),
			("Report status unavailable.", "Statut du signalement indisponible.",
				$"Status unavailable. Check your receipt under {en["drn.report.desk.groupPersonal"]} → {en["drn.report.desk.tabReceipt"]}.",
				$"Statut indisponible. Vérifiez votre reçu dans {fr["drn.report.desk.groupPersonal"]} → {fr["drn.report.desk.tabReceipt"]}.") } )
		foreach ( var useFrench in new[] { false, true } )
		{
			Game.Language = new( useFrench ? fr : en ) { SelectedCode = useFrench ? "fr" : "en" };
			foreach ( var hostStatus in new[] { hostEnglish, hostFrench } )
			foreach ( var candidate in new[] { hostStatus, "Reason: " + hostStatus, hostStatus + " Additional text" } )
			{
				Current.ReceiveReportReply( Connection.Local.Id, candidate );
				scene.Report.RenderTree();
				var renderedStatus = scene.Report.Panel.Descendants.Single().ReportParts().OfType<Label>().Single( l => l.Selectable );
				var expectedStatus = candidate == hostStatus ? (useFrench ? displayFrench : displayEnglish) : candidate;
				check( !renderedStatus.Tokenize && renderedStatus.Text == expectedStatus,
					"only complete status messages receive localized guidance " + Game.Language.SelectedCode + " " + candidate );
			}
		}
		var code = Guid.NewGuid().ToString( "N" );
		var beforeHeadings = ProgressReads.Count;
		Current.ReceiveReportReply( Connection.Local.Id, "Report claimed." );
		var assignmentReceipt = scene.Report;
		assignmentReceipt.RenderTree();
		var assignmentText = assignmentReceipt.Panel.Descendants.Single().ReportParts().OfType<Label>().Single( l => l.Selectable );
		Current.RetireQueue( Guid.NewGuid() );
		check( scene.Report == assignmentReceipt && !string.IsNullOrEmpty( assignmentText.Text ),
			"another recipient's permission change cannot dismiss this staff receipt" );
		Current.RetireQueue( Connection.Local.Id );
		check( scene.Report == null && assignmentText.Text == "" && ProgressReads.Count == beforeHeadings && sent == 0,
			"loss of staff access clears the assignment receipt without another read or send" );
		Game.Language = languageBefore;
	}
}
