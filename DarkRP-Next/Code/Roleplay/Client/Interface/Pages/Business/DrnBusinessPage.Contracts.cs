using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Contracts (UI-Plan section 26, Business 5180e42). A business with Hire lists its contracts
/// (<c>RequestBusinessContracts(business)</c>), offers an online player one paid job (<c>RequestContractOffer</c>, needs Hire
/// and Withdraw), marks an accepted one done, which pays from the account (<c>RequestContractDone</c>), or cancels it. A
/// contractor sees their own offers and contracts (<c>RequestBusinessContracts("")</c>) above the page and accepts, declines
/// or cancels (<c>RequestContractAnswer</c>, <c>RequestContractCancel</c>). Every action answers through
/// <c>BusinessResultReply</c>; the host checks permission, funds, caps and the deadline.
/// </summary>
public partial class DrnBusinessPage
{
	private List<DrnBusinessContractRow> contracts = new();
	private Load contractsState = Load.Idle;
	private Guid contractsRequest;
	private double contractsSince;

	private List<DrnBusinessContractRow> myContracts = new();
	private Guid myContractsRequest;

	private long offerAccount;
	private string offerTitle = "";
	private string offerPay = "";
	private string offerMinutes = "60";
	private Guid confirmCancelContract;

	private static readonly IReadOnlyList<DrnTabs.Tab> OfferTimeTabs = new List<DrnTabs.Tab>
	{
		new( "60", "1 hour" ),
		new( "1440", "1 day" ),
		new( "10080", "7 days" ),
	};

	private bool ShowsContracts => Can( DrnBusinessPermission.Hire );
	private bool CanOfferContracts => Can( DrnBusinessPermission.Hire ) && Can( DrnBusinessPermission.Withdraw );

	private int OpenContracts => contracts.Count( c => DrnContractRules.Open( c.State ) );

	// The contractor's own rows worth showing: open ones, plus anything settled in the last day.
	private IReadOnlyList<DrnBusinessContractRow> MyContractRows
	{
		get
		{
			var dayAgo = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 86400;
			return myContracts.Where( c => DrnContractRules.Open( c.State ) || c.Deadline >= dayAgo )
				.OrderByDescending( c => c.State == DrnContractState.Offered ).ThenByDescending( c => DrnContractRules.Open( c.State ) )
				.ThenBy( c => c.Deadline ).ToList();
		}
	}

	private int? OfferPayValue => DrnBusinessRules.ParseAmount( offerPay );

	private int? OfferMinutesValue =>
		int.TryParse( offerMinutes, NumberStyles.None, CultureInfo.InvariantCulture, out var m ) && m is >= DrnContractRules.MinMinutes and <= DrnContractRules.MaxMinutes
			? m : null;

	private string OfferTitleClean => DrnContractRules.CleanTitle( offerTitle );

	private bool CanSendOffer => !Busy && OfferTarget != null && OfferTitleClean is not null && OfferPayValue is > 0 && OfferMinutesValue is not null;

	private Candidate OfferTarget => offerAccount == 0 ? null
		: candidates.FirstOrDefault( c => c.Account == offerAccount && CurrentContractor( c ) );

	private bool CurrentContractor( Candidate who )
	{
		if ( section != Section.Contracts || !CanOfferContracts || Connection.Local is not { } local
			|| staff.Any( s => s.Account == who.Account ) || !who.Name.Contains( filter?.Trim() ?? "", StringComparison.OrdinalIgnoreCase ) ) return false;
#if !SERVER
		if ( who.Account == DevCandidate && DrnDevSession.Active ) return true;
#endif
		return Connection.All.Any( player => player is not null && player != local && (long)player.SteamId.Value == who.Account );
	}

	private void SelectContractor( string business, Candidate who )
	{
		if ( Busy || business != businessId || !candidates.Contains( who ) || !CurrentContractor( who ) ) return;
		offerAccount = offerAccount == who.Account ? 0 : who.Account;
	}

	private static string ContractIcon( DrnContractState state ) => state switch
	{
		DrnContractState.Offered => "mail",
		DrnContractState.Active => "assignment",
		DrnContractState.Done => "paid",
		_ => "assignment_late",
	};

	private static DrnBadge.Tone ContractTone( DrnContractState state ) => state switch
	{
		DrnContractState.Active => DrnBadge.Tone.Accent,
		DrnContractState.Done => DrnBadge.Tone.Success,
		DrnContractState.Offered => DrnBadge.Tone.Warning,
		_ => DrnBadge.Tone.Neutral,
	};

	private static string DeadlineText( DrnBusinessContractRow row )
	{
		if ( !DrnContractRules.Open( row.State ) || row.Deadline <= 0 ) return null;
		var left = row.Deadline - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		if ( left <= 0 ) return "Deadline passed";
		var time = DrnFormat.Duration( left );
		return row.State == DrnContractState.Offered ? $"Answer within {time}" : $"Due in {time}";
	}

	private static string ContractDetail( DrnBusinessContractRow row, bool forContractor )
	{
		var parts = new List<string> { forContractor ? row.BusinessName : row.ContractorName, DrnFormat.Money( row.Pay ) };
		if ( DeadlineText( row ) is { } due ) parts.Add( due );
		return string.Join( " · ", parts.Where( p => !string.IsNullOrWhiteSpace( p ) ) );
	}

	// ------------------------------------------------------------------ reads

	private void LoadContracts()
	{
		if ( string.IsNullOrEmpty( businessId ) || !ShowsContracts ) return;
		Subscribe();
		contractsRequest = Guid.NewGuid();
		contractsSince = RealTime.NowDouble;
		contractsState = Load.Loading;
		switch ( DrnDevPageState.For( "business.contracts" ) )
		{
			case DrnDevPageState.Forced.Loading: return;
			case DrnDevPageState.Forced.Error: contractsState = Load.Failed; return;
		}
#if !SERVER
		GameManager.RequestBusinessContracts( businessId, contractsRequest );
#endif
	}

	private void LoadMyContracts()
	{
		Subscribe();
		myContractsRequest = Guid.NewGuid();
#if !SERVER
		GameManager.RequestBusinessContracts( "", myContractsRequest );
#endif
	}

	private void ReceiveContracts( Guid request, string business, IReadOnlyList<DrnBusinessContractRow> rows )
	{
		if ( request == myContractsRequest && string.IsNullOrEmpty( business ) )
		{
			myContractsRequest = Guid.Empty;
			myContracts = rows?.ToList() ?? new();
			return;
		}
		if ( request != contractsRequest || business != businessId ) return;
		contractsState = Load.Ready;
		contracts = (rows ?? Array.Empty<DrnBusinessContractRow>())
			.OrderByDescending( c => DrnContractRules.Open( c.State ) ).ThenBy( c => c.Deadline ).ToList();
	}

	private void ReceiveContractsRefusal( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		if ( refusal == DrnBusinessRefusal.None ) return;
		if ( request == contractsRequest && contractsState == Load.Loading ) contractsState = Load.Failed;
		if ( request == myContractsRequest ) myContractsRequest = Guid.Empty;
	}

	// ------------------------------------------------------------------ actions

	private void SendContractOffer( string business, Candidate shown )
	{
		if ( business != businessId || shown == null || shown != OfferTarget || !CanSendOffer ) return;
#if !SERVER
		GameManager.RequestContractOffer( business, shown.Account, OfferTitleClean, OfferPayValue.Value, OfferMinutesValue.Value,
			Begin( DrnBusinessAction.ContractOffer ) );
#endif
	}

	private void AnswerContract( DrnBusinessContractRow row, bool accept )
	{
		if ( Busy ) return;
#if !SERVER
		GameManager.RequestContractAnswer( row.Id, accept, Begin( accept ? DrnBusinessAction.ContractAccept : DrnBusinessAction.ContractDecline ) );
#endif
	}

	private void MarkContractDone( DrnBusinessContractRow row )
	{
		if ( Busy ) return;
#if !SERVER
		GameManager.RequestContractDone( row.Id, Begin( DrnBusinessAction.ContractDone ) );
#endif
	}

	private void CancelContract( DrnBusinessContractRow row )
	{
		if ( Busy ) return;
		confirmCancelContract = Guid.Empty;
#if !SERVER
		GameManager.RequestContractCancel( row.Id, Begin( DrnBusinessAction.ContractCancel ) );
#endif
	}

	private static bool IsContractAction( DrnBusinessAction action ) =>
		action is DrnBusinessAction.ContractOffer or DrnBusinessAction.ContractAccept or DrnBusinessAction.ContractDecline
			or DrnBusinessAction.ContractDone or DrnBusinessAction.ContractCancel;

	// After a settled contract action: clear the form and read both lists again.
	private void ContractsChanged( DrnBusinessAction action )
	{
		if ( action == DrnBusinessAction.ContractOffer ) { offerAccount = 0; offerTitle = ""; offerPay = ""; }
		LoadMyContracts();
		if ( section == Section.Contracts ) LoadContracts();
	}

	private static string ContractDone( DrnBusinessAction action ) => action switch
	{
		DrnBusinessAction.ContractOffer => "Contract offered.",
		DrnBusinessAction.ContractAccept => "Contract accepted. Get it done before the deadline.",
		DrnBusinessAction.ContractDecline => "Contract declined.",
		DrnBusinessAction.ContractDone => "Contract marked done and paid.",
		DrnBusinessAction.ContractCancel => "Contract cancelled.",
		_ => null,
	};

	// ------------------------------------------------------------------ frame

	private void TickContracts( double now )
	{
		if ( offerAccount != 0 && OfferTarget == null ) offerAccount = 0;
		if ( DrnDevPageState.For( "business.contracts" ) == DrnDevPageState.Forced.Loading ) contractsSince = now;
		if ( contractsState == Load.Loading && now - contractsSince > ReplySeconds ) contractsState = Load.Failed;
	}

	private int HashContracts()
	{
		var hash = new HashCode();
		hash.Add( contractsState );
		foreach ( var c in contracts ) hash.Add( c );
		foreach ( var c in myContracts ) hash.Add( c );
		if ( section == Section.Contracts ) foreach ( var candidate in candidates ) hash.Add( candidate );
		hash.Add( offerAccount );
		hash.Add( offerTitle );
		hash.Add( offerPay );
		hash.Add( offerMinutes );
		hash.Add( confirmCancelContract );
		// Deadlines count down by the minute.
		hash.Add( (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60) );
		return hash.ToHashCode();
	}
}
