using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Shop page. Reads the catalogue from the host (GameManager.ReadShopListing →
/// ShopListingReply), then buys with RequestShopReview →
/// ShopReviewReply quote, ConfirmPurchase with that exact code, or CancelShopReview. The host decides
/// price, stock and balance; the outcome comes from PurchaseResultReply.
/// </summary>
public partial class DrnShopPage
{
	public sealed record Product( string Id, string Name, int Cost, int Limit, int Owned, string Category );
	private sealed record Review( Guid Request, Guid Code, string Product, int Cost, double Expires, int Units = 1 )
	{
		public long Total => (long)Cost * Units;
	}

	private const string All = "all";
	private const int MaxPages = 25;
	private const int QuoteSeconds = 30;

	// Quantity hooks (DrnShopPage.Quantity.cs, U4-05); they compile away where that file is absent.
	partial void SendReview( Product product, Guid request, ref bool sent );
	partial void ReadUnits( Guid code, int cost, ref int units );
	partial void ResetQuantity();
	partial void NoteConfirm( int units );
	partial void DescribeBought( string name, string message, ref string text );
	partial void HashQuantity( ref HashCode hash );
	partial void UnsubscribeQuantity();
	// Icon hooks (DrnShopPage.Icons.cs): hold a new catalogue behind the loading state while its icons decode.
	partial void HoldForIcons( ref bool hold );
	partial void StepIcons();
	partial void DropIcons();
	private const double ReplySeconds = 6;

	private readonly List<Product> products = new();
	private int catalogueRevision;
	private Guid token;
	private int page;
	private bool loading;
	private bool failed;
	private double requestedAt;
	// The host paces listing requests at 0.25 s and drops faster ones silently, so later pages wait a little.
	private const double PageGap = 0.3;
	private const double PageRetrySeconds = 2;
	private const int PageRetries = 2;
	private int retries;
	private int queuedPage;
	private double queuedAt;
	private string filter = "";
	private string category = All;
	private string selectedId;
	private bool waiting;
	private Guid pendingRequest;
	private Guid retiredRequest;
	private double pendingSince;
	private Review review;
	private (Guid Code, string Product, double Sent)? bought;
	private bool started;
	private CityOverlay.Audience audience;
	private long account;
	private bool Bound => audience is { IsBound: true } && audience.Local.SteamId.Value == account;

	public DrnShopPage() => AddClass( "drn-shop-page" );

	// One-shot product handoff (CityGuide.TryOpenShopProduct, an addon's "view this product"). Selection only:
	// no quote, no purchase. Applied once the catalogue is here; dropped if the product isn't listed.
	private static (string Id, double Until)? prefill;

	/// <summary>Select this product the next time the page has its catalogue. Unused handoffs expire after 10 s.</summary>
	public static void PrefillProduct( string productId ) =>
		prefill = string.IsNullOrWhiteSpace( productId ) ? null : (productId.Trim(), RealTime.NowDouble + 10);

#if !SERVER
	// Cash and bank when the server runs banking (a purchase takes cash first, then bank); else the one wallet.
	private static (long? Cash, long? Bank) Balances => GameManager.LocalBankBalances;
	private static long? Wallet => Balances is { Cash: { } cash, Bank: { } bank } ? cash + bank : GameManager.LocalHudEconomy.Wallet;
#else
	private static (long? Cash, long? Bank) Balances => default;
	private static long? Wallet => null;
#endif

	private string WalletLine => Balances is { Cash: { } cash, Bank: { } bank }
		? $"Cash {DrnFormat.Money( cash )} · Bank {DrnFormat.Money( bank )} · Cash first, then bank"
		: Wallet is { } wallet ? $"Wallet {DrnFormat.Money( wallet )}" : null;

	// Dev-session forcing (rp_dev_page_state shop) lives in the page's .Forced.cs file; these compile away without it.
	partial void ForcePageState( ref DrnPage.Status state );
	partial void TickForced();

	private DrnPage.Status PageState
	{
		get
		{
			var state = Connection.Local is null || GameManager.Current is null || failed ? DrnPage.Status.Error
				: products.Count == 0 && loading ? DrnPage.Status.Loading
				: products.Count == 0 ? DrnPage.Status.Empty
				: DrnPage.Status.Ready;
			ForcePageState( ref state );
			return state;
		}
	}

	private string StateTitle => PageState switch
	{
		DrnPage.Status.Error when Connection.Local is null => "Not connected",
		DrnPage.Status.Error => "The shop didn't load",
		DrnPage.Status.Empty => "Nothing for sale",
		_ => null,
	};

	private string StateDetail => PageState switch
	{
		DrnPage.Status.Error when Connection.Local is null => "Join a server to shop.",
		DrnPage.Status.Error => "The server didn't answer.",
		DrnPage.Status.Empty => "This server lists no products.",
		_ => null,
	};

	private List<DrnTabs.Tab> Tabs
	{
		get
		{
			var tabs = new List<DrnTabs.Tab> { new( All, "All" ) };
			foreach ( var name in products.Select( p => p.Category ).Where( c => !string.IsNullOrWhiteSpace( c ) )
				.Distinct( StringComparer.OrdinalIgnoreCase ).OrderBy( c => c, StringComparer.OrdinalIgnoreCase ) )
				tabs.Add( new( name, Title( name ) ) );
			return tabs;
		}
	}

	private static string Title( string text ) =>
		text.Length == 0 ? text : char.ToUpperInvariant( text[0] ) + text[1..];

	private List<Product> Visible
	{
		get
		{
			var term = filter?.Trim() ?? "";
			return products.Where( p => category == All || string.Equals( p.Category, category, StringComparison.OrdinalIgnoreCase ) )
				.Where( p => term.Length == 0 || p.Name.Contains( term, StringComparison.OrdinalIgnoreCase ) )
				.ToList();
		}
	}

	private Product SelectedProduct => selectedId == null ? null : products.FirstOrDefault( p => p.Id == selectedId );

	private static bool Affordable( Product product ) => Wallet is not { } wallet || wallet >= product.Cost;

	private static bool AtLimit( Product product ) => product.Limit > 0 && product.Owned >= product.Limit;

	private static string Facts( Product product )
	{
		var parts = new List<string> { $"{DrnFormat.Money( product.Cost )} each" };
		if ( product.Limit > 0 ) parts.Add( $"You own {product.Owned} of {product.Limit}" );
		else if ( product.Owned > 0 ) parts.Add( $"You own {product.Owned}" );
		// Survival's built-in table, worded as in Inventory's details. A label only: the host's values decide.
		if ( DrnConsumables.TryGet( product.Id, out var food ) )
		{
			if ( food.Food > 0 ) parts.Add( $"+{food.Food} Food" );
			if ( food.Water > 0 ) parts.Add( $"+{food.Water} Water" );
			if ( food.Stamina > 0 ) parts.Add( $"+{food.Stamina} Stamina" );
		}
		return string.Join( " · ", parts );
	}

	private bool CanReview( Product product ) => Bound && !waiting && review == null && bought == null && Affordable( product ) && !AtLimit( product );

	// How a price is paid on a banking server: cash first, the rest from the bank (the host's Purchase.CashShare rule;
	// it decides again at confirm). Use the full quoted total, including every unit.
	private static string SplitLine( long cost )
	{
		if ( Balances is not { Cash: { } cash, Bank: not null } || cost <= 0 ) return "";
		var fromCash = Math.Min( cash, cost );
		return fromCash == cost ? " · From cash"
			: fromCash == 0 ? " · From bank"
			: $" · {DrnFormat.Money( fromCash )} cash + {DrnFormat.Money( cost - fromCash )} bank";
	}

	private string StatusLine( Product product )
	{
		if ( review is { } quote && quote.Product == product.Id )
			return $"Quote held for {DrnFormat.Duration( Math.Max( 0, (int)Math.Ceiling( quote.Expires - RealTime.NowDouble ) ) )}{SplitLine( quote.Total )}";
		if ( bought is { } sent && sent.Product == product.Id ) return "Buying…";
		if ( AtLimit( product ) ) return "You already have the most you can hold.";
		if ( !Affordable( product ) ) return (Balances.Cash is null ? "Not enough money in your wallet." : "Not enough cash and bank money.");
		return null;
	}

	private string StatusClass => review != null ? "drn-caption" : "drn-caption drn-warning-text";

	private void Select( Product product )
	{
		if ( !Bound || selectedId == product.Id || !products.Contains( product ) ) return;
		RetireReview();
		selectedId = product.Id;
	}

	private void RetireReview()
	{
		if ( waiting ) retiredRequest = pendingRequest;
		waiting = false;
		CancelReview();
		ResetQuantity();
	}

	// The player's Reload or Retry.
	private void Refresh() => Reload();

	private void Reload()
	{
		token = Guid.Empty;
		failed = false;
		DropIcons();
		QueuePage( 1 );
	}

	private void QueuePage( int number )
	{
		queuedPage = number;
		queuedAt = RealTime.NowDouble + PageGap;
		loading = true;
		requestedAt = queuedAt;
	}

	private void RequestPage( int number )
	{
		var now = RealTime.NowDouble;
		if ( !Bound || !double.IsFinite( now ) ) return;
		if ( !DrnListingPace.TryBegin( audience, account, now, out var due ) )
		{
			queuedAt = requestedAt = due;
			return;
		}
		var firstRead = page == 0;
		queuedPage = 0;
		page = number;
		token = Guid.NewGuid();
		loading = true;
		requestedAt = now;
		Subscribe();
#if !SERVER
		GameManager.ReadShopListing( "", number, token );
#endif
		// Only the editor answers inline. Give a connected host its full reply window.
		if ( firstRead && DrnDevSession.Active && loading && queuedPage == 0 && token != Guid.Empty )
			QueuePage( 1 );
	}

	private readonly List<Product> incoming = new();

	private void ReceivePage( Guid reply, int number, bool hasNext, string payload )
	{
		if ( !Bound || reply == Guid.Empty || reply != token || number != page ) return;
		token = Guid.Empty;
		queuedPage = 0;
		retries = 0;
		if ( number == 1 ) incoming.Clear();
		foreach ( var product in Parse( payload ) )
			if ( incoming.All( p => p.Id != product.Id ) ) incoming.Add( product );
		if ( hasNext && number < MaxPages )
		{
			QueuePage( number + 1 );
			return;
		}
		var hold = false;
		HoldForIcons( ref hold );
		if ( !hold ) ShowCatalogue();
	}

	private void ShowCatalogue()
	{
		// Swap in the full catalogue at once so the grid never shows half a refresh.
		if ( SelectedProduct is { } current && !incoming.Contains( current ) ) RetireReview();
		products.Clear();
		products.AddRange( incoming );
		catalogueRevision++;
		loading = false;
		if ( selectedId != null && products.All( p => p.Id != selectedId ) ) selectedId = null;
		if ( category != All && products.All( p => !string.Equals( p.Category, category, StringComparison.OrdinalIgnoreCase ) ) )
			category = All;
	}

	/// <summary>Lines of "id\tname\tcost\tlimit\towned\tcategory". Bad lines are skipped.</summary>
	internal static IEnumerable<Product> Parse( string payload )
	{
		if ( string.IsNullOrEmpty( payload ) ) yield break;
		foreach ( var line in payload.Split( '\n' ) )
		{
			var f = line.Split( '\t' );
			if ( f.Length < 5 || !AddonMetadata.ValidId( f[0] ) || string.IsNullOrWhiteSpace( f[1] )
				|| !int.TryParse( f[2], NumberStyles.None, CultureInfo.InvariantCulture, out var cost ) || cost <= 0
				|| !int.TryParse( f[3], NumberStyles.None, CultureInfo.InvariantCulture, out var limit )
				|| !int.TryParse( f[4], NumberStyles.None, CultureInfo.InvariantCulture, out var owned ) ) continue;
			yield return new Product( f[0], f[1].Trim(), cost, limit, owned, f.Length > 5 ? f[5].Trim() : "" );
		}
	}

	private void RequestReview( Product product )
	{
		if ( SelectedProduct is not { } current || product.Id != current.Id || !CanReview( current ) ) return;
		product = current;
		waiting = true;
		pendingRequest = Guid.NewGuid();
		pendingSince = RealTime.NowDouble;
		SubscribeReview();
		var sent = false;
		SendReview( product, pendingRequest, ref sent );
		if ( !sent ) GameManager.RequestShopReview( product.Id, pendingRequest );
	}

	private void ReceiveReview( Guid request, string productId, int cost, Guid code )
	{
		if ( !Bound ) return;
		if ( request != Guid.Empty && request == retiredRequest )
		{
			retiredRequest = Guid.Empty;
			GameManager.CancelShopReview( code );
			return;
		}
		if ( !waiting || request != pendingRequest ) return;
		waiting = false;
		if ( SelectedProduct is not { } current || productId != current.Id || current.Cost != cost || AtLimit( current ) )
		{
			GameManager.CancelShopReview( code );
			ResetQuantity();
			Notify( DrnNotifyKind.Warning, "The listing changed. Review the item again." );
			Reload();
			return;
		}
		var units = 1;
		ReadUnits( code, cost, ref units );
		if ( units < 1 )
		{
			GameManager.CancelShopReview( code );
			ResetQuantity();
			Notify( DrnNotifyKind.Warning, "The quantity couldn't be verified. Review the item again." );
			return;
		}
		review = new( request, code, productId, cost, RealTime.NowDouble + QuoteSeconds, units );
	}

	// The host refused to quote (balance, limit, profile). Show its reason now and refresh owned counts.
	private void ReceiveRefusal( Guid request, string message )
	{
		if ( !Bound || !waiting || request != pendingRequest ) return;
		waiting = false;
		Notify( DrnNotifyKind.Warning, DrnCommerceText.Reason( message, "The server didn't quote this item." ) );
		Reload();
	}

	private void ConfirmReview()
	{
		if ( review is not { } quote ) return;
		if ( !Bound || SelectedProduct is not { } item || item.Id != quote.Product || item.Cost != quote.Cost || AtLimit( item ) )
		{
			CancelReview();
			return;
		}
		review = null;
		if ( RealTime.NowDouble >= quote.Expires )
		{
			Notify( DrnNotifyKind.Warning, "That quote expired. Buy again for a new one." );
			return;
		}
		// Record and listen first: the editor dev host answers inside the send call.
		bought = (quote.Code, quote.Product, RealTime.NowDouble);
		NoteConfirm( quote.Units );
		SubscribeResult();
		GameManager.ScreenConfirmPurchase( quote.Code.ToString( "N" ) );
	}

	private void ReceivePurchaseResult( Guid code, bool completed, string message )
	{
		if ( !Bound || bought is not { } done || code != done.Code ) return;
		bought = null;
		if ( completed )
		{
			var name = products.FirstOrDefault( p => p.Id == done.Product )?.Name ?? "the item";
			var text = $"Bought {name}.";
			DescribeBought( name, message, ref text );
			Notify( DrnNotifyKind.Money, text );
			Reload();
			return;
		}
		Notify( DrnNotifyKind.Warning, DrnCommerceText.Reason( message, "The purchase didn't go through." ) );
	}

	private void CancelReview()
	{
		if ( review is not { } quote ) return;
		review = null;
		if ( Bound ) GameManager.CancelShopReview( quote.Code );
	}

	private static void Notify( DrnNotifyKind kind, string text ) => DrnNotify.Show( kind, text, key: "shop" );

	public override void Tick()
	{
		base.Tick();
		TickForced();
		if ( started && !Bound )
		{
			// Never withdraw a previous session's quote through a replacement manager.
			Unsubscribe();
			UnsubscribeQuantity();
			ResetQuantity();
			audience = null;
			started = waiting = loading = failed = false;
			queuedPage = page = retries = 0;
			token = pendingRequest = retiredRequest = Guid.Empty;
			review = null;
			bought = null;
			selectedId = null;
			DropIcons();
			products.Clear();
			incoming.Clear();
		}
		if ( !started )
		{
			if ( Connection.Local is not { } local || !CityOverlay.HasSession( GameManager.Current, local.Id ) ) return;
			audience = new( GameManager.Current, local, local.Id );
			account = local.SteamId.Value;
			started = true;
			Reload();
			queuedAt = requestedAt = RealTime.NowDouble; // First read uses only the remaining shared wait.
		}
		var now = RealTime.NowDouble;
		if ( queuedPage > 0 && now >= queuedAt ) RequestPage( queuedPage );
		StepIcons();
		if ( prefill is { } handoff && !loading && (products.Count > 0 || failed) )
		{
			prefill = null;
			// Never replace an open quote or a pending review.
			if ( now <= handoff.Until && review == null && !waiting && products.FirstOrDefault( p => p.Id == handoff.Id ) is { } match )
			{
				filter = "";
				category = All;
				Select( match );
			}
		}
		if ( loading && now - requestedAt > PageRetrySeconds )
		{
			// A request inside the host's 0.25 s pacing is dropped without a reply: ask again before giving up.
			if ( retries < PageRetries ) { retries++; QueuePage( page ); }
			else
			{
				retries = 0;
				loading = false;
				token = Guid.Empty;
				failed = products.Count == 0;
			}
		}
		if ( waiting && now - pendingSince > ReplySeconds )
		{
			waiting = false;
			Notify( DrnNotifyKind.Error, "The server didn't quote this item. Check your balance and limit." );
		}
		if ( review is { } quote && now >= quote.Expires )
		{
			review = null;
			Notify( DrnNotifyKind.Warning, "That quote expired. Buy again for a new one." );
		}
		// The host can drop a confirmation silently (pacing, profile not ready); no result means no answer.
		if ( bought is { } done && now - done.Sent > ReplySeconds )
		{
			bought = null;
			Notify( DrnNotifyKind.Error, "No answer from the server. Check your inventory before buying again." );
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( PageState );
		hash.Add( Wallet );
		hash.Add( Balances );
		hash.Add( filter );
		hash.Add( category );
		hash.Add( selectedId );
		// A refresh can replace a row with an equal value. Rebind the stepper to the new instance.
		hash.Add( catalogueRevision );
		hash.Add( waiting );
		hash.Add( bought );
		hash.Add( review );
		if ( review is { } quote ) hash.Add( (int)Math.Ceiling( quote.Expires - RealTime.NowDouble ) );
		foreach ( var product in products ) hash.Add( product );
		HashQuantity( ref hash );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		UnsubscribeQuantity();
		CancelReview();
		audience = null;
		base.OnDeleted();
	}

#if !SERVER
	private bool subscribed, reviewSubscribed, resultSubscribed;
#endif

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.ShopListingReply += ReceivePage;
#endif
	}

	private void SubscribeReview()
	{
#if !SERVER
		if ( reviewSubscribed ) return;
		reviewSubscribed = true;
		GameManager.ShopReviewReply += ReceiveReview;
		GameManager.ShopReviewRefused += ReceiveRefusal;
#endif
	}

	private void SubscribeResult()
	{
#if !SERVER
		if ( resultSubscribed ) return;
		resultSubscribed = true;
		GameManager.PurchaseResultReply += ReceivePurchaseResult;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( subscribed ) GameManager.ShopListingReply -= ReceivePage;
		if ( reviewSubscribed ) { GameManager.ShopReviewReply -= ReceiveReview; GameManager.ShopReviewRefused -= ReceiveRefusal; }
		if ( resultSubscribed ) GameManager.PurchaseResultReply -= ReceivePurchaseResult;
		subscribed = reviewSubscribed = resultSubscribed = false;
#endif
	}
}

// Both listings share the host's per-session NextRequest. Remember only the last
// local send across remounts, never rows or permission. Other host activity can
// still consume the slot, so the normal unanswered-read retries remain necessary.
internal static class DrnListingPace
{
	private static readonly WeakReference<GameManager> manager = new( null );
	private static readonly WeakReference<Connection> local = new( null );
	private static Guid recipient;
	private static long account;
	private static double sentAt;

	internal static bool TryBegin( CityOverlay.Audience viewer, long steamId, double now, out double due )
	{
		due = sentAt + 0.25;
		if ( now >= sentAt && now < due && recipient == viewer.Id && account == steamId
			&& manager.TryGetTarget( out var owner ) && ReferenceEquals( owner, viewer.Owner )
			&& local.TryGetTarget( out var connection ) && ReferenceEquals( connection, viewer.Local ) )
			return false;

		manager.SetTarget( viewer.Owner );
		local.SetTarget( viewer.Local );
		recipient = viewer.Id;
		account = steamId;
		sentAt = now;
		return true;
	}
}
