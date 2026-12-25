using DarkRPNext;

// Businesses: client API and wire. Every request carries ids, a role id, whole numbers and a request id only;
// the host resolves the actor from Rpc.Caller and checks membership, rank, premises and money itself
// (GameManager.Business.Server.cs). The editor dev session answers from GameManager.Business.Dev.cs.
// UI Commerce (business manager) and UI City (directory, budget) read the events below.
public sealed partial class GameManager
{
#if !SERVER
	private IReadOnlyList<DrnMyBusiness> localBusinesses = Array.Empty<DrnMyBusiness>();
	private IReadOnlyList<DrnBusinessInvite> localInvites = Array.Empty<DrnBusinessInvite>();
	private long lastBusinessNotice;

	/// <summary>Businesses the local player owns or works for, with role and duty. Empty until the host pushes them.</summary>
	internal static IReadOnlyList<DrnMyBusiness> LocalBusinesses => Current?.localBusinesses ?? Array.Empty<DrnMyBusiness>();

	/// <summary>Open invites for the local player.</summary>
	internal static IReadOnlyList<DrnBusinessInvite> LocalBusinessInvites => Current?.localInvites ?? Array.Empty<DrnBusinessInvite>();

	/// <summary>Raised after <see cref="LocalBusinesses"/> or <see cref="LocalBusinessInvites"/> change.</summary>
	internal static event Action LocalBusinessesChanged;

	/// <summary>Outcome of one action: request id, action, refusal (None = done), business id.</summary>
	internal static event Action<Guid, DrnBusinessAction, DrnBusinessRefusal, string> BusinessResultReply;

	/// <summary>The manager screen's data: overview, roles and staff, for one request.</summary>
	internal static event Action<Guid, DrnBusinessOverview, IReadOnlyList<DrnBusinessRoleRow>, IReadOnlyList<DrnBusinessStaffRow>> BusinessOverviewReply;

	/// <summary>The business log, newest first.</summary>
	internal static event Action<Guid, string, IReadOnlyList<DrnBusinessLogRow>> BusinessLogReply;

	/// <summary>Every business in the city, for the City directory and the Jobs page's open positions.</summary>
	internal static event Action<Guid, IReadOnlyList<DrnBusinessDirectoryRow>> BusinessDirectoryReply;

	/// <summary>The city budget, for the City budget page.</summary>
	internal static event Action<Guid, DrnCityBudget> CityBudgetReply;

	/// <summary>The public budget change log, newest first, for the City budget page.</summary>
	internal static event Action<Guid, IReadOnlyList<DrnCityBudgetChange>> CityBudgetLogReply;

	/// <summary>Public pay rows of city departments, for the City budget page.</summary>
	internal static event Action<Guid, IReadOnlyList<DrnCityPayRow>> CityPayReply;

	/// <summary>Founding a business: request id and what it takes (fee, founded and cap, premises in view, types).</summary>
	internal static event Action<Guid, DrnBusinessFoundOptions> BusinessFoundOptionsReply;

	/// <summary>Open positions at every open business (Jobs page): request id and rows.</summary>
	internal static event Action<Guid, IReadOnlyList<DrnBusinessOpeningRow>> BusinessOpeningsReply;

	/// <summary>A business's paid services and fees: (request, business id, rows).</summary>
	internal static event Action<Guid, string, IReadOnlyList<DrnBusinessServiceRow>> BusinessServicesReply;

	/// <summary>Contracts: (request, business id or "" for the caller's own, rows, newest first).</summary>
	internal static event Action<Guid, string, IReadOnlyList<DrnBusinessContractRow>> BusinessContractsReply;

	/// <summary>Job applications: (request, business id or "" for the caller's own, rows, newest first).</summary>
	internal static event Action<Guid, string, IReadOnlyList<DrnBusinessApplicationRow>> BusinessApplicationsReply;
#endif

	// ------------------------------------------------------------------ reads

	/// <summary>Ask for the local player's businesses and invites. Answered by <c>LocalBusinessesChanged</c>; the host also pushes on change.</summary>
	internal static void RequestMyBusinesses() => Current?.RequestBusinessRead( (byte)DrnBusinessAction.Overview, "", Guid.Empty );

	/// <summary>Overview, roles and staff of one business the local player belongs to. Answered by <c>BusinessOverviewReply</c> or a refusal.</summary>
	internal static void RequestBusinessOverview( string business, Guid request )
	{
		if ( request != Guid.Empty && !string.IsNullOrEmpty( business ) ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.Overview, business, request );
	}

	/// <summary>The business log (needs membership). Answered by <c>BusinessLogReply</c> or a refusal.</summary>
	internal static void RequestBusinessLog( string business, Guid request )
	{
		if ( request != Guid.Empty && !string.IsNullOrEmpty( business ) ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.Log, business, request );
	}

	/// <summary>The public directory. Answered by <c>BusinessDirectoryReply</c>.</summary>
	internal static void RequestBusinessDirectory( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.Directory, "", request );
	}

	/// <summary>The city budget (public). Answered by <c>CityBudgetReply</c>.</summary>
	internal static void RequestCityBudget( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.Budget, "", request );
	}

	/// <summary>A business's paid services and current fees (public). Answered by <c>BusinessServicesReply</c> or a refusal.</summary>
	internal static void RequestBusinessServices( string business, Guid request )
	{
		if ( request != Guid.Empty && !string.IsNullOrEmpty( business ) ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.Services, business, request );
	}

	/// <summary>What founding takes, for the building the player is looking at. Answered by <c>BusinessFoundOptionsReply</c>.</summary>
	internal static void RequestBusinessFoundOptions( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.FoundOptions, "", request );
	}

	/// <summary>Open positions: non-head roles with free seats at open businesses. Answered by <c>BusinessOpeningsReply</c>.</summary>
	internal static void RequestBusinessOpenings( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.Openings, "", request );
	}

	/// <summary>Public pay of every city department role (heads included). Answered by <c>CityPayReply</c>.</summary>
	internal static void RequestCityPay( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.CityPay, "", request );
	}

	/// <summary>Public budget changes, newest first, at most 20 (Mayor's changes and no-Mayor default resets). Answered by <c>CityBudgetLogReply</c>.</summary>
	internal static void RequestCityBudgetLog( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.BudgetLog, "", request );
	}

	// ------------------------------------------------------------------ actions (each answered by BusinessResultReply)

	/// <summary>Invite a player (SteamID64) into a role below your own.</summary>
	internal static void RequestBusinessInvite( string business, long player, string role, Guid request ) =>
		Act( DrnBusinessAction.Invite, business, player, role, 0, 0, 0, false, "", request );

	/// <summary>Accept or decline your invite to a business.</summary>
	internal static void RequestBusinessAnswerInvite( string business, bool accept, Guid request ) =>
		Act( accept ? DrnBusinessAction.Accept : DrnBusinessAction.Decline, business, 0, "", 0, 0, 0, false, "", request );

	/// <summary>Fire a member ranked below you.</summary>
	internal static void RequestBusinessFire( string business, long player, Guid request ) =>
		Act( DrnBusinessAction.Fire, business, player, "", 0, 0, 0, false, "", request );

	/// <summary>Leave a business you work for (owners sell or release the building instead).</summary>
	internal static void RequestBusinessQuit( string business, Guid request ) =>
		Act( DrnBusinessAction.Quit, business, 0, "", 0, 0, 0, false, "", request );

	/// <summary>Move a member ranked below you into another role below you.</summary>
	internal static void RequestBusinessSetRole( string business, long player, string role, Guid request ) =>
		Act( DrnBusinessAction.SetRole, business, player, role, 0, 0, 0, false, "", request );

	/// <summary>Set a role's sales cut (0-100 %), wage per pay tick and seats.</summary>
	internal static void RequestBusinessEditRole( string business, string role, int cutPercent, int wage, int seats, Guid request ) =>
		Act( DrnBusinessAction.EditRole, business, 0, role, cutPercent, wage, seats, false, "", request );

	/// <summary>Go on or off duty. On duty needs you at the premises.</summary>
	internal static void RequestBusinessDuty( string business, bool on, Guid request ) =>
		Act( DrnBusinessAction.Duty, business, 0, "", 0, 0, 0, on, "", request );

	/// <summary>Markup (stores you own, within the server's bounds) and open or closed.</summary>
	internal static void RequestBusinessSettings( string business, int markupPercent, bool open, Guid request ) =>
		Act( DrnBusinessAction.Settings, business, 0, "", markupPercent, 0, 0, open, "", request );

	/// <summary>Move money from the business account to your bank (Withdraw permission).</summary>
	internal static void RequestBusinessWithdraw( string business, int amount, Guid request ) =>
		Act( DrnBusinessAction.Withdraw, business, 0, "", amount, 0, 0, false, "", request );

	/// <summary>Move money from your bank into the business account (any member).</summary>
	internal static void RequestBusinessDeposit( string business, int amount, Guid request ) =>
		Act( DrnBusinessAction.Deposit, business, 0, "", amount, 0, 0, false, "", request );

	/// <summary>Found a custom business of a foundable type in the building you are standing in and own. Pays the registration fee.</summary>
	internal static void RequestBusinessRegister( string type, string name, Guid request ) =>
		Act( DrnBusinessAction.Register, type, 0, "", 0, 0, 0, false, name ?? "", request );

	/// <summary>Mayor only: set the sales tax and the funding lines ("business id or group:medical" → amount per tick).</summary>
	internal static void RequestCityBudgetChange( int salesTaxPercent, IEnumerable<DrnCityBudgetLine> lines, Guid request ) =>
		Act( DrnBusinessAction.Budget, "", 0, "", salesTaxPercent, 0, 0, false, DrnBusinessWire.PackLines( lines ?? Array.Empty<DrnCityBudgetLine>() ), request );

	/// <summary>Set a service fee within its MinFee..MaxFee (Prices permission).</summary>
	internal static void RequestBusinessSetFee( string business, string serviceId, int fee, Guid request ) =>
		Act( DrnBusinessAction.SetFee, business, 0, serviceId, fee, 0, 0, false, "", request );

	/// <summary>Mayor only: appoint an online player head of a city department (its rank-0 role). They leave their other
	/// role there if they had one; a sitting head is replaced.</summary>
	internal static void RequestCityAppoint( string business, long player, Guid request ) =>
		Act( DrnBusinessAction.Appoint, business, player, "", 0, 0, 0, false, "", request );

	/// <summary>
	/// Apply for a role at a business, with an optional note (up to 120 characters). The application stays pending for a
	/// day; whoever can hire into it and is online is told. Answered by BusinessResult.
	/// </summary>
	internal static void RequestBusinessApply( string business, string role, Guid request, string note = "" ) =>
		Act( DrnBusinessAction.Apply, business, 0, role, 0, 0, 0, false, note ?? "", request );

	/// <summary>Applications: business "" for the caller's own, or a business id for its applications (needs Hire there).
	/// Answered by BusinessApplicationsReply, or BusinessResult when refused.</summary>
	internal static void RequestBusinessApplications( string business, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.Applications, business ?? "", request );
	}

	/// <summary>A hirer accepts (hires into the applied role) or declines an application. Answered by BusinessResult.</summary>
	internal static void RequestApplicationAnswer( Guid application, bool accept, Guid request ) =>
		Act( accept ? DrnBusinessAction.ApplicationAccept : DrnBusinessAction.ApplicationDecline, "", 0, "", 0, 0, 0, false, application.ToString(), request );

	/// <summary>The applicant withdraws a pending application. Answered by BusinessResult.</summary>
	internal static void RequestApplicationWithdraw( Guid application, Guid request ) =>
		Act( DrnBusinessAction.ApplicationWithdraw, "", 0, "", 0, 0, 0, false, application.ToString(), request );

	/// <summary>
	/// Contracts: <paramref name="business"/> empty for the caller's own (as contractor), or a business id for its contracts
	/// (needs Hire there). Answered by BusinessContractsReply, or BusinessResult when refused.
	/// </summary>
	internal static void RequestBusinessContracts( string business, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBusinessRead( (byte)DrnBusinessAction.Contracts, business ?? "", request );
	}

	/// <summary>Offer an online player a contract: a title (1–60 characters), pay from the business account when done, and
	/// minutes to accept it (5 to 10080). Needs Hire and Withdraw. Answered by BusinessResult.</summary>
	internal static void RequestContractOffer( string business, long player, string title, int pay, int minutes, Guid request ) =>
		Act( DrnBusinessAction.ContractOffer, business, player, "", pay, minutes, 0, false, title ?? "", request );

	/// <summary>The contractor accepts or declines an offer. Answered by BusinessResult.</summary>
	internal static void RequestContractAnswer( Guid contract, bool accept, Guid request ) =>
		Act( accept ? DrnBusinessAction.ContractAccept : DrnBusinessAction.ContractDecline, "", 0, "", 0, 0, 0, false, contract.ToString(), request );

	/// <summary>The business marks an active contract done, which pays the contractor (online) from its account. Needs Hire.</summary>
	internal static void RequestContractDone( Guid contract, Guid request ) =>
		Act( DrnBusinessAction.ContractDone, "", 0, "", 0, 0, 0, false, contract.ToString(), request );

	/// <summary>Cancel an open contract without pay: the contractor, or the business with Hire.</summary>
	internal static void RequestContractCancel( Guid contract, Guid request ) =>
		Act( DrnBusinessAction.ContractCancel, "", 0, "", 0, 0, 0, false, contract.ToString(), request );

	/// <summary>Join a city-owned business's open role (mechanic, driver, courier) without an invite. Answered by BusinessResult.</summary>
	internal static void RequestBusinessJoin( string business, Guid request ) =>
		Act( DrnBusinessAction.Join, business, 0, "", 0, 0, 0, false, "", request );

	/// <summary>Mayor only: dismiss a city department's appointed head.</summary>
	internal static void RequestCityDismiss( string business, Guid request ) =>
		Act( DrnBusinessAction.Dismiss, business, 0, "", 0, 0, 0, false, "", request );

	private static void Act( DrnBusinessAction action, string business, long player, string role, int a, int b, int c, bool flag, string text, Guid request )
	{
		if ( request == Guid.Empty ) return;
		Current?.RequestBusinessAct( (byte)action, business ?? "", player, role ?? "", a, b, c, flag, text ?? "", request );
	}

	[ConCmd( "rp_business_duty", Help = "Go on or off duty at a business you work for: rp_business_duty <business id> <on|off>." )]
	public static void BusinessDutyCommand( string business = "", string state = "on" ) =>
		RequestBusinessDuty( business, state is not ("off" or "0" or "false"), Guid.NewGuid() );

	[ConCmd( "rp_business_accept", Help = "Accept an invite to a business: rp_business_accept <business id>." )]
	public static void BusinessAcceptCommand( string business = "" ) => RequestBusinessAnswerInvite( business, true, Guid.NewGuid() );

	[ConCmd( "rp_business_withdraw", Help = "Withdraw from a business account to your bank: rp_business_withdraw <business id> <amount>." )]
	public static void BusinessWithdrawCommand( string business = "", string amount = "" ) =>
		RequestBusinessWithdraw( business, DrnBusinessRules.ParseAmount( amount ) ?? 0, Guid.NewGuid() );

	// ------------------------------------------------------------------ wire

	[Rpc.Host]
	private void RequestBusinessRead( byte action, string business, Guid request )
	{
#if SERVER
		BusinessReadOnHost( Rpc.Caller, action, business, request );
#else
		DevBusinessRead( Rpc.Caller, action, business, request );
#endif
	}

	[Rpc.Host]
	private void RequestBusinessAct( byte action, string business, long player, string role, int a, int b, int c, bool flag, string text, Guid request )
	{
#if SERVER
		using var screen = ScreenReplies();
		BusinessActOnHost( Rpc.Caller, action, business, player, role, a, b, c, flag, text, request );
#else
		DevBusinessAct( Rpc.Caller, action, business, player, role, a, b, c, flag, text, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessMine( Guid recipient, long notice, string mine, string invites )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || notice <= lastBusinessNotice ) return;
		lastBusinessNotice = notice;
		localBusinesses = DrnBusinessWire.UnpackMine( mine );
		localInvites = (invites ?? "").Split( BusinessInviteSeparator, StringSplitOptions.RemoveEmptyEntries )
			.Select( DrnBusinessWire.UnpackInvite ).Where( x => x is not null ).Select( x => x.Value ).ToArray();
		LocalBusinessesChanged?.Invoke();
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessResult( Guid recipient, Guid request, byte action, byte refusal, string business )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnBusinessAction ), action ) || !Enum.IsDefined( typeof( DrnBusinessRefusal ), refusal ) ) return;
		BusinessResultReply?.Invoke( request, (DrnBusinessAction)action, (DrnBusinessRefusal)refusal, business ?? "" );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessOverview( Guid recipient, Guid request, string overview, string roles, string staff )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty || DrnBusinessWire.UnpackOverview( overview ) is not { } view ) return;
		BusinessOverviewReply?.Invoke( request, view, DrnBusinessWire.UnpackRoles( roles ), DrnBusinessWire.UnpackStaff( staff ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessApplications( Guid recipient, Guid request, string business, string rows )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		BusinessApplicationsReply?.Invoke( request, business ?? "", DrnBusinessWire.UnpackApplications( rows ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessContracts( Guid recipient, Guid request, string business, string rows )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		BusinessContractsReply?.Invoke( request, business ?? "", DrnBusinessWire.UnpackContracts( rows ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessLog( Guid recipient, Guid request, string business, string rows )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		BusinessLogReply?.Invoke( request, business ?? "", DrnBusinessWire.UnpackLog( rows ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessDirectory( Guid recipient, Guid request, string rows )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		BusinessDirectoryReply?.Invoke( request, DrnBusinessWire.UnpackDirectory( rows ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCityBudget( Guid recipient, Guid request, string budget )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty || DrnBusinessWire.UnpackBudget( budget ) is not { } value ) return;
		CityBudgetReply?.Invoke( request, value );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessServices( Guid recipient, Guid request, string business, string rows )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		BusinessServicesReply?.Invoke( request, business ?? "", DrnBusinessWire.UnpackServices( rows ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessFoundOptions( Guid recipient, Guid request, int fee, int founded, int cap, string premises, string premisesName, string types )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		BusinessFoundOptionsReply?.Invoke( request, new DrnBusinessFoundOptions( Math.Max( 0, fee ), Math.Max( 0, founded ), Math.Max( 0, cap ),
			DrnBusinessWire.Text( premises ?? "" ), DrnBusinessWire.Text( premisesName ?? "" ), DrnBusinessWire.UnpackFoundTypes( types ) ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBusinessOpenings( Guid recipient, Guid request, string rows )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		BusinessOpeningsReply?.Invoke( request, DrnBusinessWire.UnpackOpenings( rows ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCityPay( Guid recipient, Guid request, string rows )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		CityPayReply?.Invoke( request, DrnBusinessWire.UnpackPay( rows ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCityBudgetLog( Guid recipient, Guid request, string changes )
	{
#if !SERVER
		if ( !BusinessReplyFor( recipient ) || request == Guid.Empty ) return;
		CityBudgetLogReply?.Invoke( request, DrnBusinessWire.UnpackBudgetLog( changes ) );
#endif
	}

	/// <summary>Invites travel as packed invites separated by this record separator.</summary>
	internal const char BusinessInviteSeparator = '\u001e';

#if !SERVER
	// Joined clients only, plus the editor host in a dev session (see HostIgnoresOwnReplies).
	/// <summary>Business texts (refusals, groups, staffing, log rows, contract states) read the player's language: drn_business.json.</summary>
	private static readonly bool businessPhrases = HookBusinessPhrases();

	private static bool HookBusinessPhrases()
	{
		DrnBusinessText.Phrase = key => Game.Language?.GetPhrase( key );
		return true;
	}

	private bool BusinessReplyFor( Guid recipient ) =>
		recipient != Guid.Empty && !HostIgnoresOwnReplies && HasLocalRecipient( recipient );

	// Editor dev session (GameManager.Business.Dev.cs).
	partial void DevBusinessRead( Connection caller, byte action, string business, Guid request );
	partial void DevBusinessAct( Connection caller, byte action, string business, long player, string role, int a, int b, int c, bool flag, string text, Guid request );
#endif
}
