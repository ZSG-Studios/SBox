using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// A store's stock and staff prices for its staff: <c>GameManager.RequestStoreStock</c> → <c>StoreStockReply</c>, then
/// <c>RequestStoreRestock</c> and <c>RequestStorePrice</c>, each answered by <c>StoreStaffResult</c> (a refused read too).
/// Shown in the Business page's Stock tab and the store screen's staff tab. Business decides who may stock or price;
/// <see cref="CanStock"/> and <see cref="CanPrice"/> only hide controls the host would refuse.
/// </summary>
public partial class DrnStockPanel
{
	private enum LoadState { Idle, Loading, Ready, Failed }

	private const double ReplySeconds = 6;
	private static readonly int[] UnitPresets = { 1, 5, 10, 25, 50 };
	/// <summary>Most units one restock order may buy (Stores' bound).</summary>
	private const int MaxUnits = 500;

	/// <summary>The store's business id (for stores, the site id).</summary>
	[Parameter] public string Business { get; set; }
	/// <summary>The viewer's role can buy stock wholesale.</summary>
	[Parameter] public bool CanStock { get; set; }
	/// <summary>The viewer's role can set staff prices.</summary>
	[Parameter] public bool CanPrice { get; set; }
	/// <summary>Raised after a restock or price change was applied.</summary>
	[Parameter] public Action Changed { get; set; }

	private List<DrnStoreStockRow> rows = new();
	private LoadState state = LoadState.Idle;
	private string problem;
	private Guid readRequest;
	private double readSince;
	private string loadedFor;

	private string chosen;
	private string unitsText = "10";
	private string priceText = "";

	private Guid pending;
	private string pendingKind;
	private double pendingSince;

	public DrnStockPanel() => AddClass( "drn-stock-panel" );

	private bool Busy => pending != Guid.Empty;

	private DrnStoreStockRow? Chosen =>
		chosen is null ? null : rows.FirstOrDefault( r => r.ProductId == chosen ) is { ProductId: not null } row ? row : null;

	private string Summary
	{
		get
		{
			if ( state != LoadState.Ready || rows.Count == 0 ) return null;
			var stocked = rows.Count( r => r.Stock > 0 );
			return $"{DrnFormat.Count( rows.Count, "product", "products" )} · {stocked} in stock";
		}
	}

	private static string RowDetail( DrnStoreStockRow row ) =>
		$"Sells for {DrnFormat.Money( row.Price )} · Wholesale {DrnFormat.Money( row.BasePrice )} · {(row.Stock == 0 ? "Out of stock" : $"{DrnFormat.Number( row.Stock )} in stock")}";

	private IReadOnlyList<DrnTabs.Tab> UnitTabs =>
		UnitPresets.Select( n => new DrnTabs.Tab( n.ToString( CultureInfo.InvariantCulture ), $"{n}" ) ).ToList();

	private int? Units =>
		int.TryParse( unitsText, NumberStyles.None, CultureInfo.InvariantCulture, out var n ) && n is >= 1 and <= MaxUnits ? n : null;

	private int? Price( DrnStoreStockRow row ) =>
		DrnBusinessRules.ParseAmount( priceText ) is { } p && p >= row.BasePrice && p <= row.MaxPrice ? p : null;

	private string RestockText( DrnStoreStockRow row ) =>
		Units is { } n ? $"Buy {n} for {DrnFormat.Money( (long)n * row.BasePrice )}" : $"Buy 1 to {MaxUnits}";

	private void Choose( DrnStoreStockRow row )
	{
		if ( chosen == row.ProductId ) { chosen = null; return; }
		chosen = row.ProductId;
		priceText = row.Price.ToString( CultureInfo.InvariantCulture );
	}

	private void Load()
	{
		if ( string.IsNullOrEmpty( Business ) ) return;
		Subscribe();
		loadedFor = Business;
		readRequest = Guid.NewGuid();
		readSince = RealTime.NowDouble;
		state = LoadState.Loading;
		problem = null;
#if !SERVER
		GameManager.RequestStoreStock( Business, readRequest );
#endif
	}

	private void Restock( DrnStoreStockRow row )
	{
		if ( Busy || Units is not { } units ) return;
		Begin( "restock" );
#if !SERVER
		GameManager.RequestStoreRestock( Business, row.ProductId, units, pending );
#endif
	}

	private void SetPrice( DrnStoreStockRow row )
	{
		if ( Busy || Price( row ) is not { } price ) return;
		Begin( "price" );
#if !SERVER
		GameManager.RequestStorePrice( Business, row.ProductId, price, pending );
#endif
	}

	private void Begin( string kind )
	{
		Subscribe();
		pending = Guid.NewGuid();
		pendingKind = kind;
		pendingSince = RealTime.NowDouble;
	}

	private void ReceiveStock( Guid request, string business, IReadOnlyList<DrnStoreStockRow> stock )
	{
		if ( request != readRequest || business != Business ) return;
		state = LoadState.Ready;
		rows = stock.ToList();
		if ( Chosen is { } row && !PriceTyped ) priceText = row.Price.ToString( CultureInfo.InvariantCulture );
	}

	// The price field keeps what the player typed across a refresh only while a price change is pending.
	private bool PriceTyped => Busy && pendingKind == "price";

	private void ReceiveResult( Guid request, DrnStoreRefusal refusal, string productId )
	{
		if ( request == readRequest && state == LoadState.Loading )
		{
			state = LoadState.Failed;
			problem = DrnStoreRules.Reason( refusal );
			return;
		}
		if ( request != pending ) return;
		var kind = pendingKind;
		pending = Guid.Empty;
		var good = refusal == DrnStoreRefusal.None;
		var name = rows.FirstOrDefault( r => r.ProductId == productId ).Name ?? "The product";
		DrnNotify.Show( !good ? DrnNotifyKind.Warning : kind == "restock" ? DrnNotifyKind.Money : DrnNotifyKind.Success, good
			? kind == "restock" ? $"Restocked {name}." : $"{name} price saved."
			: DrnStoreRules.Reason( refusal ) is { Length: > 0 } reason ? reason : "That didn't work.", key: "store-stock" );
		if ( !good ) return;
		Changed?.Invoke();
		Load();
	}

	public override void Tick()
	{
		base.Tick();
		if ( GameManager.Current is not null && !string.IsNullOrEmpty( Business ) && loadedFor != Business )
		{
			rows = new();
			chosen = null;
			Load();
		}
		var now = RealTime.NowDouble;
		if ( state == LoadState.Loading && now - readSince > ReplySeconds )
		{
			state = LoadState.Failed;
			problem = "The server didn't answer.";
		}
		if ( Busy && now - pendingSince > ReplySeconds )
		{
			pending = Guid.Empty;
			DrnNotify.Show( DrnNotifyKind.Error, "No answer from the server. Refresh before trying again.", key: "store-stock" );
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( Business );
		hash.Add( CanStock );
		hash.Add( CanPrice );
		hash.Add( state );
		hash.Add( problem );
		hash.Add( chosen );
		hash.Add( unitsText );
		hash.Add( priceText );
		hash.Add( pending );
		foreach ( var row in rows ) hash.Add( row );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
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
		GameManager.StoreStockReply += ReceiveStock;
		GameManager.StoreStaffResult += ReceiveResult;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.StoreStockReply -= ReceiveStock;
		GameManager.StoreStaffResult -= ReceiveResult;
#endif
	}
}
