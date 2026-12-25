using DarkRPNext;

public sealed partial class GameManager
{
	private readonly PurchaseQuotes purchaseQuotes = new();
	private bool checkingPurchase;

	private bool IsActiveBuyer( Connection caller ) =>
		Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& Scene.IsValid() && Game.ActiveScene == Scene
		&& ProfileReady( caller ) && caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller ) && Connection.All.Contains( caller );

	private bool CanRequestPurchase( Connection caller, out double started, out PurchaseQuote quote,
		bool confirming = false, string code = null )
	{
		started = Time.NowDouble;
		quote = null;
		if ( checkingPurchase || !IsActiveBuyer( caller ) || !double.IsFinite( started ) ) return false;
		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		var throttled = started < session.NextRequest;
		if ( throttled && !confirming ) return false;

		// Consume before settings callbacks. A failed confirmation cannot cancel a replacement offer.
		if ( confirming )
		{
			quote = purchaseQuotes.Take( caller.Id, code, RealTime.NowDouble, session,
				throttled ? session.NextRequest : null, profile, started );
			if ( throttled && quote is null ) return false;
		}
		if ( !throttled ) session.NextRequest = started + PurchaseQuotes.RequestInterval;

		var settings = RpConfig.EnsureLoaded() ? RpConfig.Current : null;
		if ( !IsActiveBuyer( caller ) || !ReferenceEquals( session, sessions[caller.Id] )
			|| !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) ) return false;
		if ( settings?.Enabled( "Characters" ) != true )
		{
			if ( !confirming ) purchaseQuotes.Cancel( caller.Id );
			return false;
		}
		if ( settings.Enabled( "Economy" ) && settings.Enabled( "Commerce" ) && settings.Enabled( "Inventory" ) )
			return true;

		if ( !confirming ) purchaseQuotes.Cancel( caller.Id );
		Reply( caller, "Purchases are unavailable." );
		return false;
	}

	// Browsing can retain the previous catalog after a failed refresh. A debit requires
	// a current approval and an unchanged mounted definition, including after addon rules.
	private bool CurrentPurchaseListing( ShopStartup shop, ProductDefinition product )
	{
		checkingPurchase = true;
		try
		{
			return shop.TryGetApprovedProducts( out var mounted )
				&& mounted.Resolve( product.Id ).Definition == product;
		}
		finally { checkingPurchase = false; }
	}

	// Only explain a verified refusal. Unlimited servers keep their original receipts.
	private static string PurchaseLimitReason( Profile buyer, RpSettings settings, string id, int cost )
	{
		if ( buyer is null || settings is null || (settings.MaxInventoryUnits == 0 && settings.MaxInventoryStacks == 0 && settings.MaxUnitsPerStack == 0) ) return null;
		return PurchaseQuotes.CapacityRefusal( buyer, settings, id )
			?? ((long)buyer.Balance + buyer.Cash < cost ? "Insufficient funds for this item." : null);
	}

	private void IssuePurchaseQuote( Connection caller, string productId, Guid request = default )
	{
		// A refused M-menu review also gets a structured refusal, so the page can show the reason at once.
		void Refuse( string message )
		{
			Reply( caller, message );
			if ( request == Guid.Empty ) return;
			using ( Rpc.FilterInclude( caller ) ) ReceiveShopRefusal( caller.Id, request, message );
		}

		if ( !CanRequestPurchase( caller, out var started, out _ ) ) return;
		purchaseQuotes.Cancel( caller.Id );
		if ( !Purchase.ValidProduct( productId ) )
		{
			Refuse( "Find an ID with rp_shop, then enter rp_buy <pack.product>." );
			return;
		}

		var session = sessions[caller.Id];
		var buyer = Accounts.Get( caller.Id );
		var settings = RpConfig.Current;
		var shop = ShopStartup.Get( Scene );
		var approval = shop?.ApprovalIdentity( productId );
		if ( approval is null || !shop.TryGet( productId, out var product, out var price ) || product.Id != productId
			|| !CurrentPurchaseListing( shop, product ) || !ReferenceEquals( approval, shop.ApprovalIdentity( productId ) ) )
		{
			if ( IsActiveBuyer( caller ) && ReferenceEquals( session, sessions[caller.Id] ) ) Refuse( "Listing unavailable. Check rp_shop." );
			return;
		}

		if ( !IsActiveBuyer( caller ) || !ReferenceEquals( session, sessions[caller.Id] ) ) return;
		if ( !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( buyer, Accounts.Get( caller.Id ) )
			|| !ReferenceEquals( shop, ShopStartup.Get( Scene ) ) )
		{
			Refuse( "Listing or inventory changed. Request a fresh quote." );
			return;
		}
		var quote = purchaseQuotes.Issue( caller.Id, buyer, product, price, settings, RealTime.NowDouble, approval,
			request == Guid.Empty ? null : session, request == Guid.Empty ? null : started );
		if ( quote is null )
		{
			var reason = PurchaseLimitReason( buyer, settings, product.Id, price.Cost );
			Refuse( reason is null ? "Cannot buy this item. Check your balance and inventory limit."
				: $"Cannot buy this item. {reason}" );
			return;
		}

		if ( request != Guid.Empty )
		{
			using ( Rpc.FilterInclude( caller ) )
			{
				ShopQuoteIssued( caller, request, quote );
				ReceiveShopReview( caller.Id, request, quote.Product.Id, quote.Price.Cost, quote.Code );
			}
			return;
		}

		Reply( caller, $"Buy 1 × {product.Id} for {DrnMoney.Exact( price.Cost )}? No charge yet. Confirm within {PurchaseQuotes.Lifetime} seconds with rp_buy_confirm {quote.Code:N}" );
	}

	private void CancelPurchaseReview( Connection caller, Guid quoteCode )
	{
		if ( quoteCode == Guid.Empty || checkingPurchase || !IsActiveBuyer( caller ) ) return;
		var session = sessions[caller.Id];
		// The successful path is already bounded by quote issuance. Allow it during the issue throttle.
		if ( purchaseQuotes.CancelReview( caller.Id, session, Accounts.Get( caller.Id ), quoteCode, RealTime.NowDouble ) )
		{
			Reply( caller, "Purchase review cancelled." );
			return;
		}

		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		Reply( caller, "Purchase review unavailable." );
	}

	// Private reply plus the structured result for the M-menu (GameManager.CommerceResults.Server.cs). The hook
	// compiles away where that file is absent.
	private void PurchaseOutcome( Connection caller, string code, bool completed, string message )
	{
		Reply( caller, message );
		SendPurchaseResult( caller, code, completed, message );
	}

	partial void SendPurchaseResult( Connection caller, string code, bool completed, string message );

	// Shop quantity hooks (Server APIs, U4-05; stackables only). Compile away until Modules/Commerce/*ShopQuantity* implements them.
	partial void ShopQuoteIssued( Connection caller, Guid request, PurchaseQuote quote );
	partial void ShopQuoteCompleted( Connection caller, PurchaseQuote quote, ProductDefinition product, ShopPrice price, ref string message );

	private void CompletePurchase( Connection caller, string code )
	{
		if ( !CanRequestPurchase( caller, out _, out var quote, confirming: true, code: code ) ) return;
		var session = sessions[caller.Id];
		if ( quote is null )
		{
			PurchaseOutcome( caller, code, false, "Quote unavailable. Check rp_inventory before requesting another quote." );
			return;
		}

		var shop = ShopStartup.Get( Scene );
		if ( shop is null || quote.Approval is null || !ReferenceEquals( quote.Approval, shop.ApprovalIdentity( quote.Product.Id ) )
			|| !shop.TryGet( quote.Product.Id, out var product, out var price )
			|| product != quote.Product || price != quote.Price
			|| !ReferenceEquals( quote.Registration, CompiledProducts.Find( product.Id ) ) )
		{
			PurchaseOutcome( caller, code, false, "Listing unavailable or changed. Review rp_shop and request a fresh quote." );
			return;
		}

		bool StillListed() =>
			ReferenceEquals( shop, ShopStartup.Get( Scene ) )
			&& ReferenceEquals( quote.Approval, shop.ApprovalIdentity( product.Id ) )
			&& ReferenceEquals( quote.Registration, CompiledProducts.Find( product.Id ) )
			&& shop.TryGet( product.Id, out var current, out var terms ) && current == product && terms == price;

		// Use only the freshly resolved listing. The session and settings must
		// still be the exact ones that authorized this offer.
		if ( !IsActiveBuyer( caller ) || !ReferenceEquals( session, sessions[caller.Id] ) ) return;
		var buyer = Accounts.Get( caller.Id );
		var settings = RpConfig.Current;
		if ( caller.Id != quote.Session || !ReferenceEquals( buyer, quote.Buyer )
			|| !ReferenceEquals( settings, quote.Settings ) )
		{
			const string changed = "Quote unavailable because your profile or server settings changed.";
			var reason = caller.Id == quote.Session && buyer?.Account == quote.Buyer.Account
				? PurchaseLimitReason( buyer, settings, product.Id, price.Cost ) : null;
			// Never revive a stale offer. Verify discovery only for extra refusal guidance.
			if ( reason is not null )
			{
				var listed = CurrentPurchaseListing( shop, product );
				if ( !IsActiveBuyer( caller ) || !ReferenceEquals( session, sessions[caller.Id] ) ) return;
				if ( !listed || !StillListed() || !PurchaseQuotes.Current( quote, RealTime.NowDouble )
					|| !ReferenceEquals( buyer, Accounts.Get( caller.Id ) ) || !ReferenceEquals( settings, RpConfig.Current ) )
					reason = null;
			}
			PurchaseOutcome( caller, code, false, $"{changed} {reason ?? "Request a fresh quote."}" );
			return;
		}

		var held = quote.Buyer.Inventory.GetValueOrDefault( product.Id );
		bool allowed;
		checkingPurchase = true;
		try { allowed = PurchaseAdmissionRules.CanBuy( Scene, caller, product.Id, price.Cost, held ); }
		finally { checkingPurchase = false; }

		// An addon callback can synchronously replace the offer's dependencies.
		if ( allowed && IsActiveBuyer( caller ) ) allowed = CurrentPurchaseListing( shop, product );
		if ( !IsActiveBuyer( caller ) || caller.Id != quote.Session || !ReferenceEquals( session, sessions[caller.Id] ) ) return;
		if ( !allowed || !PurchaseQuotes.Current( quote, RealTime.NowDouble ) || !StillListed()
			|| quote.Buyer.Inventory.GetValueOrDefault( product.Id ) != held )
		{
			PurchaseOutcome( caller, code, false, "Purchase declined. Review rp_shop before requesting another quote." );
			return;
		}

		buyer = Accounts.Get( caller.Id );
		settings = RpConfig.Current;
		if ( !ReferenceEquals( buyer, quote.Buyer ) || !ReferenceEquals( settings, quote.Settings ) )
		{
			var reason = buyer?.Account == quote.Buyer.Account ? PurchaseLimitReason( buyer, settings, product.Id, price.Cost ) : null;
			PurchaseOutcome( caller, code, false, reason is null ? "Purchase declined. Review rp_shop before requesting another quote."
				: $"Purchase declined. {reason}" );
			return;
		}

		if ( PurchaseLimitReason( quote.Buyer, quote.Settings, product.Id, price.Cost ) is string refusal )
		{
			PurchaseOutcome( caller, code, false, $"Purchase declined. {refusal}" );
			return;
		}

		bool purchased;
		try
		{
			purchased = Accounts.TryPurchase( caller.Id, product.Id, price.Cost, PurchaseQuotes.StackLimit( price, settings ), quote.Receipt );
		}
		catch ( Exception error )
		{
			// A complete row may exist despite a failed acknowledgement.
			Log.Error( error );
			ProfileUnavailable( caller );
			return;
		}

		if ( purchased )
		{
			var committed = Accounts.Get( quote.Session );
			if ( committed is null || committed.Account != quote.Buyer.Account || committed.Receipt != quote.Receipt
				|| committed.Inventory.GetValueOrDefault( product.Id ) != held + 1 ) return;
			checkingPurchase = true;
			try { PurchaseEvents.Publish( Scene, new( committed.Account, committed.Receipt, product.Id, price.Cost, committed.Inventory[product.Id] ) ); }
			finally { checkingPurchase = false; }
		}
		if ( !IsActiveBuyer( caller ) ) return;
		if ( purchased && Accounts.Get( caller.Id ).Receipt != quote.Receipt ) return;
		var message = purchased ? $"Bought 1 × {product.Id} for {DrnMoney.Text( price.Cost )}. See rp_inventory." : "Purchase declined. Check rp_inventory and rp status.";
		if ( purchased ) ShopQuoteCompleted( caller, quote, product, price, ref message );
		PurchaseOutcome( caller, code, purchased, message );
	}
}
