using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The City page's Budget tab: the treasury, the sales tax and the funding paid each pay tick to businesses
/// and groups (Business's public RequestCityBudget). Read-only for everyone; the elected Mayor (the host says so with
/// CanEdit) can edit the tax and funding, sent as one RequestCityBudgetChange that the host checks again.</summary>
public partial class DrnCityPage
{
	private const string BudgetTab = "budget";
	private static readonly DrnBusinessGroup[] FundableGroups = { DrnBusinessGroup.Medical, DrnBusinessGroup.Service, DrnBusinessGroup.Government };

	private enum BudgetLoad { NotRead, Loading, Ready, Error }

	private BudgetLoad budgetLoad = BudgetLoad.NotRead;
	private DrnCityBudget budget;
	private Guid budgetToken, budgetDirectoryToken, budgetSaveToken;
	private RealTimeSince sinceBudget, sinceBudgetSave;
	private bool budgetEditing;
	private string taxDraft = "";
	/// <summary>Target → typed amount, in the order the editor shows them.</summary>
	private readonly List<(string Target, string Name)> budgetTargets = new();
	private readonly Dictionary<string, string> fundingDrafts = new();
	private string budgetNote;
	private bool budgetNoteFailed;

	private void OpenBudget()
	{
		if ( budgetLoad is BudgetLoad.NotRead or BudgetLoad.Error ) RequestBudget();
	}

	private void RequestBudget()
	{
		if ( !Connected() ) { budgetLoad = BudgetLoad.Error; Changed(); return; }
		budgetLoad = BudgetLoad.Loading;
		budgetToken = Guid.NewGuid();
		sinceBudget = 0;
		AskBudget( budgetToken );
		Changed();
	}

	private void ReceiveBudget( Guid token, DrnCityBudget reply )
	{
#if !SERVER
		if ( DevHeld ) return;
#endif
		if ( token != budgetToken ) return;
		budgetToken = Guid.Empty;
		budget = reply;
		budgetLoad = BudgetLoad.Ready;
		// The Mayor left office while editing: back to the read-only view.
		if ( !reply.CanEdit ) budgetEditing = false;
		// The change log follows the budget, so the two reads never share the host's pacing window.
		_ = RequestBudgetLogSoon();
		Changed();
	}

	// ---- public change log ----

	private enum LogLoad { Loading, Ready, Error }

	private LogLoad budgetLogLoad = LogLoad.Loading;
	private IReadOnlyList<DrnCityBudgetChange> budgetLog = Array.Empty<DrnCityBudgetChange>();
	private Guid budgetLogToken;
	private RealTimeSince sinceBudgetLog;

	private async System.Threading.Tasks.Task RequestBudgetLogSoon()
	{
		await GameTask.DelaySeconds( 0.3f );
		if ( !this.IsValid() || IsDeleting ) return;
		RequestBudgetLog();
	}

	private void RequestBudgetLog()
	{
		if ( !Connected() ) { budgetLogLoad = LogLoad.Error; Changed(); return; }
		if ( budgetLog.Count == 0 ) budgetLogLoad = LogLoad.Loading;
		budgetLogToken = Guid.NewGuid();
		sinceBudgetLog = 0;
		AskBudgetLog( budgetLogToken );
		Changed();
	}

	private void ReceiveBudgetLog( Guid token, IReadOnlyList<DrnCityBudgetChange> rows )
	{
#if !SERVER
		if ( DevHeld ) return;
#endif
		if ( token != budgetLogToken ) return;
		budgetLogToken = Guid.Empty;
		budgetLog = rows ?? Array.Empty<DrnCityBudgetChange>();
		budgetLogLoad = LogLoad.Ready;
		// Public pay comes last in the chain, again a moment later for the host's pacing.
		_ = RequestPaySoon();
		Changed();
	}

	private static string ChangeTitle( DrnCityBudgetChange change ) =>
		change.Mayor == 0 || change.IsDefault ? "Default budget restored"
		: string.IsNullOrWhiteSpace( change.MayorName ) ? "Mayor changed the budget" : $"{change.MayorName} changed the budget";

	/// <summary>What changed, in one line: the tax, then each funding line, then when.</summary>
	private static string ChangeDetail( DrnCityBudgetChange change )
	{
		var parts = new List<string>();
		if ( change.TaxBefore != change.TaxAfter ) parts.Add( $"Sales tax {change.TaxBefore} → {change.TaxAfter} %" );
		foreach ( var line in change.Lines ?? Array.Empty<DrnCityBudgetLineChange>() )
			parts.Add( $"{line.Name} {DrnFormat.Money( line.Before )} → {DrnFormat.Money( line.After )}" );
		if ( parts.Count == 0 ) parts.Add( "No amounts changed" );
		parts.Add( Ago( change.UnixSeconds ) );
		return string.Join( " · ", parts );
	}

	private static string Ago( long unixSeconds )
	{
		var seconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - unixSeconds;
		return seconds < 60 ? "just now" : $"{DrnFormat.Duration( seconds - seconds % 60 )} ago";
	}

	private string BudgetLogStateTitle() => budgetLogLoad switch
	{
		LogLoad.Loading => "Loading changes…",
		LogLoad.Error => "Changes couldn't load",
		_ => "No changes yet",
	};

	private void TickBudget()
	{
		TickPay();
		if ( budgetToken != Guid.Empty && sinceBudget > ReplyTimeout )
		{
			budgetToken = Guid.Empty;
			budgetLoad = BudgetLoad.Error;
			Changed();
		}
		if ( budgetSaveToken != Guid.Empty && sinceBudgetSave > ReplyTimeout )
		{
			budgetSaveToken = Guid.Empty;
			SetBudgetNote( "The server didn't answer. Your changes weren't saved.", true );
		}
		if ( budgetDirectoryToken != Guid.Empty && sinceBudget > ReplyTimeout ) budgetDirectoryToken = Guid.Empty;
		if ( budgetLogToken != Guid.Empty && sinceBudgetLog > ReplyTimeout )
		{
			budgetLogToken = Guid.Empty;
			// A refresh that times out keeps the rows it has.
			if ( budgetLog.Count == 0 ) budgetLogLoad = LogLoad.Error;
			Changed();
		}
	}

	// ---- editing (Mayor only; the host checks again) ----

	private void StartBudgetEdit()
	{
		if ( !budget.CanEdit ) return;
		budgetEditing = true;
		budgetNote = null;
		taxDraft = budget.SalesTaxPercent.ToString( CultureInfo.InvariantCulture );
		fundingDrafts.Clear();
		budgetTargets.Clear();
		foreach ( var line in budget.Lines ?? Array.Empty<DrnCityBudgetLine>() )
		{
			AddTarget( line.Target, line.Name );
			fundingDrafts[line.Target] = line.PerTick.ToString( CultureInfo.InvariantCulture );
		}
		foreach ( var group in FundableGroups ) AddTarget( DrnBusinessRules.GroupPrefix + GroupId( group ), $"All {GroupLabel( group ).ToLowerInvariant()}" );
		// Businesses that can be funded come from the directory (stores live on their own sales).
		if ( Connected() )
		{
			budgetDirectoryToken = Guid.NewGuid();
			sinceBudget = 0;
			AskDirectory( budgetDirectoryToken );
		}
		Changed();
	}

	private void ReceiveBudgetTargets( IReadOnlyList<DrnBusinessDirectoryRow> rows )
	{
		budgetDirectoryToken = Guid.Empty;
		if ( !budgetEditing ) return;
		foreach ( var row in (rows ?? Array.Empty<DrnBusinessDirectoryRow>()).Where( r => r.Group != DrnBusinessGroup.Store )
			.OrderBy( r => r.Group ).ThenBy( r => r.Name, StringComparer.OrdinalIgnoreCase ) )
			AddTarget( row.Id, row.Name );
		// Places reuse the same answer when that tab has nothing yet.
		if ( placesLoad is PlacesLoad.NotRead && rows is not null ) { places = rows; placesLoad = PlacesLoad.Ready; sincePlacesReply = 0; }
		Changed();
	}

	private void AddTarget( string target, string name )
	{
		if ( string.IsNullOrEmpty( target ) || budgetTargets.Any( t => t.Target == target ) ) return;
		budgetTargets.Add( (target, string.IsNullOrWhiteSpace( name ) ? target : name) );
	}

	private void CancelBudgetEdit()
	{
		budgetEditing = false;
		budgetNote = null;
		Changed();
	}

	private void EditTax( string text ) { taxDraft = text ?? ""; budgetNote = null; Changed(); }

	private void EditFunding( string target, string text ) { fundingDrafts[target] = text ?? ""; budgetNote = null; Changed(); }

	private static int? Whole( string text ) =>
		string.IsNullOrWhiteSpace( text ) ? 0 :
		int.TryParse( text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value ) ? value : null;

	private string TaxError() => Whole( taxDraft ) is { } tax && tax >= budget.TaxMin && tax <= budget.TaxMax
		? null : $"Between {budget.TaxMin} and {budget.TaxMax} %";

	private string FundingError( string target ) =>
		Whole( fundingDrafts.GetValueOrDefault( target ) ) is { } amount && amount >= 0 && amount <= budget.LineMax( target )
			? null : $"Up to {DrnFormat.Money( budget.LineMax( target ) )}";

	private bool BudgetValid() => TaxError() is null && budgetTargets.All( t => FundingError( t.Target ) is null );

	private void SaveBudget()
	{
		if ( !budget.CanEdit || budgetSaveToken != Guid.Empty || !BudgetValid() ) return;
		if ( !Connected() ) { SetBudgetNote( "Not sent. You're not connected to the city right now.", true ); return; }
		var lines = budgetTargets
			.Select( t => new DrnCityBudgetLine( t.Target, t.Name, Whole( fundingDrafts.GetValueOrDefault( t.Target ) ) ?? 0 ) )
			.Where( l => l.PerTick > 0 )
			.ToArray();
		budgetSaveToken = Guid.NewGuid();
		sinceBudgetSave = 0;
		budgetNote = null;
		SendBudget( Whole( taxDraft ) ?? 0, lines, budgetSaveToken );
		Changed();
	}

	private void ReceiveBusinessResult( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		if ( TakeDismissResult( request, refusal ) ) return;
		if ( TakeAppointResult( request, refusal ) ) return;
		if ( request == Guid.Empty || request != budgetSaveToken ) return;
		budgetSaveToken = Guid.Empty;
		if ( refusal == DrnBusinessRefusal.None )
		{
			budgetEditing = false;
			SetBudgetNote( "Budget saved. It applies from the next pay.", false );
			RequestBudget();
			return;
		}
		SetBudgetNote( DrnBusinessText.Reason( refusal ), true );
	}

	private void SetBudgetNote( string text, bool failed )
	{
		budgetNote = text;
		budgetNoteFailed = failed;
		Changed();
	}

	// ---- display ----

	private string TreasuryValue() => budget.Treasury < 0 ? "Unavailable" : DrnFormat.Money( budget.Treasury );

	private string MayorValue() => budget.Mayor == 0 ? "No Mayor" : string.IsNullOrWhiteSpace( budget.MayorName ) ? "Mayor" : budget.MayorName;

	private string MayorLabel() => budget.IsDefault ? "Default budget" : "Mayor";

	private string IntervalLabel() => budget.IntervalSeconds > 0 ? $"Per pay, every {DrnFormat.Duration( budget.IntervalSeconds )}" : "Per pay";

	/// <summary>Amount text for a line: funding is per pay; the rewards line is a daily cap.</summary>
	private static string LineAmount( DrnCityBudgetLine line ) =>
		line.Target == DrnBusinessRules.RewardsLine ? $"{DrnFormat.Money( line.PerTick )} a day" : DrnFormat.Money( line.PerTick );

	private long FundingTotal() => (budget.Lines ?? Array.Empty<DrnCityBudgetLine>()).Where( l => DrnBusinessRules.IsFundingLine( l.Target ) ).Sum( l => (long)l.PerTick );

	private static bool IsSalary( string target ) => DrnBusinessRules.TryWageLine( target, out _, out _ );

	private static string LineIcon( string target ) =>
		IsSalary( target ) ? "badge" :
		target == DrnBusinessRules.RewardsLine ? "emoji_events" :
		!target.StartsWith( DrnBusinessRules.GroupPrefix, StringComparison.Ordinal ) ? "business"
		: Enum.TryParse<DrnBusinessGroup>( target[DrnBusinessRules.GroupPrefix.Length..], true, out var group ) ? GroupIcon( group ) : "groups";

	private static string LineDetail( string target ) =>
		IsSalary( target ) ? "Wage per pay" :
		target == DrnBusinessRules.RewardsLine ? "Daily cap on prize and event rewards, not paid by funding" :
		target.StartsWith( DrnBusinessRules.GroupPrefix, StringComparison.Ordinal ) ? "Shared across the group" : null;

	private DrnPage.Status BudgetState() => budgetLoad switch
	{
		BudgetLoad.Ready => DrnPage.Status.Ready,
		BudgetLoad.Error => DrnPage.Status.Error,
		_ => DrnPage.Status.Loading,
	};

	private string BudgetStateTitle() => budgetLoad == BudgetLoad.Error ? "The budget couldn't load" : "Loading the budget…";

	private string BudgetStateDetail() => budgetLoad != BudgetLoad.Error ? null
		: Connected() ? "The server didn't answer." : "You're not connected to the city right now.";
}
