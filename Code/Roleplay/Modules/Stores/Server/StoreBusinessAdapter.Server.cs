using DarkRPNext;

namespace DarkRPNext
{
	/// <summary>Business's side of Stores' <see cref="IStoreBusiness"/> seam (Modules/Stores/Server/StoreBusiness.Server.cs),
	/// bound once business records are loaded.</summary>
	internal sealed class StoreBusinessAdapter : IStoreBusiness, IStoreStaffBusiness, IStoreDirectSale
	{
		/// <summary>The business id for a store site: the site id itself when it is a valid id (downtown.gun1),
		/// else "site.&lt;slug&gt;" in lower-case letters, digits and _.</summary>
		internal static string IdFor( string siteId )
		{
			if ( BusinessPolicy.ValidId( siteId ) ) return siteId;
			var slug = new string( (siteId ?? "").ToLowerInvariant().Select( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '_' ).ToArray() ).Trim( '_' );
			if ( slug.Length == 0 ) return null;
			if ( slug[0] is >= '0' and <= '9' ) slug = "s" + slug;
			return $"site.{(slug.Length > 24 ? slug[..24] : slug)}";
		}

		public string Register( string siteId, DrnStoreKind kind, string title, string group, Vector3 position )
		{
			var id = IdFor( siteId );
			if ( id is null ) return null;
			var refusal = Businesses.Register( id, DrnBusinessRules.CleanName( title ) ?? "Store", StoreBusiness.TypeId( kind ),
				BusinessPolicy.ValidId( group ) ? group : "" );
			if ( refusal != DrnBusinessRefusal.None ) return null;
			Businesses.SetSite( id, position );
			return id;
		}

		public bool Owned( string businessId ) => Businesses.Get( businessId ) is { CityOwned: false };

		public int Markup( string businessId ) => Businesses.Get( businessId )?.MarkupPercent ?? BusinessPolicy.Defaults.CityMarkupPercent;

		public DrnStoreMode? Staffing( string businessId ) => Businesses.Get( businessId ) is not { } record ? null
			: Businesses.Staffing( businessId ) switch
			{
				DrnBusinessStaffing.Staff => DrnStoreMode.Staffed,
				DrnBusinessStaffing.Grace => DrnStoreMode.Grace,
				DrnBusinessStaffing.Npc => record.CityOwned ? DrnStoreMode.City : DrnStoreMode.OwnerAway,
				_ => DrnStoreMode.Closed
			};

		public bool CreditMarkup( string businessId, long amount, Guid receipt ) =>
			amount is > 0 and <= DrnBusinessRules.MaxAmount && Businesses.CreditMarkup( businessId, (int)amount, receipt ) == DrnBusinessRefusal.None;

		public bool Unsettled( Guid receipt ) => Businesses.Unsettled( receipt );

		// Staffed stores (IStoreStaffBusiness).
		public bool CanSell( string businessId, Connection seller ) =>
			Businesses.LedgerReady && Businesses.Get( businessId ) is { Open: true }
			&& Businesses.IsOnDuty( seller, businessId ) && Businesses.Can( seller, businessId, DrnBusinessPermission.Sell );

		public bool CanStock( string businessId, Connection actor ) =>
			// Stock is managed from the business screen, on duty or not (selling needs duty).
			Businesses.LedgerReady && Businesses.Can( actor, businessId, DrnBusinessPermission.Stock );

		public bool CanPrice( string businessId, Connection actor ) => Businesses.Can( actor, businessId, DrnBusinessPermission.Prices );

		public bool CreditSale( string businessId, Connection seller, int amount, Guid receipt ) =>
			Businesses.CreditSale( businessId, seller, amount, receipt ) == DrnBusinessRefusal.None;

		/// <summary>None → Credited; Unavailable (no ledger, or a maybe-committed write) → Retry with the same receipt; anything else → Refused.</summary>
		public StoreCreditResult CreditSaleOnce( string businessId, Connection seller, int amount, Guid receipt ) =>
			Businesses.CreditSale( businessId, seller, amount, receipt ) switch
			{
				DrnBusinessRefusal.None => StoreCreditResult.Credited,
				DrnBusinessRefusal.Unavailable => StoreCreditResult.Retry,
				_ => StoreCreditResult.Refused
			};

		public bool PayWholesale( string businessId, Connection actor, int amount, Guid receipt ) =>
			Businesses.PayWholesale( businessId, actor, amount, receipt ) == DrnBusinessRefusal.None;

		// Direct sales (IStoreDirectSale): the car dealer charges the buyer here, exactly once per receipt.
		public DrnStoreRefusal NpcSale( string businessId, Connection buyer, int basePrice, int price, Guid receipt ) =>
			StoreRefusal( Businesses.PayNpcSale( businessId, buyer, basePrice, price, receipt ), receipt );

		public DrnStoreRefusal StaffSale( string businessId, Connection seller, Connection buyer, int price, Guid receipt ) =>
			seller is null ? DrnStoreRefusal.Declined : StoreRefusal( Businesses.PaySale( businessId, seller, buyer, price, receipt ), receipt );

		// Business answers Unavailable for a write that threw. Stores must know: that payment may have landed.
		private static DrnStoreRefusal StoreRefusal( DrnBusinessRefusal refusal, Guid receipt ) => refusal switch
		{
			DrnBusinessRefusal.Unavailable when Businesses.Unsettled( receipt ) =>
				throw new InvalidOperationException( $"Payment {receipt:N} may have committed." ),
			DrnBusinessRefusal.None => DrnStoreRefusal.None,
			DrnBusinessRefusal.NotEnoughMoney => DrnStoreRefusal.Funds,
			DrnBusinessRefusal.Unavailable => DrnStoreRefusal.Unavailable,
			_ => DrnStoreRefusal.Declined
		};
	}
}

public sealed partial class GameManager
{
	private IDisposable storeBusinessBinding;

	partial void BusinessesLoaded()
	{
		storeBusinessBinding?.Dispose();
		storeBusinessBinding = StoreBusiness.Bind( new StoreBusinessAdapter() );
	}
}
