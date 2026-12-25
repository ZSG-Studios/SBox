using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DarkRPNext;

// Businesses: shared types, reason codes, the wire format and the pure rules both the dedicated host
// (GameManager.Business.Server.cs) and the editor dev session (GameManager.Business.Dev.cs) use.
// Nothing here touches Sandbox, so offline suites can compile it as it is.

/// <summary>The business group a type belongs to.</summary>
public enum DrnBusinessGroup : byte { Store = 1, Medical = 2, Service = 3, Government = 4 }

/// <summary>What a role may do. The owner (rank 0) holds every permission.</summary>
[Flags]
public enum DrnBusinessPermission : int
{
	None = 0,
	/// <summary>Sell at the counter or a shelf; a sale earns the role's cut.</summary>
	Sell = 1,
	/// <summary>Perform services (treat, revive, repair, fares); a service earns the role's cut.</summary>
	Serve = 2,
	/// <summary>Buy stock wholesale from the business account.</summary>
	Stock = 4,
	/// <summary>Set product prices and service fees.</summary>
	Prices = 8,
	/// <summary>Invite players into roles of a lower rank than one's own.</summary>
	Hire = 16,
	/// <summary>Fire members of a lower rank than one's own.</summary>
	Fire = 32,
	/// <summary>Change cut, wage and seats of roles of a lower rank than one's own.</summary>
	Roles = 64,
	/// <summary>Markup and open or closed.</summary>
	Settings = 128,
	/// <summary>Withdraw from the business account to one's own bank.</summary>
	Withdraw = 256,
	/// <summary>See the account balance, today's sales and the money log.</summary>
	ViewAccount = 512,
	/// <summary>Place and edit the props of the business interior (inside its site), and edit colleagues' props there.</summary>
	Build = 1024,
	All = Sell | Serve | Stock | Prices | Hire | Fire | Roles | Settings | Withdraw | ViewAccount | Build
}

/// <summary>Why the host refused a business request. Sent as a byte; the client shows <see cref="DrnBusinessText.Reason"/>.</summary>
public enum DrnBusinessRefusal : byte
{
	None = 0,
	/// <summary>Profiles, storage or the business ledger are unavailable right now.</summary>
	Unavailable = 1,
	/// <summary>Businesses are switched off on this server.</summary>
	Disabled = 2,
	/// <summary>No such business.</summary>
	NoBusiness = 3,
	/// <summary>The actor is not the owner or an employee of this business.</summary>
	NotMember = 4,
	/// <summary>The actor's role lacks the permission, or the target ranks at or above the actor.</summary>
	NoPermission = 5,
	/// <summary>Not a whole positive amount, or out of range.</summary>
	InvalidAmount = 6,
	/// <summary>The business account cannot cover it.</summary>
	NotEnoughFunds = 7,
	/// <summary>The player's bank (or cash and bank) cannot cover it.</summary>
	NotEnoughMoney = 8,
	/// <summary>Every seat of that role is taken.</summary>
	RoleFull = 9,
	/// <summary>The player already works for this business, or for another at the per-player cap.</summary>
	AlreadyEmployed = 10,
	/// <summary>No open invite for this player and business.</summary>
	NoInvite = 11,
	/// <summary>The other player is not online.</summary>
	NotOnline = 12,
	/// <summary>Going on duty needs the player at the premises (or with a service vehicle).</summary>
	NotAtPremises = 13,
	/// <summary>No such role, or that role can't be given (the owner role).</summary>
	InvalidRole = 14,
	/// <summary>A setting outside its bounds (markup, cut, wage, seats, tax, funding).</summary>
	OutOfBounds = 15,
	/// <summary>The per-player cap on founded businesses is reached.</summary>
	OverCap = 16,
	/// <summary>That business type can't be founded by players.</summary>
	NotAllowedType = 17,
	/// <summary>Founding needs a building the founder owns that isn't already a business.</summary>
	NotPropertyOwner = 18,
	/// <summary>City-owned: only the Mayor (or the appointed head) can do this.</summary>
	CityOwned = 19,
	/// <summary>Too many requests, or another money action is still being written.</summary>
	Busy = 20,
	/// <summary>Not on duty.</summary>
	NotOnDuty = 21,
	/// <summary>Only the elected Mayor can change the city budget.</summary>
	NotMayor = 22,
	/// <summary>Name empty, too long, or already used.</summary>
	InvalidName = 23,
	/// <summary>The business is closed.</summary>
	Closed = 24,
	/// <summary>The business has no premises to go on duty at yet.</summary>
	NoPremises = 25
}

/// <summary>What a business result answers.</summary>
public enum DrnBusinessAction : byte
{
	Overview = 0, Invite = 1, Accept = 2, Decline = 3, Fire = 4, SetRole = 5, EditRole = 6, Duty = 7,
	Settings = 8, Withdraw = 9, Deposit = 10, Register = 11, Budget = 12, Log = 13, Directory = 14, Quit = 15, BudgetLog = 16, CityPay = 17, Appoint = 18, Dismiss = 19, Services = 20, SetFee = 21, Join = 22, Openings = 23, Apply = 24, FoundOptions = 25,
	ContractOffer = 26, ContractAccept = 27, ContractDecline = 28, ContractDone = 29, ContractCancel = 30, Contracts = 31,
	Applications = 32, ApplicationAccept = 33, ApplicationDecline = 34, ApplicationWithdraw = 35
}

/// <summary>Who is serving customers right now.</summary>
public enum DrnBusinessStaffing : byte { Closed = 0, Npc = 1, Staff = 2, Grace = 3 }

/// <summary>Kind of a business log row.</summary>
public enum DrnBusinessLogKind : byte
{
	Other = 0, Sale = 1, Service = 2, Cut = 3, Wage = 4, WageSkipped = 5, Funding = 6, FundingSkipped = 7,
	Withdraw = 8, Deposit = 9, Wholesale = 10, NpcSale = 11, Tax = 12, Registration = 13,
	Hired = 20, Fired = 21, Quit = 22, RoleChanged = 23, RoleEdited = 24, Settings = 25, OnDuty = 26, OffDuty = 27,
	Founded = 28, OwnerChanged = 29, Budget = 30, Contract = 31, Donation = 32
}

/// <summary>One role as the manager screen shows it. Lower <paramref name="Rank"/> ranks higher; 0 is the owner.</summary>
public readonly record struct DrnBusinessRoleRow( string Id, string Name, int Rank, DrnBusinessPermission Permissions,
	int CutPercent, int Wage, int Seats, int Filled );

/// <summary>One member. The owner appears with the rank-0 role.</summary>
public readonly record struct DrnBusinessStaffRow( long Account, string Name, string RoleId, bool OnDuty, bool Online );

/// <summary>
/// The overview a member sees. <paramref name="Balance"/> and <paramref name="SalesToday"/> are -1 without
/// ViewAccount. <paramref name="WageWarning"/> means the last pay tick skipped a wage the account couldn't afford.
/// </summary>
public readonly record struct DrnBusinessOverview( string Id, string Name, string Type, DrnBusinessGroup Group,
	long Owner, string OwnerName, bool CityOwned, long Balance, long SalesToday, int OnDuty, int Staff,
	bool Open, int MarkupPercent, int MarkupMax, DrnBusinessStaffing Staffing, long FundingPerTick, bool WageWarning,
	string MyRole, DrnBusinessPermission MyPermissions, bool MyOnDuty );

/// <summary>One row of the City directory. Position is in world units; <paramref name="HasPosition"/> is false until a site is placed.</summary>
public readonly record struct DrnBusinessDirectoryRow( string Id, string Name, string Type, DrnBusinessGroup Group,
	long Owner, string OwnerName, bool CityOwned, DrnBusinessStaffing Staffing, int OnDuty, bool Open, int OpenPositions,
	bool HasPosition, float X, float Y, float Z );

/// <summary>
/// One public pay row: a role of a city department (a city-owned business that is not a store). <paramref name="Wage"/> is
/// paid per pay tick. On the head role (<paramref name="IsHead"/>) <paramref name="Head"/> and <paramref name="HeadName"/> name
/// the appointed head, or are 0 and "" when the Mayor heads the department alone.
/// </summary>
public readonly record struct DrnCityPayRow( string BusinessId, string BusinessName, DrnBusinessGroup Group, string RoleId, string RoleName,
	int Wage, int CutPercent, int Seats, int Filled, bool IsHead, long Head, string HeadName );

/// <summary>A business type a player may found: id (as RequestBusinessRegister takes it), name and group.</summary>
public readonly record struct DrnBusinessFoundType( string Id, string Name, DrnBusinessGroup Group );

/// <summary>
/// What founding a business takes right now: the registration fee, how many the player has founded and may found, the
/// owned non-business building they are looking at (<c>Premises</c> its id, <c>PremisesName</c> its name; both "" when
/// none, and RequestBusinessRegister would refuse NotPropertyOwner), and the foundable types.
/// </summary>
public sealed record DrnBusinessFoundOptions( int Fee, int Founded, int Cap, string Premises, string PremisesName, IReadOnlyList<DrnBusinessFoundType> Types );

/// <summary>
/// One open position for the Jobs page: a non-head role with free seats at an open business. <c>Joinable</c> means the
/// player can take it now (RequestBusinessJoin: an open role at a city-owned business); otherwise they apply
/// (RequestBusinessApply) and whoever can hire there is told. <c>Contact</c> is the owner's name, or "City" when city-owned.
/// </summary>
public readonly record struct DrnBusinessOpeningRow( string BusinessId, string BusinessName, DrnBusinessGroup Group, string RoleId,
	string RoleName, int Wage, int CutPercent, int Free, bool Joinable, string Contact );

/// <summary>One paid service of a business and its current fee; the owner (Prices permission) sets it within MinFee..MaxFee.</summary>
public readonly record struct DrnBusinessServiceRow( string Id, string Name, int Fee, int MinFee, int MaxFee );

/// <summary>One log row, newest first. <paramref name="Amount"/> is signed from the business account's point of view.</summary>
public readonly record struct DrnBusinessLogRow( DrnBusinessLogKind Kind, long Amount, long Actor, string ActorName,
	string Detail, long UnixSeconds );

/// <summary>An offer to join a business.</summary>
public readonly record struct DrnBusinessInvite( string BusinessId, string BusinessName, string RoleId, string RoleName,
	long From, string FromName, long ExpiresUnixSeconds );

/// <summary>A business the local player belongs to.</summary>
public readonly record struct DrnMyBusiness( string Id, string Name, string RoleId, string RoleName, bool Owner, bool OnDuty,
	DrnBusinessPermission Permissions );

/// <summary>One funding line of the city budget: per pay tick, to one business or a whole group (target "group:medical").</summary>
public readonly record struct DrnCityBudgetLine( string Target, string Name, int PerTick );

/// <summary>
/// The city budget. <paramref name="Mayor"/> is 0 with no Mayor in office, then <paramref name="IsDefault"/> is true and
/// the configured default applies. <paramref name="Treasury"/> is -1 when the ledger is unavailable.
/// </summary>
public readonly record struct DrnCityBudget( long Treasury, int SalesTaxPercent, int TaxMin, int TaxMax, int MaxLinePerTick,
	long Mayor, string MayorName, bool IsDefault, bool CanEdit, int IntervalSeconds, IReadOnlyList<DrnCityBudgetLine> Lines )
{
	/// <summary>The highest daily cap the Mayor may give the <see cref="DrnBusinessRules.RewardsLine"/> line (other lines: MaxLinePerTick).</summary>
	public int RewardsCapMax { get; init; }

	/// <summary>The highest public salary per pay for a wage: line.</summary>
	public int SalaryMax { get; init; }

	/// <summary>The bound for one line.</summary>
	public int LineMax( string target ) => target == DrnBusinessRules.RewardsLine ? RewardsCapMax
		: DrnBusinessRules.TryWageLine( target, out _, out _ ) ? SalaryMax : MaxLinePerTick;
}

/// <summary>One funding line in a budget change: per-tick amount before and after (0 = no line).</summary>
public readonly record struct DrnCityBudgetLineChange( string Target, string Name, int Before, int After );

/// <summary>
/// One change to the city budget, newest first in the public log. <paramref name="IsDefault"/> marks the configured default
/// taking over (no Mayor in office); then <paramref name="Mayor"/> is 0 and <paramref name="MayorName"/> empty. Only lines
/// whose amount changed are listed.
/// </summary>
public readonly record struct DrnCityBudgetChange( long UnixSeconds, long Mayor, string MayorName, bool IsDefault,
	int TaxBefore, int TaxAfter, IReadOnlyList<DrnCityBudgetLineChange> Lines );

/// <summary>Pure business rules: payout split, ranks and bounds. Shared by the host and the dev session.</summary>
public static class DrnBusinessRules
{
	/// <summary>Largest amount one request may move.</summary>
	public const int MaxAmount = 10_000_000;
	public const int MaxNameLength = 32;
	public const int MaxRoles = 8;
	public const int MaxSeats = 64;
	public const int OwnerRank = 0;
	/// <summary>Group target prefix in budget lines.</summary>
	public const string GroupPrefix = "group:";

	/// <summary>The budget line whose amount is the daily cap on prize and event rewards the treasury pays (Activities); not funding.</summary>
	public const string RewardsLine = "city.rewards";
	/// <summary>Public salary lines: "wage:&lt;department id&gt;/&lt;role id&gt;", the wage per pay of that role at a city department.</summary>
	public const string WagePrefix = "wage:";

	public static string WageLine( string business, string role ) => $"{WagePrefix}{business}/{role}";

	public static bool TryWageLine( string target, out string business, out string role )
	{
		business = role = null;
		if ( target is null || !target.StartsWith( WagePrefix, StringComparison.Ordinal ) ) return false;
		var rest = target.Substring( WagePrefix.Length );
		var slash = rest.IndexOf( '/' );
		if ( slash <= 0 || slash == rest.Length - 1 || rest.IndexOf( '/', slash + 1 ) >= 0 ) return false;
		business = rest.Substring( 0, slash );
		role = rest.Substring( slash + 1 );
		return true;
	}

	/// <summary>A line that funds businesses each pay (not the rewards cap, not a salary).</summary>
	public static bool IsFundingLine( string target ) => target != RewardsLine && !(target ?? "").StartsWith( WagePrefix, StringComparison.Ordinal );

	/// <summary>
	/// Split a sale or service of <paramref name="amount"/>: sales tax to the city first, then the performer's cut
	/// (rounded down) of what is left, the remainder to the business. All parts are whole and sum to the amount.
	/// </summary>
	public static bool Split( int amount, int taxPercent, int cutPercent, out int tax, out int cut, out int business )
	{
		tax = cut = business = 0;
		if ( amount <= 0 || amount > MaxAmount || taxPercent is < 0 or > 100 || cutPercent is < 0 or > 100 ) return false;
		tax = (int)((long)amount * taxPercent / 100);
		var net = amount - tax;
		cut = (int)((long)net * cutPercent / 100);
		business = net - cut;
		return true;
	}

	/// <summary>An NPC sale at <paramref name="price"/> on <paramref name="basePrice"/>: the base leaves the economy (wholesale sink),
	/// sales tax goes to the city, the rest of the markup to the business (or the city for an unowned store).</summary>
	public static bool SplitNpcSale( int basePrice, int price, int taxPercent, out int sink, out int tax, out int markup )
	{
		sink = tax = markup = 0;
		if ( basePrice < 0 || price <= 0 || price > MaxAmount || basePrice > price || taxPercent is < 0 or > 100 ) return false;
		tax = (int)((long)price * taxPercent / 100);
		sink = Math.Min( basePrice, price - tax );
		markup = price - tax - sink;
		return true;
	}

	/// <summary>Price with a whole-percent markup, rounded up so a markup above zero is never lost.</summary>
	public static int WithMarkup( int basePrice, int markupPercent ) =>
		basePrice <= 0 || markupPercent < 0 ? Math.Max( 0, basePrice )
		: (int)Math.Min( MaxAmount, ((long)basePrice * (100 + markupPercent) + 99) / 100 );

	/// <summary>True when an actor of <paramref name="actorRank"/> may act on a member or role of <paramref name="targetRank"/>.</summary>
	public static bool Outranks( int actorRank, int targetRank ) => actorRank >= 0 && targetRank > actorRank;

	public static bool Has( DrnBusinessPermission held, DrnBusinessPermission needed ) =>
		needed != DrnBusinessPermission.None && (held & needed) == needed;

	/// <summary>A display name: 1..32 printable characters, no tabs or line breaks, trimmed.</summary>
	public static string CleanName( string name )
	{
		if ( name is null ) return null;
		var clean = new string( name.Where( c => !char.IsControl( c ) ).ToArray() ).Trim();
		return clean.Length is >= 1 and <= MaxNameLength ? clean : null;
	}

	/// <summary>Whole money from user text ("1,250" or "1250"), or null.</summary>
	public static int? ParseAmount( string text )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return null;
		var digits = text.Trim().TrimStart( '$' ).Replace( ",", "" );
		return int.TryParse( digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value )
			&& value is > 0 and <= MaxAmount ? value : null;
	}

	/// <summary>
	/// Plan one funding tick: pay lines in order while the treasury covers each; a line it can't cover is skipped
	/// (never part-paid) and later, smaller lines may still be paid. Returns each line's paid flag.
	/// </summary>
	public static bool[] PlanFunding( long treasury, IReadOnlyList<int> perTick )
	{
		var paid = new bool[perTick?.Count ?? 0];
		var left = Math.Max( 0, treasury );
		for ( var i = 0; i < paid.Length; i++ )
		{
			var amount = perTick[i];
			if ( amount <= 0 || amount > left ) continue;
			left -= amount;
			paid[i] = true;
		}
		return paid;
	}

	/// <summary>Plan wages for one business: on-duty members in order while the account covers each.</summary>
	public static bool[] PlanWages( long balance, IReadOnlyList<int> wages ) => PlanFunding( balance, wages );
}

/// <summary>English text for reasons and log rows.</summary>
public static class DrnBusinessText
{
	/// <summary>
	/// The client's phrase lookup (Game.Language.GetPhrase), set by GameManager on clients; null on the host and in offline
	/// suites, where the English text is used. Keys: drn.business.{reason,group,staffing,log,contract}.&lt;camelCase name&gt;.
	/// </summary>
	public static Func<string, string> Phrase { get; set; }

	internal static string Localize( string group, string name, string english )
	{
		if ( Phrase is null || string.IsNullOrEmpty( name ) ) return english;
		var key = $"drn.business.{group}.{char.ToLowerInvariant( name[0] )}{name.Substring( 1 )}";
		var text = Phrase( key );
		return string.IsNullOrEmpty( text ) || text == key ? english : text;
	}

	public static string Reason( DrnBusinessRefusal refusal ) => DrnBusinessText.Localize( "reason", refusal.ToString(), ReasonEnglish( refusal ) );

	private static string ReasonEnglish( DrnBusinessRefusal refusal ) => refusal switch
	{
		DrnBusinessRefusal.None => "Done.",
		DrnBusinessRefusal.Unavailable => "Business services are unavailable right now. Try again shortly.",
		DrnBusinessRefusal.Disabled => "Businesses are switched off on this server.",
		DrnBusinessRefusal.NoBusiness => "That business no longer exists.",
		DrnBusinessRefusal.NotMember => "You don't work for this business.",
		DrnBusinessRefusal.NoPermission => "Your role can't do that.",
		DrnBusinessRefusal.InvalidAmount => "Enter a whole amount above zero.",
		DrnBusinessRefusal.NotEnoughFunds => "The business account can't cover that.",
		DrnBusinessRefusal.NotEnoughMoney => "You don't have enough money.",
		DrnBusinessRefusal.RoleFull => "Every seat in that role is taken.",
		DrnBusinessRefusal.AlreadyEmployed => "That player already works here or can't join more businesses.",
		DrnBusinessRefusal.NoInvite => "That invite has expired.",
		DrnBusinessRefusal.NotOnline => "That player isn't in the city.",
		DrnBusinessRefusal.NotAtPremises => "Go to the business premises to go on duty. EMS can also go on duty in or beside a vehicle.",
		DrnBusinessRefusal.InvalidRole => "That role can't be given.",
		DrnBusinessRefusal.OutOfBounds => "That value is outside the allowed range.",
		DrnBusinessRefusal.OverCap => "You've founded as many businesses as you can.",
		DrnBusinessRefusal.NotAllowedType => "That kind of business can't be founded.",
		DrnBusinessRefusal.NotPropertyOwner => "Found a business in a building you own that isn't one already.",
		DrnBusinessRefusal.CityOwned => "This business belongs to the city.",
		DrnBusinessRefusal.Busy => "Still working on your last request.",
		DrnBusinessRefusal.NotOnDuty => "You're not on duty.",
		DrnBusinessRefusal.NotMayor => "Only the Mayor can change the city budget.",
		DrnBusinessRefusal.InvalidName => "Choose a name of 1 to 32 characters that isn't taken.",
		DrnBusinessRefusal.Closed => "This business is closed.",
		DrnBusinessRefusal.NoPremises => "This business has no premises yet.",
		_ => "That didn't work."
	};

	public static string Group( DrnBusinessGroup group ) => DrnBusinessText.Localize( "group", group.ToString(), GroupEnglish( group ) );

	private static string GroupEnglish( DrnBusinessGroup group ) => group switch
	{
		DrnBusinessGroup.Store => "Store",
		DrnBusinessGroup.Medical => "Medical",
		DrnBusinessGroup.Service => "Service",
		DrnBusinessGroup.Government => "Government",
		_ => "Business"
	};

	public static string Staffing( DrnBusinessStaffing staffing ) => DrnBusinessText.Localize( "staffing", staffing.ToString(), StaffingEnglish( staffing ) );

	private static string StaffingEnglish( DrnBusinessStaffing staffing ) => staffing switch
	{
		DrnBusinessStaffing.Staff => "Staffed",
		DrnBusinessStaffing.Npc => "Clerk on duty",
		DrnBusinessStaffing.Grace => "Changing shift",
		_ => "Closed"
	};

	public static string Log( DrnBusinessLogKind kind ) => DrnBusinessText.Localize( "log", kind.ToString(), LogEnglish( kind ) );

	private static string LogEnglish( DrnBusinessLogKind kind ) => kind switch
	{
		DrnBusinessLogKind.Sale => "Sale",
		DrnBusinessLogKind.Service => "Service",
		DrnBusinessLogKind.Cut => "Staff cut",
		DrnBusinessLogKind.Wage => "Wage",
		DrnBusinessLogKind.WageSkipped => "Wage skipped: not enough funds",
		DrnBusinessLogKind.Funding => "City funding",
		DrnBusinessLogKind.FundingSkipped => "City funding skipped: treasury short",
		DrnBusinessLogKind.Withdraw => "Withdrawal",
		DrnBusinessLogKind.Deposit => "Deposit",
		DrnBusinessLogKind.Wholesale => "Stock bought",
		DrnBusinessLogKind.NpcSale => "Clerk sale",
		DrnBusinessLogKind.Tax => "Sales tax",
		DrnBusinessLogKind.Registration => "Registration fee",
		DrnBusinessLogKind.Hired => "Hired",
		DrnBusinessLogKind.Fired => "Fired",
		DrnBusinessLogKind.Quit => "Left",
		DrnBusinessLogKind.RoleChanged => "Role changed",
		DrnBusinessLogKind.RoleEdited => "Role edited",
		DrnBusinessLogKind.Settings => "Settings changed",
		DrnBusinessLogKind.OnDuty => "On duty",
		DrnBusinessLogKind.OffDuty => "Off duty",
		DrnBusinessLogKind.Founded => "Founded",
		DrnBusinessLogKind.OwnerChanged => "New owner",
		DrnBusinessLogKind.Budget => "Budget changed",
		DrnBusinessLogKind.Contract => "Contract paid",
		DrnBusinessLogKind.Donation => "Donation",
		_ => "Activity"
	};
}

/// <summary>
/// The wire format: one row per line, fields separated by tabs. Text fields never hold tabs or line breaks
/// (names are cleaned with <see cref="DrnBusinessRules.CleanName"/>; other text is stripped here).
/// Unpack is strict: a malformed row is dropped, never guessed.
/// </summary>
public static class DrnBusinessWire
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static string Text( string value ) =>
		value is null ? "" : new string( value.Where( c => !char.IsControl( c ) ).Take( 128 ).ToArray() );

	private static string Join( params object[] fields ) => string.Join( '\t', fields.Select( f => f switch
	{
		null => "",
		string s => Text( s ),
		bool b => b ? "1" : "0",
		float x => x.ToString( "R", Inv ),
		DrnBusinessGroup g => ((byte)g).ToString( Inv ),
		DrnBusinessStaffing st => ((byte)st).ToString( Inv ),
		DrnBusinessLogKind k => ((byte)k).ToString( Inv ),
		IFormattable n => n.ToString( null, Inv ),
		_ => Text( f.ToString() )
	} ) );

	private static IEnumerable<string[]> Rows( string packed, int fields ) =>
		(packed ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Select( r => r.Split( '\t' ) ).Where( r => r.Length == fields );

	private static long L( string s ) => long.TryParse( s, NumberStyles.AllowLeadingSign, Inv, out var v ) ? v : throw new FormatException();
	private static int I( string s ) => int.TryParse( s, NumberStyles.AllowLeadingSign, Inv, out var v ) ? v : throw new FormatException();
	private static bool B( string s ) => s switch { "1" => true, "0" => false, _ => throw new FormatException() };
	private static float F( string s ) => float.TryParse( s, NumberStyles.Float, Inv, out var v ) && float.IsFinite( v ) ? v : throw new FormatException();
	private static byte Byte( string s ) => byte.TryParse( s, NumberStyles.None, Inv, out var v ) ? v : throw new FormatException();
	private static DrnBusinessGroup G( string s ) => Enum.IsDefined( typeof( DrnBusinessGroup ), Byte( s ) ) ? (DrnBusinessGroup)Byte( s ) : throw new FormatException();
	private static DrnBusinessStaffing St( string s ) => Enum.IsDefined( typeof( DrnBusinessStaffing ), Byte( s ) ) ? (DrnBusinessStaffing)Byte( s ) : throw new FormatException();
	private static DrnBusinessLogKind K( string s ) => Enum.IsDefined( typeof( DrnBusinessLogKind ), Byte( s ) ) ? (DrnBusinessLogKind)Byte( s ) : throw new FormatException();

	private static List<T> Parse<T>( string packed, int fields, Func<string[], T> read )
	{
		var list = new List<T>();
		foreach ( var r in Rows( packed, fields ) )
		{
			try { list.Add( read( r ) ); }
			catch ( FormatException ) { }
		}
		return list;
	}

	public static string Pack( IEnumerable<DrnBusinessRoleRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.Id, r.Name, r.Rank, (int)r.Permissions, r.CutPercent, r.Wage, r.Seats, r.Filled ) ) );

	public static IReadOnlyList<DrnBusinessRoleRow> UnpackRoles( string packed ) => Parse( packed, 8, r =>
		new DrnBusinessRoleRow( r[0], r[1], I( r[2] ), (DrnBusinessPermission)I( r[3] ) & DrnBusinessPermission.All,
			Math.Clamp( I( r[4] ), 0, 100 ), Math.Max( 0, I( r[5] ) ), Math.Max( 0, I( r[6] ) ), Math.Max( 0, I( r[7] ) ) ) );

	public static string Pack( IEnumerable<DrnBusinessStaffRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.Account, r.Name, r.RoleId, r.OnDuty, r.Online ) ) );

	public static IReadOnlyList<DrnBusinessStaffRow> UnpackStaff( string packed ) => Parse( packed, 5, r =>
		new DrnBusinessStaffRow( L( r[0] ), r[1], r[2], B( r[3] ), B( r[4] ) ) );

	public static string Pack( DrnBusinessOverview o ) => Join( o.Id, o.Name, o.Type, o.Group, o.Owner, o.OwnerName, o.CityOwned,
		o.Balance, o.SalesToday, o.OnDuty, o.Staff, o.Open, o.MarkupPercent, o.MarkupMax, o.Staffing, o.FundingPerTick, o.WageWarning,
		o.MyRole, (int)o.MyPermissions, o.MyOnDuty );

	public static DrnBusinessOverview? UnpackOverview( string packed )
	{
		var rows = Parse( packed, 20, r => new DrnBusinessOverview( r[0], r[1], r[2], G( r[3] ), L( r[4] ), r[5], B( r[6] ),
			L( r[7] ), L( r[8] ), I( r[9] ), I( r[10] ), B( r[11] ), I( r[12] ), I( r[13] ), St( r[14] ), L( r[15] ),
			B( r[16] ), r[17], (DrnBusinessPermission)I( r[18] ) & DrnBusinessPermission.All, B( r[19] ) ) );
		return rows.Count == 1 ? rows[0] : null;
	}

	public static string Pack( IEnumerable<DrnBusinessDirectoryRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.Id, r.Name, r.Type, r.Group, r.Owner, r.OwnerName, r.CityOwned, r.Staffing, r.OnDuty, r.Open, r.OpenPositions,
			r.HasPosition, r.X, r.Y, r.Z ) ) );

	public static IReadOnlyList<DrnBusinessDirectoryRow> UnpackDirectory( string packed ) => Parse( packed, 15, r =>
		new DrnBusinessDirectoryRow( r[0], r[1], r[2], G( r[3] ), L( r[4] ), r[5], B( r[6] ),
			St( r[7] ), I( r[8] ), B( r[9] ), I( r[10] ), B( r[11] ), F( r[12] ), F( r[13] ), F( r[14] ) ) );

	public static string Pack( IEnumerable<DrnBusinessServiceRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.Id, r.Name, r.Fee, r.MinFee, r.MaxFee ) ) );

	public static IReadOnlyList<DrnBusinessServiceRow> UnpackServices( string packed ) => Parse( packed, 5, r =>
	{
		var min = Math.Max( 0, I( r[3] ) );
		var max = Math.Max( min, I( r[4] ) );
		return new DrnBusinessServiceRow( r[0], r[1], Math.Clamp( I( r[2] ), min, max ), min, max );
	} );

	public static string Pack( IEnumerable<DrnCityPayRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.BusinessId, r.BusinessName, r.Group, r.RoleId, r.RoleName, r.Wage, r.CutPercent, r.Seats, r.Filled, r.IsHead, r.Head, r.HeadName ) ) );

	public static IReadOnlyList<DrnCityPayRow> UnpackPay( string packed ) => Parse( packed, 12, r =>
		new DrnCityPayRow( r[0], r[1], G( r[2] ), r[3], r[4], Math.Max( 0, I( r[5] ) ), Math.Clamp( I( r[6] ), 0, 100 ), Math.Max( 0, I( r[7] ) ), Math.Max( 0, I( r[8] ) ), B( r[9] ), Math.Max( 0, L( r[10] ) ), r[11] ) );

	public static string Pack( IEnumerable<DrnBusinessFoundType> rows ) => string.Join( '\n', rows.Select( r => Join( r.Id, r.Name, r.Group ) ) );

	public static IReadOnlyList<DrnBusinessFoundType> UnpackFoundTypes( string packed ) => Parse( packed, 3, r => new DrnBusinessFoundType( r[0], r[1], G( r[2] ) ) );

	public static string Pack( IEnumerable<DrnBusinessOpeningRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.BusinessId, r.BusinessName, r.Group, r.RoleId, r.RoleName, r.Wage, r.CutPercent, r.Free, r.Joinable, r.Contact ) ) );

	public static IReadOnlyList<DrnBusinessOpeningRow> UnpackOpenings( string packed ) => Parse( packed, 10, r =>
		new DrnBusinessOpeningRow( r[0], r[1], G( r[2] ), r[3], r[4], Math.Max( 0, I( r[5] ) ), Math.Clamp( I( r[6] ), 0, 100 ), Math.Max( 0, I( r[7] ) ), B( r[8] ), r[9] ) );

	public static string Pack( IEnumerable<DrnBusinessLogRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.Kind, r.Amount, r.Actor, r.ActorName, r.Detail, r.UnixSeconds ) ) );

	public static string Pack( IEnumerable<DrnBusinessContractRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.Id, r.BusinessId, r.BusinessName, r.Contractor, r.ContractorName, r.Title, r.Pay, r.Deadline, (byte)r.State, r.OfferedByName ) ) );

	public static IReadOnlyList<DrnBusinessContractRow> UnpackContracts( string packed ) => Parse( packed, 10, r =>
		new DrnBusinessContractRow( Guid.TryParse( r[0], out var id ) ? id : throw new FormatException(), r[1], r[2], L( r[3] ), r[4], r[5],
			Math.Max( 0, I( r[6] ) ), L( r[7] ), Enum.IsDefined( typeof( DrnContractState ), Byte( r[8] ) ) ? (DrnContractState)Byte( r[8] ) : throw new FormatException(), r[9] ) );

	public static string Pack( IEnumerable<DrnBusinessApplicationRow> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.Id, r.BusinessId, r.BusinessName, r.Applicant, r.ApplicantName, r.Online, r.RoleId, r.RoleName, r.Applied, r.Note, (byte)r.State ) ) );

	public static IReadOnlyList<DrnBusinessApplicationRow> UnpackApplications( string packed ) => Parse( packed, 11, r =>
		new DrnBusinessApplicationRow( Guid.TryParse( r[0], out var id ) ? id : throw new FormatException(), r[1], r[2], L( r[3] ), r[4], B( r[5] ), r[6], r[7],
			L( r[8] ), r[9], Enum.IsDefined( typeof( DrnApplicationState ), Byte( r[10] ) ) ? (DrnApplicationState)Byte( r[10] ) : throw new FormatException() ) );

	public static IReadOnlyList<DrnBusinessLogRow> UnpackLog( string packed ) => Parse( packed, 6, r =>
		new DrnBusinessLogRow( K( r[0] ), L( r[1] ), L( r[2] ), r[3], r[4], L( r[5] ) ) );

	public static string Pack( IEnumerable<DrnMyBusiness> rows ) => string.Join( '\n', rows.Select( r =>
		Join( r.Id, r.Name, r.RoleId, r.RoleName, r.Owner, r.OnDuty, (int)r.Permissions ) ) );

	public static IReadOnlyList<DrnMyBusiness> UnpackMine( string packed ) => Parse( packed, 7, r =>
		new DrnMyBusiness( r[0], r[1], r[2], r[3], B( r[4] ), B( r[5] ), (DrnBusinessPermission)I( r[6] ) & DrnBusinessPermission.All ) );

	public static string Pack( DrnBusinessInvite i ) => Join( i.BusinessId, i.BusinessName, i.RoleId, i.RoleName, i.From, i.FromName, i.ExpiresUnixSeconds );

	public static DrnBusinessInvite? UnpackInvite( string packed )
	{
		var rows = Parse( packed, 7, r => new DrnBusinessInvite( r[0], r[1], r[2], r[3], L( r[4] ), r[5], L( r[6] ) ) );
		return rows.Count == 1 ? rows[0] : null;
	}

	/// <summary>Budget: first line is the header, then one line per funding line.</summary>
	public static string Pack( DrnCityBudget b ) => string.Join( '\n', new[]
	{
		Join( b.Treasury, b.SalesTaxPercent, b.TaxMin, b.TaxMax, b.MaxLinePerTick, b.Mayor, b.MayorName, b.IsDefault, b.CanEdit, b.IntervalSeconds, b.RewardsCapMax, b.SalaryMax )
	}.Concat( (b.Lines ?? Array.Empty<DrnCityBudgetLine>()).Select( l => Join( l.Target, l.Name, l.PerTick ) ) ) );

	public static DrnCityBudget? UnpackBudget( string packed )
	{
		var lines = (packed ?? "").Split( '\n' );
		var head = lines[0].Split( '\t' );
		if ( head.Length is not (10 or 11 or 12) ) return null;
		try
		{
			var rows = Parse( string.Join( '\n', lines.Skip( 1 ) ), 3, r => new DrnCityBudgetLine( r[0], r[1], Math.Max( 0, I( r[2] ) ) ) );
			return new DrnCityBudget( L( head[0] ), I( head[1] ), I( head[2] ), I( head[3] ), I( head[4] ), L( head[5] ), head[6],
				B( head[7] ), B( head[8] ), I( head[9] ), rows ) { RewardsCapMax = head.Length >= 11 ? Math.Max( 0, I( head[10] ) ) : I( head[4] ), SalaryMax = head.Length == 12 ? Math.Max( 0, I( head[11] ) ) : I( head[4] ) };
		}
		catch ( FormatException ) { return null; }
	}

	/// <summary>Budget lines a Mayor submits: "target\tperTick" per line.</summary>
	public static string PackLines( IEnumerable<DrnCityBudgetLine> lines ) =>
		string.Join( '\n', lines.Select( l => Join( l.Target, l.PerTick ) ) );

	public static IReadOnlyList<(string Target, int PerTick)> UnpackLines( string packed ) =>
		Parse( packed, 2, r => (r[0], I( r[1] )) );

	/// <summary>Separates changes in a packed budget log (each change: a header line, then one line per changed funding line).</summary>
	public const char ChangeSeparator = '\u001d';

	public static string Pack( IEnumerable<DrnCityBudgetChange> changes ) => string.Join( ChangeSeparator, changes.Select( c =>
		string.Join( '\n', new[] { Join( c.UnixSeconds, c.Mayor, c.MayorName, c.IsDefault, c.TaxBefore, c.TaxAfter ) }
			.Concat( (c.Lines ?? Array.Empty<DrnCityBudgetLineChange>()).Select( l => Join( l.Target, l.Name, l.Before, l.After ) ) ) ) ) );

	public static IReadOnlyList<DrnCityBudgetChange> UnpackBudgetLog( string packed )
	{
		var list = new List<DrnCityBudgetChange>();
		foreach ( var block in (packed ?? "").Split( ChangeSeparator, StringSplitOptions.RemoveEmptyEntries ) )
		{
			var lines = block.Split( '\n' );
			var head = lines[0].Split( '\t' );
			if ( head.Length != 6 ) continue;
			try
			{
				var rows = Parse( string.Join( '\n', lines.Skip( 1 ) ), 4, r => new DrnCityBudgetLineChange( r[0], r[1], Math.Max( 0, I( r[2] ) ), Math.Max( 0, I( r[3] ) ) ) );
				list.Add( new DrnCityBudgetChange( L( head[0] ), L( head[1] ), head[2], B( head[3] ), I( head[4] ), I( head[5] ), rows ) );
			}
			catch ( FormatException ) { }
		}
		return list;
	}

	/// <summary>The change from one budget to the next: tax and every line whose amount differs, in target order.</summary>
	public static DrnCityBudgetChange Diff( long unix, long mayor, string mayorName, bool isDefault, int taxBefore,
		IReadOnlyList<(string Target, int PerTick)> before, int taxAfter, IReadOnlyList<(string Target, int PerTick)> after,
		Func<string, string> nameOf )
	{
		var was = (before ?? Array.Empty<(string Target, int PerTick)>()).GroupBy( l => l.Target ).ToDictionary( g => g.Key, g => g.Last().PerTick );
		var now = (after ?? Array.Empty<(string Target, int PerTick)>()).GroupBy( l => l.Target ).ToDictionary( g => g.Key, g => g.Last().PerTick );
		var lines = was.Keys.Union( now.Keys ).OrderBy( t => t, StringComparer.Ordinal )
			.Select( t => new DrnCityBudgetLineChange( t, nameOf?.Invoke( t ) ?? t, was.GetValueOrDefault( t ), now.GetValueOrDefault( t ) ) )
			.Where( l => l.Before != l.After ).ToArray();
		return new DrnCityBudgetChange( unix, mayor, mayorName ?? "", isDefault, taxBefore, taxAfter, lines );
	}
}

/// <summary>Where a business contract stands.</summary>
public enum DrnContractState : byte
{
	/// <summary>Offered to the player; they can accept or decline until the deadline.</summary>
	Offered = 0,
	/// <summary>Accepted; the business pays it when it marks it done, or either side cancels it.</summary>
	Active = 1,
	/// <summary>Paid to the contractor's bank from the business account.</summary>
	Done = 2,
	Cancelled = 3,
	Declined = 4,
	/// <summary>Not accepted before the deadline.</summary>
	Expired = 5
}

/// <summary>
/// A contract: a business hires a player for one paid job (UI-Plan §26). <paramref name="Pay"/> comes from the business
/// account when the business marks it done; <paramref name="Deadline"/> is unix seconds.
/// </summary>
public readonly record struct DrnBusinessContractRow( Guid Id, string BusinessId, string BusinessName, long Contractor,
	string ContractorName, string Title, int Pay, long Deadline, DrnContractState State, string OfferedByName );

public static class DrnContractRules
{
	public const int MaxTitleLength = 60;
	public const int MinMinutes = 5;
	public const int MaxMinutes = 7 * 24 * 60;
	/// <summary>Open (offered or active) contracts per business and per contractor.</summary>
	public const int MaxOpenPerBusiness = 20;
	public const int MaxOpenPerContractor = 5;

	/// <summary>The title without control characters, trimmed, 1–60 characters; else null.</summary>
	public static string CleanTitle( string title )
	{
		if ( title is null ) return null;
		var chars = new System.Text.StringBuilder();
		foreach ( var c in title ) if ( !char.IsControl( c ) ) chars.Append( c );
		var clean = chars.ToString().Trim();
		return clean.Length is >= 1 and <= MaxTitleLength ? clean : null;
	}

	public static bool Open( DrnContractState state ) => state is DrnContractState.Offered or DrnContractState.Active;

	public static string StateText( DrnContractState state ) => DrnBusinessText.Localize( "contract", state.ToString(), StateTextEnglish( state ) );

	private static string StateTextEnglish( DrnContractState state ) => state switch
	{
		DrnContractState.Offered => "Offered",
		DrnContractState.Active => "In progress",
		DrnContractState.Done => "Paid",
		DrnContractState.Cancelled => "Cancelled",
		DrnContractState.Declined => "Declined",
		DrnContractState.Expired => "Expired",
		_ => ""
	};
}

/// <summary>Where a job application stands.</summary>
public enum DrnApplicationState : byte
{
	Pending = 0,
	/// <summary>The applicant was hired into the role.</summary>
	Accepted = 1,
	Declined = 2,
	/// <summary>Not answered within a day.</summary>
	Expired = 3,
	/// <summary>The applicant took it back.</summary>
	Withdrawn = 4
}

/// <summary>
/// A job application: <paramref name="Applicant"/> asks to work at <paramref name="BusinessId"/> as <paramref name="RoleId"/>.
/// <paramref name="Applied"/> is unix seconds; <paramref name="Note"/> is the applicant's own words (up to 120 characters).
/// </summary>
public readonly record struct DrnBusinessApplicationRow( Guid Id, string BusinessId, string BusinessName, long Applicant, string ApplicantName,
	bool Online, string RoleId, string RoleName, long Applied, string Note, DrnApplicationState State );

public static class DrnApplicationRules
{
	public const int MaxNoteLength = 120;

	/// <summary>The note without control characters, trimmed; "" when empty; null when longer than 120 characters.</summary>
	public static string CleanNote( string note )
	{
		if ( string.IsNullOrEmpty( note ) ) return "";
		var chars = new System.Text.StringBuilder();
		foreach ( var c in note ) if ( !char.IsControl( c ) ) chars.Append( c );
		var clean = chars.ToString().Trim();
		return clean.Length <= MaxNoteLength ? clean : null;
	}

	public static string StateText( DrnApplicationState state ) => DrnBusinessText.Localize( "application", state.ToString(), StateTextEnglish( state ) );

	private static string StateTextEnglish( DrnApplicationState state ) => state switch
	{
		DrnApplicationState.Pending => "Pending",
		DrnApplicationState.Accepted => "Hired",
		DrnApplicationState.Declined => "Declined",
		DrnApplicationState.Expired => "Expired",
		DrnApplicationState.Withdrawn => "Withdrawn",
		_ => ""
	};
}
