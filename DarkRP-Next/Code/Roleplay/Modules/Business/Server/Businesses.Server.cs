using DarkRPNext;

namespace DarkRPNext
{
	/// <summary>
	/// Public server API of Businesses for other modules (Stores, Medical, Services, Law, Property, Jobs). Host and game
	/// thread only. Every money call is all-or-nothing and exactly-once by <c>receipt</c>: pass the caller's own
	/// purchase or service receipt, so a retry after an error never pays twice. Refusals are
	/// <see cref="DrnBusinessRefusal"/> codes; show <see cref="DrnBusinessText.Reason"/> to the player.
	/// </summary>
	internal static class Businesses
	{
		private static GameManager Host => Application.IsDedicatedServer && Networking.IsHost && GameManager.Current is { } m
			&& m.Scene == Game.ActiveScene ? m : null;

		/// <summary>Raised when a member goes on or off duty: business id, SteamID64, on. Jobs switches the member to the role's JobId here (Server cad20c7);
		/// Stores sends the NPC away on the first member on duty.</summary>
		internal static event Action<string, long, bool> DutyChanged;

		/// <summary>Raised when who serves a business changes (Staff, Grace, Npc, Closed), including the end of the grace period.</summary>
		internal static event Action<string, DrnBusinessStaffing> StaffingChanged;

		/// <summary>Raised on the host when the budget in force changes: a Mayor's edit, or a reset to the defaults (no Mayor, or a
		/// new Mayor with ResetOnNewMayor). Not raised for history rebuilt at load. Government announces it.</summary>
		internal static event Action<DrnCityBudgetChange> BudgetChanged;

		internal static void RaiseBudget( DrnCityBudgetChange change )
		{
			try { BudgetChanged?.Invoke( change ); }
			catch ( Exception e ) { Log.Warning( $"[drn.business] Budget listener failed: {e.Message}" ); }
		}

		internal static void RaiseDuty( string id, long account, bool on )
		{
			try { DutyChanged?.Invoke( id, account, on ); }
			catch ( Exception e ) { Log.Warning( $"[drn.business] Duty listener failed: {e.Message}" ); }
		}

		internal static void RaiseStaffing( string id, DrnBusinessStaffing staffing )
		{
			try { StaffingChanged?.Invoke( id, staffing ); }
			catch ( Exception e ) { Log.Warning( $"[drn.business] Staffing listener failed: {e.Message}" ); }
		}

		private static readonly Dictionary<string, Func<Connection, string, bool>> dutyChecks = new( StringComparer.Ordinal );

		/// <summary>
		/// Let a module allow duty away from the site for one business type (EMS with a service vehicle, taxi in a cab).
		/// The check gets the actor and the business id; when it answers false the usual site range applies.
		/// </summary>
		internal static IDisposable SetDutyCheck( string type, Func<Connection, string, bool> check )
		{
			if ( !BusinessPolicy.ValidId( type ) || check is null ) return null;
			dutyChecks[type] = check;
			return new Undo( () => { if ( dutyChecks.TryGetValue( type, out var c ) && c == check ) dutyChecks.Remove( type ); } );
		}

		internal static Func<Connection, string, bool> DutyCheck( string type ) => type is not null && dutyChecks.TryGetValue( type, out var c ) ? c : null;

		private sealed class Undo( Action action ) : IDisposable
		{
			private Action pending = action;
			public void Dispose() { pending?.Invoke(); pending = null; }
		}

		// -------------------------------------------------------------- records

		/// <summary>True when business money can move: records loaded, businesses on, and the money journal attached.
		/// Check it before charging a buyer for something Business must then credit.</summary>
		internal static bool LedgerReady => Available && Host.HasBusinessLedger;

		/// <summary>True while a payment by this receipt was answered Unavailable because its write threw: it may have
		/// committed. Call the same payment again with the same receipt until this is false; it can't pay twice.</summary>
		internal static bool Unsettled( Guid receipt ) => Host?.HasUncertainPost( receipt ) == true;

		/// <summary>True once records are loaded and businesses are on.</summary>
		internal static bool Available => Host?.LoadedBusinessBook is not null && Host.BusinessSettings.Enabled;

		/// <summary>Create a business for a site (Stores' store sites, Server's clinics and depots) if it doesn't exist.</summary>
		internal static DrnBusinessRefusal Register( string id, string name, string type, string premises = "" )
		{
			if ( Host is not { } m || m.LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
			return book.Ensure( id, DrnBusinessRules.CleanName( name ), m.BusinessSettings.Type( type ), premises ?? "", m.BusinessSettings, GameManager.BusinessNow );
		}

		/// <summary>Where staff go on duty and the City directory shows the business. Radius 0 uses the configured DutyRadius.</summary>
		internal static bool SetSite( string id, Vector3 position, int radius = 0 )
		{
			if ( Host?.LoadedBusinessBook is not { } book || book.Get( id ) is null ) return false;
			book.SetSite( id, position.x, position.y, position.z, Math.Max( 0, radius ) );
			return true;
		}

		/// <summary>The business whose premises is this property group (pack.group), or null.</summary>
		internal static string ForPremises( string group ) =>
			string.IsNullOrEmpty( group ) ? null : Host?.LoadedBusinessBook?.All.FirstOrDefault( b => b.Premises == group )?.Id;

		/// <summary>
		/// Doors: true when <paramref name="actor"/> holds any role at the business whose premises is this property group
		/// (owner, appointed head, the Mayor for a city department, or any member, on duty or not). Host only.
		/// </summary>
		internal static bool HasPremisesAccess( Connection actor, string group ) =>
			actor is not null && ForPremises( group ) is { } id && Can( actor, id, DrnBusinessPermission.None );

		/// <summary>Property: a business premises title was bought (owner) or released (0). Staff and duty are cleared.</summary>
		internal static DrnBusinessRefusal SetOwner( string id, long owner, string ownerName )
		{
			if ( Host is not { } m || m.LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
			var outgoing = book.Get( id ) is { } before && before.Owner != owner ? book.OnDutyIn( id ).ToArray() : Array.Empty<long>();
			var result = book.SetOwner( id, owner, ownerName, m.BusinessSettings, GameManager.BusinessNow );
			if ( result == DrnBusinessRefusal.None )
				foreach ( var account in outgoing ) RaiseDuty( id, account, false );
			return result;
		}

		/// <summary>A read-only snapshot for other modules, or null.</summary>
		internal static BusinessRecord Get( string id ) => Host?.LoadedBusinessBook?.Get( id );

		internal static BusinessTypeTemplate TypeOf( string id ) => Host is { } m && Get( id ) is { } b ? m.BusinessSettings.Type( b.Type ) : null;

		/// <summary>Who serves customers now.</summary>
		internal static DrnBusinessStaffing Staffing( string id ) =>
			Host is { } m && m.LoadedBusinessBook is { } book && book.Get( id ) is { } b
				? book.Staffing( b, m.BusinessSettings.Type( b.Type ), RealTime.NowDouble, m.BusinessSettings.GraceSeconds )
				: DrnBusinessStaffing.Closed;

		internal static int OnDutyCount( string id ) => Host?.LoadedBusinessBook?.OnDutyIn( id ).Count ?? 0;

		internal static bool IsOnDuty( Connection actor, string id ) =>
			actor is not null && Host?.LoadedBusinessBook is { } book && book.OnDuty( id, actor.SteamId.Value );

		/// <summary>True when the actor's role at this business holds every permission in <paramref name="needed"/>.</summary>
		internal static bool Can( Connection actor, string id, DrnBusinessPermission needed ) =>
			actor is not null && Host is { } m && m.LoadedBusinessBook is { } book
			&& book.Check( id, actor.SteamId.Value, m.CityHead, needed, out _, out _ ) == DrnBusinessRefusal.None;

		/// <summary>The NPC's price for a product of <paramref name="basePrice"/>: city markup when unowned, else the owner's markup.</summary>
		internal static int NpcPrice( string id, int basePrice )
		{
			if ( Host is not { } m || Get( id ) is not { } b ) return DrnBusinessRules.WithMarkup( basePrice, BusinessPolicy.Defaults.CityMarkupPercent );
			return DrnBusinessRules.WithMarkup( basePrice, b.CityOwned ? m.BusinessSettings.CityMarkupPercent : b.MarkupPercent );
		}

		/// <summary>Current sales tax percent (Mayor's budget, or the default).</summary>
		internal static int SalesTaxPercent => Host?.SalesTaxPercent ?? 0;

		/// <summary>
		/// The fee a business charges for one of its type's services (treat, revive, callout, repair, fare, delivery): the
		/// owner's setting within the type's bounds, else the type default. Null for an unknown business or service.
		/// Charge it with <see cref="PayService"/>.
		/// </summary>
		internal static int? Fee( string id, string serviceId ) =>
			Get( id ) is { } b && TypeOf( id )?.Service( serviceId ) is { } s ? b.FeeFor( s ) : null;

		/// <summary>Every paid service of a business with its current fee.</summary>
		internal static IReadOnlyList<DrnBusinessServiceRow> Services( string id ) =>
			Host is { } m && Get( id ) is { } b ? m.BusinessServiceRows( b ).ToArray() : Array.Empty<DrnBusinessServiceRow>();

		// -------------------------------------------------------------- money

		/// <summary>
		/// A staffed sale: <paramref name="buyer"/> pays <paramref name="amount"/> (cash first, then bank); sales tax to the city,
		/// <paramref name="seller"/>'s role cut to their bank, the rest to the business. The seller must be on duty with Sell.
		/// </summary>
		internal static DrnBusinessRefusal PaySale( string id, Connection seller, Connection buyer, int amount, Guid receipt ) =>
			Host?.BusinessPay( BusinessEntryKind.Sale, id, seller, buyer, amount, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>A service (treatment, revive, repair, fare). <paramref name="performer"/> null means the NPC fallback: all to the business.</summary>
		internal static DrnBusinessRefusal PayService( string id, Connection performer, Connection customer, int fee, Guid receipt ) =>
			Host?.BusinessPay( BusinessEntryKind.Service, id, performer, customer, fee, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>
		/// A service at the business's own fee for <paramref name="serviceId"/> (<see cref="Fee"/>): the caller never names the
		/// amount. NotAllowedType when the business's type has no such service. Otherwise as <see cref="PayService"/>.
		/// </summary>
		internal static DrnBusinessRefusal ChargeService( string id, string serviceId, Connection performer, Connection customer, Guid receipt ) =>
			Host is null ? DrnBusinessRefusal.Unavailable
			: Get( id ) is null ? DrnBusinessRefusal.NoBusiness
			: Fee( id, serviceId ) is { } fee ? PayService( id, performer, customer, fee, receipt )
			: DrnBusinessRefusal.NotAllowedType;

		/// <summary>
		/// The actor joins the open role of a city-owned business (its type's OpenRole: mechanic, driver, courier) without an
		/// invite, within seats and MaxMembershipsPerPlayer. NotAllowedType once a player owns it, InvalidRole when the type
		/// has no open role, RoleFull, AlreadyEmployed.
		/// </summary>
		internal static DrnBusinessRefusal JoinOpen( Connection actor, string id ) =>
			Host?.BusinessJoinOpen( actor, id ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>The open role a player may join at this business right now (city-owned only); null otherwise.</summary>
		internal static string OpenRole( string id ) =>
			Get( id ) is { CityOwned: true } && TypeOf( id )?.Open is { } r ? r.Id : null;

		/// <summary>Ids of every business of a type (for example "medical.hospital"), in id order. Empty off the host.</summary>
		internal static IReadOnlyList<string> OfType( string type ) =>
			string.IsNullOrEmpty( type ) || Host?.LoadedBusinessBook is not { } book ? Array.Empty<string>()
			: book.All.Where( b => b.Type == type ).Select( b => b.Id ).OrderBy( i => i, StringComparer.Ordinal ).ToArray();

		/// <summary>An NPC sale at <paramref name="price"/> on <paramref name="basePrice"/>: the buyer pays; base leaves the economy;
		/// markup to the business, or the city when unowned.</summary>
		internal static DrnBusinessRefusal PayNpcSale( string id, Connection buyer, int basePrice, int price, Guid receipt ) =>
			Host?.BusinessNpcSale( id, buyer, basePrice, price, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>Credit markup the buyer already paid elsewhere (the shop journal) to the business, or the treasury when
		/// <paramref name="id"/> is null. Money enters from outside, so only call it for a purchase that already debited the buyer.</summary>
		internal static DrnBusinessRefusal CreditMarkup( string id, int amount, Guid receipt ) =>
			Host?.BusinessCreditMarkup( id, amount, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>
		/// A staffed sale the buyer already paid through the shop journal (Accounts.TryPurchase, same <paramref name="receipt"/>).
		/// Check the seller with CanSell (Sell, on duty, open, LedgerReady) before charging the buyer. Money enters from
		/// outside: tax to the city, the seller's cut to their bank, the rest to the business. A seller no longer on duty or
		/// allowed by the time this runs gets no cut, but the sale is still credited. Only call it for a purchase that already
		/// debited the buyer.
		/// </summary>
		internal static DrnBusinessRefusal CreditSale( string id, Connection seller, int amount, Guid receipt ) =>
			Host?.BusinessCreditSale( id, seller, amount, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>
		/// Credit a service paid from outside (an NPC customer): tax to the city, <paramref name="performer"/>'s role cut when
		/// they are on duty with Serve (no cut otherwise, still credited), the rest to the business account. Logged as Service
		/// and Cut. Exactly once per receipt; Unavailable means retry with the same receipt, anything else is final.
		/// </summary>
		internal static DrnBusinessRefusal CreditService( string id, Connection performer, int amount, Guid receipt ) =>
			Host?.BusinessCreditSale( id, performer, amount, receipt, BusinessEntryKind.Service ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>Buy stock wholesale from the business account (Stock permission, on duty).</summary>
		internal static DrnBusinessRefusal PayWholesale( string id, Connection actor, int amount, Guid receipt ) =>
			Host?.BusinessWholesale( id, actor, amount, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>A fine or city charge from <paramref name="payer"/>'s bank to the treasury. <paramref name="issuer"/> is logged.</summary>
		internal static DrnBusinessRefusal PayFine( Connection payer, int amount, long issuer, Guid receipt ) =>
			Host?.BusinessFine( payer, amount, issuer, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>
		/// Credit the treasury with a fee <paramref name="payerAccount"/> already paid to Banking (ATM, transfer): Outside to
		/// the treasury, kind Fee, the payer as actor; no player leg, so it needs no ready profile. Exactly once per receipt:
		/// None for Applied or Repeated, OutOfBounds when the receipt was used with other content, Unavailable to retry.
		/// </summary>
		internal static DrnBusinessRefusal CreditFee( long payerAccount, int amount, Guid receipt ) =>
			Host?.BusinessCreditFee( payerAccount, amount, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>
		/// <paramref name="donor"/> donates to an open business (<paramref name="businessId"/>) or, with null or "", the city
		/// treasury, from bank or carried cash; kind Donation, actor the donor, exactly once per receipt. None for Applied or
		/// Repeated; NotEnoughMoney when refused (short of money, or the receipt reused with other content); NoBusiness, Closed,
		/// InvalidAmount, NotOnline; Unavailable: retry with the same receipt.
		/// </summary>
		internal static DrnBusinessRefusal Donate( Connection donor, string businessId, int amount, Guid receipt, bool fromCash = false ) =>
			Host?.BusinessDonate( donor, businessId, amount, receipt, fromCash ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>
		/// A reward the city treasury pays to <paramref name="player"/>'s bank (prize draw, event, challenge), within today's
		/// cap (the city.rewards budget line, else RewardsDailyCap). OverCap past the cap, NotEnoughFunds when the treasury
		/// can't cover it; exactly once per receipt (Unavailable: retry with the same receipt).
		/// </summary>
		internal static DrnBusinessRefusal PayReward( Connection player, int amount, Guid receipt ) =>
			Host?.BusinessReward( player, amount, receipt ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>Today's cap on treasury-paid rewards; 0 off the host.</summary>
		internal static int RewardsCap => Host?.RewardsCap ?? 0;

		/// <summary>
		/// A city fee (ATM withdrawal, bank transfer, permit): <paramref name="payer"/> pays <paramref name="amount"/> from their bank,
		/// or carried cash when <paramref name="fromCash"/>, to the treasury. Logged as Fee in the treasury history. Exactly once per
		/// receipt; NotEnoughMoney when they can't cover it; Unavailable means retry with the same receipt.
		/// </summary>
		internal static DrnBusinessRefusal PayFee( Connection payer, int amount, Guid receipt, bool fromCash = false ) =>
			Host?.BusinessFine( payer, amount, 0, receipt, BusinessEntryKind.Fee, fromCash ) ?? DrnBusinessRefusal.Unavailable;

		/// <summary>The business account's balance, or null when unavailable.</summary>
		internal static long? Balance( string id ) => Host is { } m && Get( id ) is { } b ? m.BusinessBalance( b.Account ) : null;

		/// <summary>The city treasury, or null when unavailable.</summary>
		internal static long? Treasury => Host?.BusinessBalance( BusinessAccounts.Treasury );
	}
}

public sealed partial class GameManager
{
	internal static long BusinessNow => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	internal long? BusinessBalance( long account ) => BusinessLedger?.Balance( account );

	internal bool HasBusinessLedger => BusinessLedger is not null;

	// Cash first, then bank, as the Shop does; only cash the ledger reports for a ready session.
	private int CashShare( Connection buyer, int amount ) =>
		BankRules.Enabled( RpConfig.Current ) && BankLedger?.Cash( buyer.Id ) is { } cash ? Purchase.CashShare( cash, amount ) : 0;

	private void AfterPay( BusinessEntry entry )
	{
		foreach ( var leg in entry.Legs.Where( l => l.Kind is BusinessLegKind.PlayerBank or BusinessLegKind.PlayerCash ).Select( l => l.Account ).Distinct() )
			if ( Connection.All.FirstOrDefault( c => c.SteamId.Value == leg ) is { } player ) PushBankBalances( player );
	}

	internal DrnBusinessRefusal BusinessPay( BusinessEntryKind kind, string id, Connection performer, Connection customer, int amount, Guid receipt )
	{
		if ( LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
		if ( RetryUncertain( receipt ) is { } retried ) return retried;
		if ( !businessConfig.Current.Enabled ) return DrnBusinessRefusal.Disabled;
		if ( customer is null || !ProfileReady( customer ) || receipt == Guid.Empty ) return DrnBusinessRefusal.NotOnline;
		if ( amount is <= 0 or > DrnBusinessRules.MaxAmount ) return DrnBusinessRefusal.InvalidAmount;
		if ( book.Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		if ( !record.Open ) return DrnBusinessRefusal.Closed;
		// A department charges nobody: fines go to the treasury, and the budget funds it (B-26).
		if ( book.IsDepartment( record ) ) return DrnBusinessRefusal.CityOwned;
		var cut = 0;
		long seller = 0;
		if ( performer is not null )
		{
			if ( !ProfileReady( performer ) ) return DrnBusinessRefusal.NotOnline;
			var need = kind == BusinessEntryKind.Sale ? DrnBusinessPermission.Sell : DrnBusinessPermission.Serve;
			var refusal = book.Check( id, performer.SteamId.Value, CityHead, need, out _, out var role );
			if ( refusal != DrnBusinessRefusal.None ) return refusal;
			if ( !book.OnDuty( id, performer.SteamId.Value ) ) return DrnBusinessRefusal.NotOnDuty;
			seller = performer.SteamId.Value;
			cut = seller == record.Owner ? 0 : role.CutPercent;
		}
		var unix = BusinessNow;
		var entry = BusinessPayouts.Sale( record, kind, seller, cut, customer.SteamId.Value, amount, CashShare( customer, amount ),
			SalesTaxPercent, receipt, unix );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		var result = PostBusiness( entry );
		if ( result == BankPostResult.Applied )
		{
			var logKind = kind == BusinessEntryKind.Sale ? DrnBusinessLogKind.Sale : DrnBusinessLogKind.Service;
			book.Log( id, logKind, amount, seller, seller == 0 ? "Clerk" : book.NameOf( id, seller ), customer.DisplayName, unix );
			var paid = BusinessPayouts.PlayerBankDelta( entry, seller );
			if ( seller != 0 && paid > 0 ) book.Log( id, DrnBusinessLogKind.Cut, 0, seller, book.NameOf( id, seller ), $"${paid}", unix );
			AfterPay( entry );
		}
		return Refusal( result, DrnBusinessRefusal.NotEnoughMoney );
	}

	internal DrnBusinessRefusal BusinessNpcSale( string id, Connection buyer, int basePrice, int price, Guid receipt )
	{
		if ( LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
		if ( RetryUncertain( receipt ) is { } retried ) return retried;
		if ( buyer is null || !ProfileReady( buyer ) || receipt == Guid.Empty ) return DrnBusinessRefusal.NotOnline;
		if ( book.Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		var unix = BusinessNow;
		var entry = BusinessPayouts.NpcSale( record, buyer.SteamId.Value, basePrice, price, CashShare( buyer, price ), SalesTaxPercent, receipt, unix );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		var result = PostBusiness( entry );
		if ( result == BankPostResult.Applied )
		{
			book.Log( id, DrnBusinessLogKind.NpcSale, BusinessPayouts.DeltaFor( entry, record.Account ), 0, "Clerk", buyer.DisplayName, unix );
			AfterPay( entry );
		}
		return Refusal( result, DrnBusinessRefusal.NotEnoughMoney );
	}

	internal DrnBusinessRefusal BusinessCreditMarkup( string id, int amount, Guid receipt )
	{
		if ( LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
		if ( amount is <= 0 or > DrnBusinessRules.MaxAmount || receipt == Guid.Empty ) return DrnBusinessRefusal.InvalidAmount;
		var record = id is null ? null : book.Get( id );
		if ( id is not null && record is null ) return DrnBusinessRefusal.NoBusiness;
		if ( RetryUncertain( receipt ) is { } retried and DrnBusinessRefusal.None ) return retried;
		var account = record is null || record.CityOwned ? BusinessAccounts.Treasury : record.Account;
		var unix = BusinessNow;
		var entry = new BusinessEntry( receipt, BusinessEntryKind.NpcSale, new[]
		{
			new BusinessLeg( BusinessLegKind.Outside, 0, -amount ), new BusinessLeg( BusinessLegKind.Business, account, amount )
		}, id ?? "", 0, unix );
		var result = PostBusiness( entry );
		if ( result == BankPostResult.Applied && record is not null ) book.Log( id, DrnBusinessLogKind.NpcSale, amount, 0, "Clerk", "", unix );
		return Refusal( result, DrnBusinessRefusal.Unavailable );
	}

	internal DrnBusinessRefusal BusinessCreditSale( string id, Connection seller, int amount, Guid receipt, BusinessEntryKind kind = BusinessEntryKind.Sale )
	{
		if ( LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
		if ( !businessConfig.Current.Enabled ) return DrnBusinessRefusal.Disabled;
		if ( receipt == Guid.Empty || amount is <= 0 or > DrnBusinessRules.MaxAmount ) return DrnBusinessRefusal.InvalidAmount;
		if ( book.Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;
		// Resend a post that threw exactly as it was. Refused then proves it never landed (a landed one is Repeated): its
		// seller's session closed with the throw, so the sale is credited afresh below, without their cut if they are gone.
		if ( RetryUncertain( receipt ) is { } retried and (DrnBusinessRefusal.None or DrnBusinessRefusal.Unavailable) ) return retried;
		// The buyer has already paid (the caller checked CanSell first). A seller who has since gone off duty, left or
		// disconnected must not turn a retry into lost money: the sale is still credited, only without their cut.
		var account = seller is not null && ProfileReady( seller ) ? seller.SteamId.Value : 0;
		BusinessRole role = null;
		var eligible = account != 0 && book.OnDuty( id, account )
			&& book.Check( id, account, CityHead, kind == BusinessEntryKind.Service ? DrnBusinessPermission.Serve : DrnBusinessPermission.Sell, out _, out role ) == DrnBusinessRefusal.None;
		var cut = eligible && account != record.Owner ? role.CutPercent : 0;
		if ( !eligible ) account = 0;
		var unix = BusinessNow;
		var entry = BusinessPayouts.CreditSale( record, account, cut, amount, SalesTaxPercent, receipt, unix, kind );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		var result = PostBusiness( entry );
		if ( result == BankPostResult.Applied )
		{
			var name = book.NameOf( id, account );
			book.Log( id, kind == BusinessEntryKind.Service ? DrnBusinessLogKind.Service : DrnBusinessLogKind.Sale, amount, account, name, "", unix );
			var paid = BusinessPayouts.PlayerBankDelta( entry, account );
			if ( paid > 0 ) book.Log( id, DrnBusinessLogKind.Cut, 0, account, name, $"${paid}", unix );
			AfterPay( entry );
		}
		// A ledger refusal (the receipt already landed with other legs, or a balance bound) is final: Stores stops retrying.
		return Refusal( result, DrnBusinessRefusal.OutOfBounds );
	}

	internal DrnBusinessRefusal BusinessWholesale( string id, Connection actor, int amount, Guid receipt )
	{
		if ( LoadedBusinessBook is not { } book ) return DrnBusinessRefusal.Unavailable;
		if ( RetryUncertain( receipt ) is { } retried ) return retried;
		if ( actor is null || !ProfileReady( actor ) || receipt == Guid.Empty ) return DrnBusinessRefusal.NotOnline;
		var refusal = book.Check( id, actor.SteamId.Value, CityHead, DrnBusinessPermission.Stock, out var record, out _ );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( !book.OnDuty( id, actor.SteamId.Value ) ) return DrnBusinessRefusal.NotOnDuty;
		var unix = BusinessNow;
		var entry = BusinessPayouts.Wholesale( record, actor.SteamId.Value, amount, receipt, unix );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		var result = PostBusiness( entry );
		if ( result == BankPostResult.Applied ) book.Log( id, DrnBusinessLogKind.Wholesale, -amount, actor.SteamId.Value, book.NameOf( id, actor.SteamId.Value ), "", unix );
		return Refusal( result, DrnBusinessRefusal.NotEnoughFunds );
	}

	internal DrnBusinessRefusal BusinessFine( Connection payer, int amount, long issuer, Guid receipt,
		BusinessEntryKind kind = BusinessEntryKind.Fine, bool fromCash = false )
	{
		if ( LoadedBusinessBook is null ) return DrnBusinessRefusal.Unavailable;
		if ( RetryUncertain( receipt ) is { } retried ) return retried;
		if ( payer is null || !ProfileReady( payer ) || receipt == Guid.Empty ) return DrnBusinessRefusal.NotOnline;
		var entry = BusinessPayouts.Fine( payer.SteamId.Value, amount, issuer, receipt, BusinessNow, kind, fromCash );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		var result = PostBusiness( entry );
		if ( result == BankPostResult.Applied ) AfterPay( entry );
		return Refusal( result, DrnBusinessRefusal.NotEnoughMoney );
	}
}
