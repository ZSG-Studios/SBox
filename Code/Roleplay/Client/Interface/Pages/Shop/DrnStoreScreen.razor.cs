using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The store counter screen inside <see cref="DrnStoreOverlay"/> (Docs/Business-Plan.md section 2). Shows the snapshot
/// Stores sent with <c>StoreOpened</c>: who serves (city clerk, the owner's clerk, staff, shift change, closed) and the
/// rows they sell. Buying is <c>RequestStoreReview</c> → <c>StoreReviewReply</c> quote → <c>ConfirmStorePurchase</c>
/// with that code (or <c>CancelStoreReview</c>), answered by <c>StorePurchaseResult</c> or <c>StoreRefused</c>. After a
/// purchase the screen asks the host to open the store again, so prices, stock and held counts are the host's.
/// </summary>
public partial class DrnStoreScreen
{
	private sealed record Review( Guid Request, Guid Code, string Product, int Cost, double Expires );

	private const int QuoteSeconds = 30;
	private const double ReplySeconds = 6;

	/// <summary>The store as the host opened it. A new snapshot keeps the chosen item when it is still listed.</summary>
	[Parameter] public DrnStoreSnapshot Snapshot { get; set; }
	/// <summary>Close the overlay (Close button).</summary>
	[Parameter] public Action Closed { get; set; }

	private string filter = "";
	private string selectedId;
	private bool waiting;
	private Guid pendingRequest;
	private double pendingSince;
	private Review review;
	private (Guid Code, string Product, double Sent)? bought;
	private bool reopening;
	private double reopenedAt;
	private bool staffView;

	private static readonly IReadOnlyList<DrnTabs.Tab> ViewTabs = new List<DrnTabs.Tab>
	{
		new( "buy", "Buy", "shopping_cart" ),
		new( "stock", "Stock", "inventory_2" ),
	};

	// The business behind this counter when the local player may stock or price it there. A store's business id is its
	// site id; the editor dev session's test store answers as Business's dev.store.
	private DrnMyBusiness? StaffBusiness
	{
		get
		{
#if !SERVER
			var site = DrnStoreSite.Find( Game.ActiveScene, Snapshot.Site );
			var ids = new[] { site.IsValid() ? site.SiteId : null, DrnDevSession.Active ? "dev.store" : null };
			foreach ( var mine in GameManager.LocalBusinesses )
				if ( ids.Contains( mine.Id ) && (DrnBusinessRules.Has( mine.Permissions, DrnBusinessPermission.Stock )
					|| DrnBusinessRules.Has( mine.Permissions, DrnBusinessPermission.Prices )) ) return mine;
#endif
			return null;
		}
	}

	public DrnStoreScreen() => AddClass( "drn-store-screen" );

#if !SERVER
	private static (long? Cash, long? Bank) Balances => GameManager.LocalBankBalances;
	private static long? Wallet => Balances is { Cash: { } cash, Bank: { } bank } ? cash + bank : GameManager.LocalHudEconomy.Wallet;
#else
	private static (long? Cash, long? Bank) Balances => default;
	private static long? Wallet => null;
#endif

	// Who serves and at what price, plus the buyer's money: one line.
	private string ServingLine
	{
		get
		{
			var who = Snapshot.Mode switch
			{
				DrnStoreMode.City => $"City clerk · Base price +{DrnStoreRules.CityMarkup}%",
				DrnStoreMode.OwnerAway => $"Clerk on duty · Base price +{Snapshot.Markup}%",
				DrnStoreMode.Staffed => "Staffed · Staff prices",
				DrnStoreMode.Grace => "Changing shift",
				_ => "Closed",
			};
			var money = Balances is { Cash: { } cash, Bank: { } bank }
				? $"Cash {DrnFormat.Money( cash )} · Bank {DrnFormat.Money( bank )}"
				: Wallet is { } wallet ? $"Wallet {DrnFormat.Money( wallet )}" : null;
			return money is null ? who : $"{who} · {money}";
		}
	}

	private DrnPage.Status PageState =>
		!(staffView && StaffBusiness is not null) && Snapshot.Rows.Count == 0 ? DrnPage.Status.Empty : DrnPage.Status.Ready;

	private string StateTitle => Snapshot.Mode switch
	{
		DrnStoreMode.Grace => "Changing shift",
		DrnStoreMode.Closed => "Closed",
		DrnStoreMode.Staffed => "Out of stock",
		_ => "Nothing for sale",
	};

	private string StateDetail => Snapshot.Mode switch
	{
		DrnStoreMode.Grace => "The clerk will be back shortly.",
		DrnStoreMode.Closed => "This store isn't selling right now.",
		DrnStoreMode.Staffed => "The staff have nothing in stock yet. Ask them to restock.",
		_ => "This store has nothing listed.",
	};

	private List<DrnStoreRow> Visible
	{
		get
		{
			var term = filter?.Trim() ?? "";
			return Snapshot.Rows.Where( r => term.Length == 0 || r.Name.Contains( term, StringComparison.OrdinalIgnoreCase ) ).ToList();
		}
	}

	private DrnStoreRow? Selected =>
		selectedId is null ? null : Snapshot.Rows.FirstOrDefault( r => r.ProductId == selectedId ) is { ProductId: not null } row ? row : null;

	private static bool Affordable( DrnStoreRow row ) => Wallet is not { } wallet || wallet >= row.Price;

	private static bool AtLimit( DrnStoreRow row ) => row.Limit > 0 && row.Held >= row.Limit;

	private string Facts( DrnStoreRow row )
	{
		var parts = new List<string>();
		if ( row.Stock >= 0 ) parts.Add( row.Stock == 0 ? "Out of stock" : $"{DrnFormat.Number( row.Stock )} in stock" );
		// A car dealer's limit is the garage size: Held reaches Limit only when the garage is full.
		if ( Snapshot.Kind == DrnStoreKind.Car ) { if ( AtLimit( row ) ) parts.Add( "Garage full" ); }
		else if ( row.Limit > 0 ) parts.Add( $"You own {row.Held} of {row.Limit}" );
		else if ( row.Held > 0 ) parts.Add( $"You own {row.Held}" );
		if ( DrnConsumables.TryGet( row.ProductId, out var food ) )
		{
			if ( food.Food > 0 ) parts.Add( $"+{food.Food} Food" );
			if ( food.Water > 0 ) parts.Add( $"+{food.Water} Water" );
			if ( food.Stamina > 0 ) parts.Add( $"+{food.Stamina} Stamina" );
		}
		return string.Join( " · ", parts );
	}

	// Under the tile. Stock below zero means the city clerk, who never runs out.
	private static string StockLine( DrnStoreRow row ) =>
		row.Stock < 0 ? "In stock" : row.Stock == 0 ? "Out of stock" : $"{DrnFormat.Number( row.Stock )} left";

	// Where the money comes from, while there is nothing else to say.
	private static string PayLine( DrnStoreRow row ) => SplitLine( row.Price ).TrimStart( ' ', '·' );

	// The first item on sale is chosen on opening, so the buy button is there without a first click.
	private void ChooseFirst()
	{
		if ( selectedId is not null || Snapshot.Rows.Count == 0 ) return;
		selectedId = Snapshot.Rows.OrderBy( r => r.Stock == 0 ).First().ProductId;
	}

	private bool CanReview( DrnStoreRow row ) =>
		!waiting && review == null && bought == null && row.Stock != 0 && Affordable( row ) && !AtLimit( row );

	private static string SplitLine( int cost )
	{
		if ( Balances.Cash is not { } cash || cost <= 0 ) return "";
		var fromCash = Math.Min( cash, cost );
		return fromCash == cost ? " · From cash"
			: fromCash == 0 ? " · From bank"
			: $" · {DrnFormat.Money( fromCash )} cash + {DrnFormat.Money( cost - fromCash )} bank";
	}

	private string StatusLine( DrnStoreRow row )
	{
		if ( review is { } quote && quote.Product == row.ProductId )
			return $"Quote held for {DrnFormat.Duration( Math.Max( 0, (int)Math.Ceiling( quote.Expires - RealTime.NowDouble ) ) )}{SplitLine( quote.Cost )}";
		if ( bought is { } sent && sent.Product == row.ProductId ) return "Buying…";
		if ( row.Stock == 0 ) return "Out of stock.";
		if ( AtLimit( row ) ) return Snapshot.Kind == DrnStoreKind.Car ? "Your garage is full." : "You already have the most you can hold.";
		if ( !Affordable( row ) ) return Balances.Cash is null ? "Not enough money in your wallet." : "Not enough cash and bank money.";
		return null;
	}

	private string StatusClass => review != null ? "drn-caption" : "drn-caption drn-warning-text";

	private void Select( DrnStoreRow row )
	{
		if ( selectedId == row.ProductId ) return;
		if ( review is { } quote ) { GameManager.CancelStoreReview( quote.Code ); review = null; }
		selectedId = row.ProductId;
		offerFor = null;
	}

	private void RequestReview( DrnStoreRow row )
	{
		if ( !CanReview( row ) ) return;
		Subscribe();
		waiting = true;
		pendingRequest = Guid.NewGuid();
		pendingSince = RealTime.NowDouble;
		GameManager.RequestStoreReview( Snapshot.Site, row.ProductId, pendingRequest );
	}

	private void ReceiveReview( Guid request, string productId, int cost, Guid code )
	{
		if ( !waiting || request != pendingRequest ) return;
		waiting = false;
		if ( productId != selectedId ) { GameManager.CancelStoreReview( code ); return; }
		review = new( request, code, productId, cost, RealTime.NowDouble + QuoteSeconds );
	}

	private void ReceiveRefusal( Guid request, DrnStoreRefusal refusal )
	{
		if ( waiting && request == pendingRequest )
		{
			waiting = false;
			Notify( DrnNotifyKind.Warning, DrnStoreRules.Reason( refusal ) );
			if ( refusal is DrnStoreRefusal.Changed or DrnStoreRefusal.OutOfStock or DrnStoreRefusal.Closed or DrnStoreRefusal.NotListed ) Reopen();
		}
		else if ( reopening && request == Snapshot.Site )
		{
			reopening = false;
			Notify( DrnNotifyKind.Warning, DrnStoreRules.Reason( refusal ) );
		}
	}

	private void ConfirmReview()
	{
		if ( review is not { } quote ) return;
		review = null;
		if ( RealTime.NowDouble > quote.Expires ) { Notify( DrnNotifyKind.Warning, "That quote expired. Buy again for a new one." ); return; }
		// Record and listen first: the editor dev host answers inside the send call.
		bought = (quote.Code, quote.Product, RealTime.NowDouble);
		Subscribe();
		GameManager.ConfirmStorePurchase( quote.Code );
	}

	private void ReceivePurchase( Guid code, bool done, DrnStoreRefusal refusal, string productId )
	{
		if ( bought is not { } sent || code != sent.Code ) return;
		bought = null;
		if ( done )
		{
			var name = Snapshot.Rows.FirstOrDefault( r => r.ProductId == sent.Product ).Name ?? "the item";
			Notify( DrnNotifyKind.Money, $"Bought {name}." );
		}
		else Notify( DrnNotifyKind.Warning, DrnStoreRules.Reason( refusal ) is { Length: > 0 } reason ? reason : "The purchase didn't go through." );
		Reopen();
	}

	private void CancelReview()
	{
		if ( review is not { } quote ) return;
		review = null;
		GameManager.CancelStoreReview( quote.Code );
	}

	// Ask the host for a fresh snapshot (prices, stock, held counts); it arrives through StoreOpened and replaces Snapshot.
	private void Reopen()
	{
		Subscribe();
		reopening = true;
		reopenedAt = RealTime.NowDouble;
		GameManager.RequestStoreOpen( Snapshot.Site );
	}

	private void Close()
	{
		if ( review is { } quote ) GameManager.CancelStoreReview( quote.Code );
		review = null;
		Closed?.Invoke();
	}

	private static void Notify( DrnNotifyKind kind, string text ) => DrnNotify.Show( kind, text, key: "store" );

	private DrnStoreSnapshot seen;

	public override void Tick()
	{
		base.Tick();
		if ( !ReferenceEquals( seen, Snapshot ) )
		{
			// A new snapshot is the host's answer to Use or Reopen.
			if ( seen is null || seen.Site != Snapshot?.Site )
			{
				selectedId = null; filter = ""; staffView = false; offerFor = null; donateOpen = false;
#if !SERVER
				// Staff see a Stock tab here: make sure the role list is current.
				GameManager.RequestMyBusinesses();
#endif
			}
			seen = Snapshot;
			reopening = false;
			if ( selectedId != null && Snapshot.Rows.All( r => r.ProductId != selectedId ) ) selectedId = null;
			ChooseFirst();
		}
		var now = RealTime.NowDouble;
		SetClass( "buying", !staffView );
		TickOffer( now );
		if ( waiting && now - pendingSince > ReplySeconds ) { waiting = false; Notify( DrnNotifyKind.Error, "The store didn't quote this item. Try again." ); }
		if ( review is { } quote && now > quote.Expires ) { review = null; Notify( DrnNotifyKind.Warning, "That quote expired. Buy again for a new one." ); }
		if ( bought is { } sent && now - sent.Sent > ReplySeconds )
		{
			bought = null;
			Notify( DrnNotifyKind.Error, "No answer from the store. Check your inventory before buying again." );
		}
		if ( reopening && now - reopenedAt > ReplySeconds ) reopening = false;
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( Snapshot );
		hash.Add( Wallet );
		hash.Add( Balances );
		hash.Add( filter );
		hash.Add( selectedId );
		hash.Add( waiting );
		hash.Add( review );
		if ( review is { } quote ) hash.Add( (int)Math.Ceiling( quote.Expires - RealTime.NowDouble ) );
		hash.Add( bought );
		hash.Add( staffView );
		hash.Add( StaffBusiness );
		hash.Add( SellerBusiness );
		hash.Add( HashOffer() );
		hash.Add( donateOpen );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		if ( review is { } quote ) GameManager.CancelStoreReview( quote.Code );
		review = null;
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
		GameManager.StoreReviewReply += ReceiveReview;
		GameManager.StoreRefused += ReceiveRefusal;
		GameManager.StorePurchaseResult += ReceivePurchase;
		GameManager.StoreTradeResult += ReceiveTrade;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.StoreReviewReply -= ReceiveReview;
		GameManager.StoreRefused -= ReceiveRefusal;
		GameManager.StorePurchaseResult -= ReceivePurchase;
		GameManager.StoreTradeResult -= ReceiveTrade;
#endif
	}
}
