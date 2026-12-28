namespace DarkRPNext;

internal sealed record PurchaseQuote( Guid Session, Guid Code, Guid Receipt, Profile Buyer,
	ProductDefinition Product, ShopPrice Price, RpSettings Settings, double IssuedAt, IDisposable Registration,
	object Approval = null, object ReviewAdmission = null, double? ReviewStarted = null );

internal sealed partial class PurchaseQuotes
{
	internal const int Lifetime = 30;
	internal const double RequestInterval = 0.25;
	private readonly Dictionary<Guid, PurchaseQuote> pending = new();

	// Both limits count positive saved holdings, regardless of listing or protection.
	internal static (long Units, int Stacks) Usage( IReadOnlyDictionary<string, int> holdings )
	{
		long total = 0;
		var stacks = 0;
		foreach ( var quantity in holdings.Values )
		{
			if ( quantity <= 0 ) continue;
			total += quantity;
			stacks++;
		}
		return (total, stacks);
	}

	internal static long UsedUnits( IReadOnlyDictionary<string, int> holdings ) => Usage( holdings ).Units;

	internal static (long Units, int Stacks) FreeRoom( Profile buyer, RpSettings settings )
	{
		var units = settings.MaxInventoryUnits;
		var stacks = settings.MaxInventoryStacks;
		if ( units == 0 && stacks == 0 ) return (long.MaxValue, int.MaxValue);
		var used = Usage( buyer.Inventory );
		return (units == 0 ? long.MaxValue : Math.Max( 0L, units - used.Units ),
			stacks == 0 ? int.MaxValue : Math.Max( 0, stacks - used.Stacks ));
	}

	// Keep the approved terms intact. Only prospective additions use the stricter ceiling.
	internal static int StackLimit( ShopPrice price, RpSettings settings ) =>
		settings.MaxUnitsPerStack == 0 ? price.StockLimit : Math.Min( price.StockLimit, settings.MaxUnitsPerStack );

	static partial void Reserved( Profile buyer, RpSettings settings, string id, ref string refusal );

	internal static string CapacityRefusal( Profile buyer, RpSettings settings, string id )
	{
		var room = FreeRoom( buyer, settings );
		if ( room.Units == 0 )
			return "Total inventory capacity reached or exceeded. Consume eligible items or review an unprotected stack before discarding it to free space.";
		var held = buyer.Inventory.GetValueOrDefault( id );
		if ( settings.MaxUnitsPerStack > 0 && held >= settings.MaxUnitsPerStack )
			return "This product has reached or exceeded the server limit per stack.";
		if ( room.Stacks == 0 && held <= 0 )
			return "Inventory stack limit reached. A new product needs a free stack slot.";
		// An open process keeps room too (PurchaseQuotes.Reserved.Server.cs).
		string reserved = null;
		Reserved( buyer, settings, id, ref reserved );
		return reserved;
	}

	internal static bool Current( PurchaseQuote offer, double now ) =>
		now >= offer.IssuedAt && now - offer.IssuedAt < Lifetime;

	internal void Cancel( Guid session ) => pending.Remove( session );

	internal bool CancelReview( Guid session, object admission, Profile buyer, Guid code, double now )
	{
		if ( admission is null || buyer is null || code == Guid.Empty
			|| !pending.TryGetValue( session, out var quote ) || quote.Code != code
			|| !ReferenceEquals( quote.ReviewAdmission, admission ) || !ReferenceEquals( quote.Buyer, buyer ) ) return false;

		// Retire the exact offer even if its deadline passed, just as Take does.
		Cancel( session );
		return Current( quote, now );
	}

	internal PurchaseQuote Issue( Guid session, Profile buyer, ProductDefinition product,
		ShopPrice price, RpSettings settings, double now, object approval = null, object reviewAdmission = null, double? reviewStarted = null )
	{
		Cancel( session );
		foreach ( var offer in pending.Values.Where( x => !Current( x, now ) ).ToArray() )
			Cancel( offer.Session );

		if ( session == Guid.Empty || buyer is null || settings is null || !double.IsFinite( now ) ) return null;
		if ( !Purchase.ValidProduct( product.Id ) || CapacityRefusal( buyer, settings, product.Id ) is not null ) return null;
		var receipt = Guid.NewGuid();
		var position = new AccountPosition( buyer.Account, buyer.Sequence, buyer.Balance, buyer.Receipt );
		if ( !Purchase.CanBuy( position, buyer.Inventory, product.Id, price.Cost, StackLimit( price, settings ), receipt, buyer.Cash ) ) return null;

		var quote = new PurchaseQuote( session, Guid.NewGuid(), receipt, buyer, product, price, settings, now,
			CompiledProducts.Find( product.Id ), approval, reviewAdmission, reviewStarted );
		pending.Add( session, quote );
		return quote;
	}

	// A delayed confirmation must never consume a replacement quote. A matching
	// code is consumed before any catalog lookup, storage access or callback.
	internal PurchaseQuote Take( Guid session, string code, double now, object admission = null,
		double? requiredDeadline = null, Profile immediateBuyer = null, double requestTime = 0 )
	{
		if ( code?.Length != 32 || !Guid.TryParseExact( code, "N", out var id )
			|| !pending.TryGetValue( session, out var quote ) || quote.Code != id
			|| (quote.ReviewAdmission is not null && !ReferenceEquals( admission, quote.ReviewAdmission )) ) return null;

		// Only the matching typed offer may use its own issue window.
		if ( requiredDeadline.HasValue && (quote.ReviewAdmission is null || quote.ReviewStarted is not double start
			|| requestTime < start || start + RequestInterval != requiredDeadline.Value
			|| !ReferenceEquals( immediateBuyer, quote.Buyer ) || !Current( quote, now )) ) return null;

		Cancel( session );
		return Current( quote, now ) ? quote : null;
	}
}
