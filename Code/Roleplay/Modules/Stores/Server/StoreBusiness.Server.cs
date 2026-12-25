namespace DarkRPNext;

/// <summary>
/// What Stores needs from Business (Modules/Business, <c>Businesses</c>). Stores calls only this seam, so the module
/// builds and runs before Business is on main: <see cref="StoreBusiness.Current"/> is <see cref="NoStoreBusiness"/>
/// until an adapter binds with <see cref="StoreBusiness.Bind"/>. Money calls are idempotent by <c>receipt</c> (the
/// buyer's purchase receipt), so a retry never pays twice. Host and game thread only.
/// </summary>
internal interface IStoreBusiness
{
	/// <summary>Make sure a business exists for this store site (Businesses.Register) and return its id, or null.</summary>
	string Register( string siteId, DrnStoreKind kind, string title, string group, Vector3 position );

	/// <summary>True when a player owns it (the building was bought); false while the city owns it.</summary>
	bool Owned( string businessId );

	/// <summary>The owner's NPC markup, 0-75 percent.</summary>
	int Markup( string businessId );

	/// <summary>Who serves now, decided by Business (its on-duty list and grace period), or null when Business can't
	/// answer, in which case Stores runs <see cref="DrnStoreRules.Next"/> itself with nobody on duty.</summary>
	DrnStoreMode? Staffing( string businessId );

	/// <summary>Credit the markup of an NPC sale the buyer already paid through the profile journal: to the business
	/// account when owned, else to the city treasury (<paramref name="businessId"/> null also means the treasury).</summary>
	bool CreditMarkup( string businessId, long amount, Guid receipt );

	/// <summary>True while a payment by this receipt may have committed although it was answered as failed. Ask again with
	/// the same receipt; it can't pay twice.</summary>
	bool Unsettled( Guid receipt ) => false;
}

/// <summary>Until Business binds: no business records, every store is a city store, the markup is credited nowhere
/// (a sink). The buyer's purchase itself is unaffected.</summary>
internal sealed class NoStoreBusiness : IStoreBusiness
{
	public string Register( string siteId, DrnStoreKind kind, string title, string group, Vector3 position ) => null;
	public bool Owned( string businessId ) => false;
	public int Markup( string businessId ) => DrnStoreRules.DefaultOwnerMarkup;
	public DrnStoreMode? Staffing( string businessId ) => null;
	public bool CreditMarkup( string businessId, long amount, Guid receipt ) => false;
}

internal static class StoreBusiness
{
	private static IStoreBusiness bound;

	/// <summary>The bound Business adapter, or the no-business stand-in.</summary>
	internal static IStoreBusiness Current => bound ?? NoBusiness;

	internal static readonly IStoreBusiness NoBusiness = new NoStoreBusiness();

	/// <summary>Bind the Business adapter. Dispose to unbind.</summary>
	internal static IDisposable Bind( IStoreBusiness business )
	{
		if ( business is null || !Networking.IsHost ) return null;
		bound = business;
		return new Unbind( business );
	}

	/// <summary>Business type id for a store kind (BusinessPolicy's built-in store templates).</summary>
	internal static string TypeId( DrnStoreKind kind ) => kind switch
	{
		DrnStoreKind.Gun => "store.gun",
		DrnStoreKind.Hardware => "store.hardware",
		DrnStoreKind.Armour => "store.armour",
		DrnStoreKind.Car => "store.car",
		_ => "store.general"
	};

	private sealed class Unbind( IStoreBusiness business ) : IDisposable
	{
		private IStoreBusiness target = business;
		public void Dispose()
		{
			if ( target is not null && ReferenceEquals( bound, target ) ) bound = null;
			target = null;
		}
	}
}

/// <summary>
/// Staffed selling (plan section 2, "Player-run"). Optional: a Business adapter that also implements this enables staff
/// sales, restocking and staff prices; without it those requests answer Unavailable and the NPC path is unaffected.
/// A sale is paid by the buyer through the profile journal (Accounts.TryPurchase: one row, the item added), then credited
/// by the buyer's receipt with <see cref="CreditSale"/>: tax, the seller's role cut, the rest to the business.
/// </summary>
internal interface IStoreStaffBusiness
{
	/// <summary>True when <paramref name="seller"/> may sell here now (Sell permission, on duty, business open) and the
	/// money can be credited (the business ledger is up). Checked before the buyer is charged.</summary>
	bool CanSell( string businessId, Connection seller );

	/// <summary>True when <paramref name="actor"/> may buy stock wholesale (Stock permission, on duty).</summary>
	bool CanStock( string businessId, Connection actor );

	/// <summary>True when <paramref name="actor"/> may set staff prices (Prices permission).</summary>
	bool CanPrice( string businessId, Connection actor );

	/// <summary>Credit a staffed sale the buyer already paid (Businesses.CreditSale). Exactly-once by receipt.</summary>
	bool CreditSale( string businessId, Connection seller, int amount, Guid receipt );

	/// <summary>Like <see cref="CreditSale"/>, but says whether a failure is worth retrying with the same receipt: Retry only
	/// while the business side is unavailable; any other refusal means stop (the first attempt may already have landed).
	/// <paramref name="seller"/> is null when they have left; the sale is then credited without a cut.
	/// Adapters override this; the default treats every failure as retryable.</summary>
	StoreCreditResult CreditSaleOnce( string businessId, Connection seller, int amount, Guid receipt ) =>
		CreditSale( businessId, seller, amount, receipt ) ? StoreCreditResult.Credited : StoreCreditResult.Retry;

	/// <summary>Pay wholesale stock from the business account (Businesses.PayWholesale). Exactly-once by receipt.</summary>
	bool PayWholesale( string businessId, Connection actor, int amount, Guid receipt );
}

internal enum StoreCreditResult { Credited, Retry, Refused }

internal static partial class StoreBusinessStaff
{
	/// <summary>The bound adapter's staff side, or null while it has none.</summary>
	internal static IStoreStaffBusiness Current => StoreBusiness.Current as IStoreStaffBusiness;
}

/// <summary>
/// Sales that are not Shop items (the car dealer): Business debits the buyer (cash first, then bank) and credits the
/// sale in one entry, exactly once by receipt. Optional: without it a car store answers Unavailable and charges nothing.
/// Answers None, Funds (the buyer can't pay), Unavailable (nothing was charged) or Declined. Throws when the payment may
/// have committed: call again with the same receipt.
/// </summary>
internal interface IStoreDirectSale
{
	/// <summary>An NPC sale (Businesses.PayNpcSale): the base leaves the economy, the markup to the business or the city.</summary>
	DrnStoreRefusal NpcSale( string businessId, Connection buyer, int basePrice, int price, Guid receipt );

	/// <summary>A staffed sale (Businesses.PaySale): tax, the seller's cut, the rest to the business.</summary>
	DrnStoreRefusal StaffSale( string businessId, Connection seller, Connection buyer, int price, Guid receipt );
}

internal static partial class StoreBusinessStaff
{
	/// <summary>The bound adapter's direct-sale side, or null while it has none.</summary>
	internal static IStoreDirectSale DirectSale => StoreBusiness.Current as IStoreDirectSale;
}
