using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Business page: the business manager for owners, managers and employees (Docs/Business-Plan.md section 1).
/// Reads <c>GameManager.LocalBusinesses</c> and invites, then <c>RequestBusinessOverview</c> (overview, roles, staff) and
/// <c>RequestBusinessLog</c> for the chosen business. Every action goes through Business's <c>RequestBusiness*</c> calls
/// and is answered by <c>BusinessResultReply</c>; controls show only where <c>MyPermissions</c> and the role rank allow,
/// and the host checks both again.
/// </summary>
public partial class DrnBusinessPage
{
	private enum Section { Overview, Staff, Care, Stock, Services, Contracts, Settings, Log }
	private enum Load { Idle, Loading, Ready, Failed }
	private sealed record Candidate( long Account, string Name, string Detail );

	private const double ReplySeconds = 6;
#if !SERVER
	// The editor dev session's stand-in player (GameManager.Business.Dev DevBizEmployee / DevPaymentRecipient).
	private const long DevCandidate = 1000000000000003;
#endif

	private string businessId;
	private Section section = Section.Overview;

	private DrnBusinessOverview? overview;
	private List<DrnBusinessRoleRow> roles = new();
	private List<DrnBusinessStaffRow> staff = new();
	private Load overviewState = Load.Idle;
	private string overviewProblem;
	private Guid overviewRequest;
	private double overviewSince;

	private List<DrnBusinessLogRow> log = new();
	private Load logState = Load.Idle;
	private int devRevision = DrnDevPageState.Revision;
	private Guid logRequest;
	private double logSince;

	private Guid pending;
	private DrnBusinessAction pendingAction;
	private double pendingSince;

	private string amount = "";
	private bool confirmQuit;
	private long chosenMember;
	private bool confirmFire;
	private string filter = "";
	private readonly List<Candidate> candidates = new();
	private long hireAccount;
	private string hireRole;
	private string editRole;
	private string cutText = "", wageText = "", seatsText = "";
	private bool openDraft;
	private string markupText = "";
	private List<DrnBusinessServiceRow> services = new();
	private Guid servicesRequest;
	private string editService;
	private string feeText = "";

	private bool started;
	private bool myRequested;
	private double myRequestedAt;

	public DrnBusinessPage() => AddClass( "drn-business-page" );

	// ------------------------------------------------------------------ data

#if !SERVER
	private static IReadOnlyList<DrnMyBusiness> Mine => GameManager.LocalBusinesses;
	private static IReadOnlyList<DrnBusinessInvite> Invites => GameManager.LocalBusinessInvites;
#else
	private static IReadOnlyList<DrnMyBusiness> Mine => Array.Empty<DrnMyBusiness>();
	private static IReadOnlyList<DrnBusinessInvite> Invites => Array.Empty<DrnBusinessInvite>();
#endif

	private bool Busy => pending != Guid.Empty;

	private static DrnDevPageState.Forced ForcedPage => DrnDevPageState.For( "business" );

	private DrnPage.Status PageState =>
		ForcedPage == DrnDevPageState.Forced.Loading ? DrnPage.Status.Loading
		: ForcedPage == DrnDevPageState.Forced.Error ? DrnPage.Status.Error
		: Connection.Local is null || GameManager.Current is null ? DrnPage.Status.Error
		: Mine.Count == 0 && Invites.Count == 0 && !CanOfferFounding && myRequested && RealTime.NowDouble - myRequestedAt < 2 ? DrnPage.Status.Loading
		: Mine.Count == 0 && Invites.Count == 0 && !CanOfferFounding && MyContractRows.Count == 0 ? DrnPage.Status.Empty
		: DrnPage.Status.Ready;

	private string StateTitle => PageState switch
	{
		DrnPage.Status.Error when ForcedPage == DrnDevPageState.Forced.Error => "Business didn't load",
		DrnPage.Status.Error => "Not connected",
		DrnPage.Status.Empty => "No business yet",
		_ => null,
	};

	private string StateDetail => PageState switch
	{
		DrnPage.Status.Error when ForcedPage == DrnDevPageState.Forced.Error => "The server didn't answer.",
		DrnPage.Status.Error => "Join a server to manage a business.",
		DrnPage.Status.Empty => "Buy a business building, or accept an invite. Open positions are on the Jobs page.",
		_ => null,
	};

	private string Subtitle => overview is { } o
		? $"{o.Name} · {MyRoleName}"
		: Mine.Count > 0 ? "Your businesses" : null;

	private IReadOnlyList<DrnTabs.Tab> BusinessTabs =>
		Mine.Select( b => new DrnTabs.Tab( b.Id, b.Name, b.Owner ? "workspace_premium" : "work" ) ).ToList();

	private string SectionId => section.ToString();

	// Offers to this player sit on Overview only; with no business of their own there are no tabs, so they always show.
	private bool ShowMyContracts => MyContractRows.Count > 0 && (overview is null || section == Section.Overview);

	private IReadOnlyList<DrnTabs.Tab> SectionTabs
	{
		get
		{
			var tabs = new List<DrnTabs.Tab>
			{
				new( nameof( Section.Overview ), "Overview", "dashboard" ),
				new( nameof( Section.Staff ), "Staff", "groups", Badge: PendingApplications > 0 ? $"{PendingApplications} applied" : null, Count: staff.Count ),
			};
			if ( ShowsCare ) tabs.Add( new( nameof( Section.Care ), "Care", "emergency", Count: EmsCalls.Count > 0 ? EmsCalls.Count : null ) );
			if ( overview?.Group == DrnBusinessGroup.Store && (Can( DrnBusinessPermission.Stock ) || Can( DrnBusinessPermission.Prices )) )
				tabs.Add( new( nameof( Section.Stock ), "Stock", "inventory_2" ) );
			if ( services.Count > 0 ) tabs.Add( new( nameof( Section.Services ), "Services", "medical_services" ) );
			if ( ShowsContracts ) tabs.Add( new( nameof( Section.Contracts ), "Contracts", "assignment", Count: OpenContracts > 0 ? OpenContracts : null ) );
			if ( Can( DrnBusinessPermission.Settings ) ) tabs.Add( new( nameof( Section.Settings ), "Settings", "tune" ) );
			tabs.Add( new( nameof( Section.Log ), "Log", "receipt_long" ) );
			return tabs;
		}
	}

	private static readonly IReadOnlyList<DrnTabs.Tab> OpenTabs = new List<DrnTabs.Tab>
	{
		new( "open", "Open", "door_open" ),
		new( "closed", "Closed", "door_front" ),
	};

	private IReadOnlyList<DrnTabs.Tab> MarkupTabs
	{
		get
		{
			var max = overview?.MarkupMax ?? DrnStoreRules.DefaultOwnerMax;
			return new[] { 0, 10, 25, 50, 75, 100, 150, 200 }.Where( x => x <= max ).Append( max ).Distinct()
				.Select( x => new DrnTabs.Tab( x.ToString( CultureInfo.InvariantCulture ), $"{x}%" ) ).ToList();
		}
	}

	private bool Can( DrnBusinessPermission permission ) =>
		overview is { } o && DrnBusinessRules.Has( o.MyPermissions, permission );

	private bool IsOwner => Mine.FirstOrDefault( b => b.Id == businessId ).Owner;

	private int MyRank
	{
		get
		{
			if ( overview is not { } o ) return int.MaxValue;
			if ( IsOwner ) return DrnBusinessRules.OwnerRank;
			var role = roles.FirstOrDefault( r => r.Id == o.MyRole );
			return role.Id is null ? int.MaxValue : role.Rank;
		}
	}

	private string MyRoleName
	{
		get
		{
			if ( overview is not { } o ) return "";
			var role = roles.FirstOrDefault( r => r.Id == o.MyRole );
			return role.Name ?? Mine.FirstOrDefault( b => b.Id == businessId ).RoleName ?? "";
		}
	}

	private string MyCut
	{
		get
		{
			if ( overview is not { } o ) return null;
			var role = roles.FirstOrDefault( r => r.Id == o.MyRole );
			if ( role.Id is null || (role.CutPercent == 0 && role.Wage == 0) ) return null;
			return string.Join( " · ", new[]
			{
				role.CutPercent > 0 ? $"{role.CutPercent}% of each sale" : null,
				role.Wage > 0 ? $"{DrnFormat.Money( role.Wage )} wage" : null
			}.Where( x => x != null ) );
		}
	}

	// Shown when the last pay tick skipped a wage. The owner, who can fix it, is told how.
	private string WageWarningText => IsOwner || Can( DrnBusinessPermission.Withdraw )
		? "The last pay tick skipped a wage: the account couldn't cover it. Deposit below to pay staff next tick."
		: "The last pay tick skipped a wage: the business account couldn't cover it.";

	// Who is serving right now, by name (the overview's on-duty count, spelled out from the staff rows).
	private string OnDutyNames
	{
		get
		{
			var names = staff.Where( s => s.OnDuty ).Select( s => s.Name ).ToList();
			if ( names.Count == 0 ) return overview is { Staffing: DrnBusinessStaffing.Npc } ? "Nobody: the clerk serves" : "Nobody";
			return names.Count <= 4 ? string.Join( ", ", names ) : $"{string.Join( ", ", names.Take( 3 ) )} and {names.Count - 3} more";
		}
	}

	private static string AboutLine( DrnBusinessOverview o )
	{
		var owner = o.CityOwned ? "Owned by the city" : string.IsNullOrWhiteSpace( o.OwnerName ) ? null : $"Owned by {o.OwnerName}";
		return string.Join( " · ", new[] { o.Type, DrnBusinessText.Group( o.Group ), owner }.Where( x => !string.IsNullOrWhiteSpace( x ) ) );
	}

	private static string StaffingIcon( DrnBusinessStaffing staffing ) => staffing switch
	{
		DrnBusinessStaffing.Staff => "groups",
		DrnBusinessStaffing.Npc => "support_agent",
		DrnBusinessStaffing.Grace => "schedule",
		_ => "door_front",
	};

	private static string InviteDetail( DrnBusinessInvite invite )
	{
		var left = invite.ExpiresUnixSeconds - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var from = string.IsNullOrWhiteSpace( invite.FromName ) ? null : $"From {invite.FromName}";
		var expires = left > 0 ? $"Expires in {DrnFormat.Duration( left )}" : "Expired";
		return string.Join( " · ", new[] { from, expires }.Where( x => x != null ) );
	}

	// ------------------------------------------------------------------ staff and roles

	private string RoleName( string id ) => roles.FirstOrDefault( r => r.Id == id ).Name ?? id;

	private string MemberDetail( DrnBusinessStaffRow member ) => RoleName( member.RoleId );

	private int RankOf( string roleId ) => roles.FirstOrDefault( r => r.Id == roleId ) is { Id: not null } r ? r.Rank : int.MaxValue;

	// A member below you, when you can fire or move them.
	private bool CanManage( DrnBusinessStaffRow member ) =>
		member.Account != MyAccount && DrnBusinessRules.Outranks( MyRank, RankOf( member.RoleId ) )
		&& (Can( DrnBusinessPermission.Fire ) || Can( DrnBusinessPermission.Hire ));

	private static long MyAccount => (long)(Connection.Local?.SteamId.Value ?? 0);

	private DrnBusinessStaffRow? ChosenMember =>
		chosenMember == 0 ? null : staff.FirstOrDefault( s => s.Account == chosenMember ) is { Name: not null } m && CanManage( m ) ? m : null;

	private IReadOnlyList<DrnTabs.Tab> AssignableRoles =>
		roles.Where( r => DrnBusinessRules.Outranks( MyRank, r.Rank ) )
			.Select( r => new DrnTabs.Tab( r.Id, r.Name, Disabled: r.Seats > 0 && r.Filled >= r.Seats, Badge: r.Seats > 0 ? $"{r.Filled}/{r.Seats}" : null ) )
			.ToList();

	private static string RoleDetail( DrnBusinessRoleRow role )
	{
		var parts = new List<string>();
		parts.Add( role.CutPercent > 0 ? $"{role.CutPercent}% cut" : "No cut" );
		parts.Add( role.Wage > 0 ? $"{DrnFormat.Money( role.Wage )} wage" : "No wage" );
		parts.Add( role.Seats > 0 ? $"{role.Filled} of {role.Seats} seats" : DrnFormat.Count( role.Filled, "member", "members" ) );
		return string.Join( " · ", parts );
	}

	private bool CanEditRole( DrnBusinessRoleRow role ) =>
		Can( DrnBusinessPermission.Roles ) && DrnBusinessRules.Outranks( MyRank, role.Rank );

	private DrnBusinessRoleRow? EditedRole =>
		editRole is null ? null : roles.FirstOrDefault( r => r.Id == editRole ) is { Id: not null } r && CanEditRole( r ) ? r : null;

	private (int Cut, int Wage, int Seats)? RoleEdit
	{
		get
		{
			if ( EditedRole is not { } role ) return null;
			if ( !int.TryParse( cutText, NumberStyles.None, CultureInfo.InvariantCulture, out var cut ) || cut > 100 ) return null;
			if ( !int.TryParse( wageText, NumberStyles.None, CultureInfo.InvariantCulture, out var wage ) || wage > DrnBusinessRules.MaxAmount ) return null;
			if ( !int.TryParse( seatsText, NumberStyles.None, CultureInfo.InvariantCulture, out var seats ) || seats > DrnBusinessRules.MaxSeats
				|| seats < role.Filled ) return null;
			return (cut, wage, seats);
		}
	}

	private IReadOnlyList<Candidate> Candidates
	{
		get
		{
			var term = filter?.Trim() ?? "";
			return candidates.Where( c => staff.All( s => s.Account != c.Account ) )
				.Where( c => term.Length == 0 || c.Name.Contains( term, StringComparison.OrdinalIgnoreCase ) ).ToList();
		}
	}

	private void ScanCandidates()
	{
		candidates.Clear();
		var local = Connection.Local;
		foreach ( var player in Connection.All )
		{
			if ( player is null || player == local || player.SteamId.Value == 0 ) continue;
			var job = PlayerData.For( player )?.PublicJobLabel;
			candidates.Add( new( (long)player.SteamId.Value, player.DisplayName ?? "Player", string.IsNullOrWhiteSpace( job ) ? null : job ) );
		}
#if !SERVER
		if ( DrnDevSession.Active ) candidates.Add( new( DevCandidate, "Test applicant", "Editor dev session" ) );
#endif
	}

	// ------------------------------------------------------------------ settings

	private int? Markup =>
		overview is not { } o || o.Group != DrnBusinessGroup.Store ? overview?.MarkupPercent
		: int.TryParse( markupText, NumberStyles.None, CultureInfo.InvariantCulture, out var value ) && value <= o.MarkupMax ? value : null;

	private bool SettingsChanged => overview is { } o && (openDraft != o.Open || Markup != o.MarkupPercent);

	private void ResetDrafts()
	{
		if ( overview is not { } o ) return;
		openDraft = o.Open;
		markupText = o.MarkupPercent.ToString( CultureInfo.InvariantCulture );
	}

	// ------------------------------------------------------------------ log

	private static string LogIcon( DrnBusinessLogKind kind ) => kind switch
	{
		DrnBusinessLogKind.Sale or DrnBusinessLogKind.NpcSale => "sell",
		DrnBusinessLogKind.Service => "medical_services",
		DrnBusinessLogKind.Cut or DrnBusinessLogKind.Wage => "payments",
		DrnBusinessLogKind.WageSkipped or DrnBusinessLogKind.FundingSkipped => "warning",
		DrnBusinessLogKind.Funding => "account_balance",
		DrnBusinessLogKind.Withdraw => "north",
		DrnBusinessLogKind.Deposit => "south",
		DrnBusinessLogKind.Wholesale => "inventory_2",
		DrnBusinessLogKind.Tax or DrnBusinessLogKind.Registration => "receipt",
		DrnBusinessLogKind.Hired => "person_add",
		DrnBusinessLogKind.Fired or DrnBusinessLogKind.Quit => "person_remove",
		DrnBusinessLogKind.RoleChanged or DrnBusinessLogKind.RoleEdited => "manage_accounts",
		DrnBusinessLogKind.Settings or DrnBusinessLogKind.Budget => "tune",
		DrnBusinessLogKind.OnDuty => "badge",
		DrnBusinessLogKind.OffDuty => "logout",
		DrnBusinessLogKind.Founded or DrnBusinessLogKind.OwnerChanged => "workspace_premium",
		_ => "history",
	};

	private static string LogDetail( DrnBusinessLogRow row )
	{
		var when = DrnFormat.Ago( row.UnixSeconds );
		if ( when == "just now" ) when = "Just now";
		return string.Join( " · ", new[] { row.ActorName, DrnMoney.InText( row.Detail ), when }.Where( x => !string.IsNullOrWhiteSpace( x ) ) );
	}

	// ------------------------------------------------------------------ navigation

	private void ChooseBusiness( string id )
	{
		if ( id == businessId || Busy ) return;
		businessId = id;
		section = Section.Overview;
		ClearBusiness();
		LoadOverview();
	}

	private void ChooseSection( string id )
	{
		if ( !Enum.TryParse<Section>( id, out var next ) || next == section ) return;
		section = next;
		confirmQuit = confirmFire = false;
		confirmCancelContract = Guid.Empty;
		if ( section == Section.Log ) LoadLog();
		if ( section is Section.Staff or Section.Contracts ) ScanCandidates();
		if ( section == Section.Staff ) LoadApplications();
		if ( section == Section.Contracts ) LoadContracts();
		if ( section == Section.Settings ) ResetDrafts();
	}

	private void ChooseMember( DrnBusinessStaffRow member )
	{
		chosenMember = chosenMember == member.Account ? 0 : member.Account;
		confirmFire = false;
	}

	private void ChooseRole( DrnBusinessRoleRow role )
	{
		if ( editRole == role.Id ) { editRole = null; return; }
		editRole = role.Id;
		cutText = role.CutPercent.ToString( CultureInfo.InvariantCulture );
		wageText = role.Wage.ToString( CultureInfo.InvariantCulture );
		seatsText = role.Seats.ToString( CultureInfo.InvariantCulture );
	}

	private void ClearBusiness()
	{
		overview = null;
		roles = new();
		staff = new();
		log = new();
		logState = Load.Idle;
		services = new();
		editService = null;
		overviewState = Load.Idle;
		chosenMember = 0;
		editRole = null;
		hireAccount = 0;
		hireRole = null;
		confirmQuit = confirmFire = false;
		amount = "";
		contracts = new();
		contractsState = Load.Idle;
		applications = new();
		applicationsState = Load.Idle;
		offerAccount = 0;
		confirmCancelContract = Guid.Empty;
	}

	// The player's Refresh or Retry.
	private void Refresh()
	{
		RequestMine();
		LoadOverview();
		LoadMyContracts();
		LoadApplications();
		LoadFoundOptions();
		if ( section == Section.Log ) LoadLog();
		if ( section is Section.Staff or Section.Contracts ) ScanCandidates();
		if ( section == Section.Contracts ) LoadContracts();
	}

	private void RequestMine()
	{
		Subscribe();
		myRequested = true;
		myRequestedAt = RealTime.NowDouble;
#if !SERVER
		GameManager.RequestMyBusinesses();
#endif
	}

	private void LoadOverview()
	{
		if ( string.IsNullOrEmpty( businessId ) ) return;
		Subscribe();
		overviewRequest = Guid.NewGuid();
		overviewSince = RealTime.NowDouble;
		overviewState = Load.Loading;
		overviewProblem = null;
		switch ( DrnDevPageState.For( "business.overview" ) )
		{
			case DrnDevPageState.Forced.Loading: return;
			case DrnDevPageState.Forced.Error: overviewState = Load.Failed; overviewProblem = "The server didn't answer."; return;
		}
#if !SERVER
		GameManager.RequestBusinessOverview( businessId, overviewRequest );
#endif
		LoadServices();
	}

	private void LoadLog()
	{
		if ( string.IsNullOrEmpty( businessId ) ) return;
		Subscribe();
		logRequest = Guid.NewGuid();
		logSince = RealTime.NowDouble;
		logState = Load.Loading;
		switch ( DrnDevPageState.For( "business.log" ) )
		{
			case DrnDevPageState.Forced.Loading: return;
			case DrnDevPageState.Forced.Error: logState = Load.Failed; return;
		}
#if !SERVER
		GameManager.RequestBusinessLog( businessId, logRequest );
#endif
	}

	// Keep the chosen business when it is still ours; else the first one.
	private void SyncChoice()
	{
		if ( Mine.Count == 0 )
		{
			if ( businessId != null ) { businessId = null; ClearBusiness(); }
			return;
		}
		if ( businessId != null && Mine.Any( b => b.Id == businessId ) ) return;
		businessId = Mine[0].Id;
		section = Section.Overview;
		ClearBusiness();
		LoadOverview();
	}

	// ------------------------------------------------------------------ actions

	private Guid Begin( DrnBusinessAction action )
	{
		Subscribe();
		pending = Guid.NewGuid();
		pendingAction = action;
		pendingSince = RealTime.NowDouble;
		return pending;
	}

	private int? Amount => DrnBusinessRules.ParseAmount( amount );

	private void ToggleDuty()
	{
		if ( Busy || overview is not { } o ) return;
#if !SERVER
		GameManager.RequestBusinessDuty( businessId, !o.MyOnDuty, Begin( DrnBusinessAction.Duty ) );
#endif
	}

	private void Deposit()
	{
		if ( Busy || Amount is not { } value ) return;
#if !SERVER
		GameManager.RequestBusinessDeposit( businessId, value, Begin( DrnBusinessAction.Deposit ) );
#endif
	}

	private void Withdraw()
	{
		if ( Busy || Amount is not { } value ) return;
#if !SERVER
		GameManager.RequestBusinessWithdraw( businessId, value, Begin( DrnBusinessAction.Withdraw ) );
#endif
	}

	private void Quit()
	{
		if ( Busy ) return;
		if ( !confirmQuit ) return;
		confirmQuit = false;
#if !SERVER
		GameManager.RequestBusinessQuit( businessId, Begin( DrnBusinessAction.Quit ) );
#endif
	}

	private void AnswerInvite( DrnBusinessInvite invite, bool accept )
	{
		if ( Busy ) return;
#if !SERVER
		GameManager.RequestBusinessAnswerInvite( invite.BusinessId, accept, Begin( accept ? DrnBusinessAction.Accept : DrnBusinessAction.Decline ) );
#endif
	}

	private void SetRole( DrnBusinessStaffRow member, string role )
	{
		if ( Busy || role == member.RoleId ) return;
#if !SERVER
		GameManager.RequestBusinessSetRole( businessId, member.Account, role, Begin( DrnBusinessAction.SetRole ) );
#endif
	}

	private void Fire( DrnBusinessStaffRow member )
	{
		if ( Busy ) return;
		if ( !confirmFire ) return;
		confirmFire = false;
#if !SERVER
		GameManager.RequestBusinessFire( businessId, member.Account, Begin( DrnBusinessAction.Fire ) );
#endif
	}

	private void Invite()
	{
		if ( Busy || hireAccount == 0 || string.IsNullOrEmpty( hireRole ) ) return;
#if !SERVER
		GameManager.RequestBusinessInvite( businessId, hireAccount, hireRole, Begin( DrnBusinessAction.Invite ) );
#endif
	}

	private void SaveRole()
	{
		if ( Busy || EditedRole is not { } role || RoleEdit is not { } edit ) return;
#if !SERVER
		GameManager.RequestBusinessEditRole( businessId, role.Id, edit.Cut, edit.Wage, edit.Seats, Begin( DrnBusinessAction.EditRole ) );
#endif
	}

	private void SaveSettings()
	{
		if ( Busy || Markup is not { } markup ) return;
#if !SERVER
		GameManager.RequestBusinessSettings( businessId, markup, openDraft, Begin( DrnBusinessAction.Settings ) );
#endif
	}

	private static string Done( DrnBusinessAction action ) => action switch
	{
		DrnBusinessAction.Duty => "Duty changed.",
		DrnBusinessAction.Deposit => "Deposited into the business account.",
		DrnBusinessAction.Withdraw => "Withdrawn to your bank.",
		DrnBusinessAction.Quit => "You left the business.",
		DrnBusinessAction.Accept => "Welcome aboard.",
		DrnBusinessAction.Decline => "Invite declined.",
		DrnBusinessAction.SetRole => "Role changed.",
		DrnBusinessAction.Fire => "Fired.",
		DrnBusinessAction.Invite => "Invite sent.",
		DrnBusinessAction.EditRole => "Role saved.",
		DrnBusinessAction.Settings => "Settings saved.",
		DrnBusinessAction.SetFee => "Fee saved.",
		DrnBusinessAction.Register => "Business founded.",
		_ => ContractDone( action ) ?? ApplicationDone( action ) ?? "Done.",
	};

	// ------------------------------------------------------------------ services and fees

	private void LoadServices()
	{
		if ( string.IsNullOrEmpty( businessId ) ) return;
		Subscribe();
		servicesRequest = Guid.NewGuid();
#if !SERVER
		GameManager.RequestBusinessServices( businessId, servicesRequest );
#endif
	}

	private void ReceiveServices( Guid request, string business, IReadOnlyList<DrnBusinessServiceRow> rows )
	{
		if ( request != servicesRequest || business != businessId ) return;
		services = rows.ToList();
		if ( section == Section.Services && services.Count == 0 ) section = Section.Overview;
	}

	private DrnBusinessServiceRow? EditedService =>
		editService is null || !Can( DrnBusinessPermission.Prices ) ? null
		: services.FirstOrDefault( s => s.Id == editService ) is { Id: not null } s ? s : null;

	private int? Fee =>
		EditedService is { } s && DrnBusinessRules.ParseAmount( feeText ) is { } fee && fee >= s.MinFee && fee <= s.MaxFee ? fee : null;

	private void ChooseService( DrnBusinessServiceRow service )
	{
		if ( editService == service.Id ) { editService = null; return; }
		editService = service.Id;
		feeText = service.Fee.ToString( CultureInfo.InvariantCulture );
	}

	private void SaveFee()
	{
		if ( Busy || EditedService is not { } service || Fee is not { } fee ) return;
#if !SERVER
		GameManager.RequestBusinessSetFee( businessId, service.Id, fee, Begin( DrnBusinessAction.SetFee ) );
#endif
	}

	// ------------------------------------------------------------------ replies

	private void ReceiveResult( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		if ( request != pending ) return;
		pending = Guid.Empty;
		DrnNotify.Show( refusal != DrnBusinessRefusal.None ? DrnNotifyKind.Warning
				: action is DrnBusinessAction.Deposit or DrnBusinessAction.Withdraw ? DrnNotifyKind.Money : DrnNotifyKind.Success,
			refusal == DrnBusinessRefusal.None ? Done( action ) : DrnBusinessText.Reason( refusal ), key: "business-action" );
		if ( refusal != DrnBusinessRefusal.None ) return;
		if ( action is DrnBusinessAction.Deposit or DrnBusinessAction.Withdraw ) amount = "";
		if ( action == DrnBusinessAction.Fire ) chosenMember = 0;
		if ( action == DrnBusinessAction.Invite ) hireAccount = 0;
		if ( action == DrnBusinessAction.EditRole ) editRole = null;
		if ( action == DrnBusinessAction.SetFee ) editService = null;
		if ( action == DrnBusinessAction.Register ) Founded( business );
		if ( action == DrnBusinessAction.Accept && !string.IsNullOrEmpty( business ) ) { businessId = business; ClearBusiness(); }
		if ( IsContractAction( action ) ) ContractsChanged( action );
		if ( IsApplicationAction( action ) ) LoadApplications();
		RequestMine();
		LoadOverview();
		if ( section == Section.Log ) LoadLog();
	}

	private void ReceiveOverview( Guid request, DrnBusinessOverview view, IReadOnlyList<DrnBusinessRoleRow> roleRows, IReadOnlyList<DrnBusinessStaffRow> staffRows )
	{
		if ( request != overviewRequest || view.Id != businessId ) return;
		overviewState = Load.Ready;
		var first = overview is null;
		overview = view;
		roles = roleRows.OrderBy( r => r.Rank ).ToList();
		staff = staffRows.OrderBy( s => RankOf( s.RoleId ) ).ThenByDescending( s => s.OnDuty ).ThenBy( s => s.Name, StringComparer.OrdinalIgnoreCase ).ToList();
		if ( first || section != Section.Settings ) ResetDrafts();
		if ( section == Section.Settings && !Can( DrnBusinessPermission.Settings ) ) section = Section.Overview;
		if ( first ) LoadApplications();
	}

	private void ReceiveLog( Guid request, string business, IReadOnlyList<DrnBusinessLogRow> rows )
	{
		if ( request != logRequest || business != businessId ) return;
		logState = Load.Ready;
		log = rows.ToList();
	}

	// A refused read (overview or log) comes back as a result with the read's request id.
	private void ReceiveReadRefusal( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		if ( refusal == DrnBusinessRefusal.None ) return;
		if ( request == overviewRequest && overviewState == Load.Loading )
		{
			overviewState = Load.Failed;
			overviewProblem = DrnBusinessText.Reason( refusal );
		}
		if ( request == logRequest && logState == Load.Loading ) logState = Load.Failed;
		// The host paces reads: ask again, or the founding card would stay as it was.
		if ( request == foundRequest && refusal == DrnBusinessRefusal.Busy ) foundRetryAt = RealTime.NowDouble + 0.5;
	}

	// Gaining or losing a business changes what founding offers.
	private void ReceiveMine()
	{
		SyncChoice();
		if ( foundFor != OwnedKey ) LoadFoundOptions();
	}

	// ------------------------------------------------------------------ frame

	public override void Tick()
	{
		base.Tick();
		if ( !started && GameManager.Current is not null && Connection.Local is not null )
		{
			started = true;
			RequestMine();
			LoadFoundOptions();
			LoadMyContracts();
			SyncChoice();
		}
		if ( foundRetryAt > 0 && RealTime.NowDouble >= foundRetryAt ) LoadFoundOptions();
		TickCare();
		TickContracts( RealTime.NowDouble );
		TickApplications( RealTime.NowDouble );
		if ( started && devRevision != DrnDevPageState.Revision )
		{
			devRevision = DrnDevPageState.Revision;
			Refresh();
		}
		var now = RealTime.NowDouble;
		if ( DrnDevPageState.For( "business.overview" ) == DrnDevPageState.Forced.Loading ) overviewSince = now;
		if ( DrnDevPageState.For( "business.log" ) == DrnDevPageState.Forced.Loading ) logSince = now;
		if ( overviewState == Load.Loading && now - overviewSince > ReplySeconds )
		{
			overviewState = Load.Failed;
			overviewProblem = "The server didn't answer.";
		}
		if ( logState == Load.Loading && now - logSince > ReplySeconds ) logState = Load.Failed;
		if ( Busy && now - pendingSince > ReplySeconds )
		{
			pending = Guid.Empty;
			DrnNotify.Show( DrnNotifyKind.Error, "No answer from the server. Refresh before trying again.", key: "business-action" );
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( PageState );
		hash.Add( businessId );
		hash.Add( section );
		hash.Add( overview );
		hash.Add( overviewState );
		hash.Add( logState );
		hash.Add( pending );
		hash.Add( amount );
		hash.Add( confirmQuit );
		hash.Add( confirmFire );
		hash.Add( chosenMember );
		hash.Add( filter );
		hash.Add( hireAccount );
		hash.Add( hireRole );
		hash.Add( editRole );
		hash.Add( cutText );
		hash.Add( wageText );
		hash.Add( seatsText );
		hash.Add( openDraft );
		hash.Add( markupText );
		hash.Add( editService );
		hash.Add( founding );
		HashCare( ref hash );
		hash.Add( foundOptions );
		hash.Add( foundType );
		hash.Add( foundName );
		hash.Add( feeText );
		foreach ( var s in services ) hash.Add( s );
		hash.Add( candidates.Count );
		hash.Add( HashContracts() );
		hash.Add( HashApplications() );
		foreach ( var b in Mine ) hash.Add( b );
		foreach ( var i in Invites ) hash.Add( i );
		foreach ( var r in roles ) hash.Add( r );
		foreach ( var s in staff ) hash.Add( s );
		hash.Add( log.Count );
		if ( log.Count > 0 ) hash.Add( log[0] );
		// Invite countdowns and "ago" times move once a minute.
		hash.Add( (long)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60) );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		UnsubscribeCare();
		base.OnDeleted();
	}

#if !SERVER
	private bool subscribed;
#endif

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.BusinessResultReply += ReceiveResult;
		GameManager.BusinessResultReply += ReceiveReadRefusal;
		GameManager.BusinessOverviewReply += ReceiveOverview;
		GameManager.BusinessLogReply += ReceiveLog;
		GameManager.BusinessServicesReply += ReceiveServices;
		GameManager.BusinessFoundOptionsReply += ReceiveFoundOptions;
		GameManager.LocalBusinessesChanged += ReceiveMine;
		GameManager.BusinessContractsReply += ReceiveContracts;
		GameManager.BusinessResultReply += ReceiveContractsRefusal;
		GameManager.BusinessApplicationsReply += ReceiveApplications;
		GameManager.BusinessResultReply += ReceiveApplicationsRefusal;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.BusinessResultReply -= ReceiveResult;
		GameManager.BusinessResultReply -= ReceiveReadRefusal;
		GameManager.BusinessOverviewReply -= ReceiveOverview;
		GameManager.BusinessLogReply -= ReceiveLog;
		GameManager.BusinessServicesReply -= ReceiveServices;
		GameManager.BusinessFoundOptionsReply -= ReceiveFoundOptions;
		GameManager.LocalBusinessesChanged -= ReceiveMine;
		GameManager.BusinessContractsReply -= ReceiveContracts;
		GameManager.BusinessResultReply -= ReceiveContractsRefusal;
		GameManager.BusinessApplicationsReply -= ReceiveApplications;
		GameManager.BusinessResultReply -= ReceiveApplicationsRefusal;
#endif
	}
}
