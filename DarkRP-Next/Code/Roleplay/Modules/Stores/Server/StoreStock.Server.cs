using System.Text.Json;

namespace DarkRPNext;

/// <summary>Kind of a stock journal row.</summary>
public enum StoreStockKind : byte
{
	/// <summary>Wholesale stock bought from the business account (+units).</summary>
	Restock = 1,
	/// <summary>One unit sold to a customer (-1).</summary>
	Sold = 2,
	/// <summary>Staff set the shelf price for a product (no unit change).</summary>
	Price = 3,
	/// <summary>Wholesale stock paid for and sent as a courier shipment: Delta units on the way, no unit change yet. It
	/// becomes a Restock row with receipt <see cref="StoreStock.ArrivalReceipt"/> of this row's receipt when it arrives.</summary>
	Ordered = 4
}

/// <summary>One create-only journal row: <c>drn_stores/&lt;site&gt;/&lt;seq&gt;.json</c>. Rows are never rewritten.</summary>
public sealed record StoreStockRow( int Version, long Seq, StoreStockKind Kind, string Product, int Delta, int Price,
	Guid Receipt, long Actor, long Unix )
{
	internal const int CurrentVersion = 1;
}

/// <summary>
/// A staffed store's stock and staff prices, replayed from its journal. Every change is one create-only row keyed by a
/// receipt, so a retried request never counts twice (a repeated receipt is answered as already applied). Units never go
/// below zero. Host and game thread only.
/// </summary>
internal sealed class StoreStock
{
	internal const string Root = "drn_stores";
	internal const int MaxUnits = 10_000;
	private static readonly JsonSerializerOptions options = new() { WriteIndented = false };

	private readonly string site;
	private readonly Dictionary<string, int> units = new( StringComparer.Ordinal );
	private readonly Dictionary<string, int> prices = new( StringComparer.Ordinal );
	private readonly HashSet<Guid> receipts = new();
	private readonly Dictionary<Guid, (string Product, int Units)> ordered = new();
	private long seq;

	/// <summary>False when the journal could not be read; nothing is sold or restocked until a reload succeeds.</summary>
	internal bool Ready { get; private set; }

	internal StoreStock( string siteId ) => site = siteId;

	private string Folder => $"{Root}/{site}";
	private string PathFor( long n ) => $"{Folder}/{n:D10}.json";

	internal int Units( string product ) => product is not null && units.TryGetValue( product, out var n ) ? n : 0;

	/// <summary>The staff price for a product, or null when staff never set one.</summary>
	internal int? StaffPrice( string product ) => product is not null && prices.TryGetValue( product, out var p ) ? p : null;

	internal IEnumerable<string> Stocked => units.Where( x => x.Value > 0 ).Select( x => x.Key ).OrderBy( x => x, StringComparer.Ordinal );

	internal bool Seen( Guid receipt ) => receipts.Contains( receipt );

	/// <summary>The Restock receipt for shipment <paramref name="shipment"/>: its bytes reversed (its own inverse), so one
	/// arrival stocks once and the shipment is found again from the Restock row.</summary>
	internal static Guid ArrivalReceipt( Guid shipment )
	{
		var bytes = shipment.ToByteArray();
		Array.Reverse( bytes );
		return new Guid( bytes );
	}

	/// <summary>What shipment <paramref name="shipment"/> carries while it hasn't arrived, or null.</summary>
	internal (string Product, int Units)? Order( Guid shipment ) => ordered.TryGetValue( shipment, out var o ) ? o : null;

	/// <summary>Units of a product paid for and on the way.</summary>
	internal int OnOrder( string product ) => ordered.Values.Where( x => x.Product == product ).Sum( x => x.Units );

	/// <summary>Apply one row to the in-memory state. False when the row is invalid against it.</summary>
	internal bool Apply( StoreStockRow row )
	{
		if ( row is null || row.Version != StoreStockRow.CurrentVersion || row.Receipt == Guid.Empty
			|| !AddonMetadata.ValidId( row.Product ) || receipts.Contains( row.Receipt ) ) return false;
		var have = Units( row.Product );
		switch ( row.Kind )
		{
			case StoreStockKind.Restock when row.Delta > 0 && have + (long)row.Delta <= MaxUnits:
			case StoreStockKind.Sold when row.Delta == -1 && have >= 1:
				units[row.Product] = have + row.Delta;
				break;
			case StoreStockKind.Price when row.Delta == 0 && row.Price > 0:
				prices[row.Product] = row.Price;
				break;
			case StoreStockKind.Ordered when row.Delta > 0 && have + (long)OnOrder( row.Product ) + row.Delta <= MaxUnits:
				ordered[row.Receipt] = (row.Product, row.Delta);
				break;
			default:
				return false;
		}
		if ( row.Kind == StoreStockKind.Restock ) ordered.Remove( ArrivalReceipt( row.Receipt ) );
		receipts.Add( row.Receipt );
		seq = Math.Max( seq, row.Seq );
		return true;
	}

	/// <summary>Replay the journal. A malformed or conflicting row stops the store (not Ready) rather than guessing.</summary>
	internal bool Load( out string error )
	{
		error = null;
		units.Clear();
		prices.Clear();
		receipts.Clear();
		ordered.Clear();
		seq = 0;
		Ready = false;
		try
		{
			if ( FileSystem.Data.DirectoryExists( Folder ) )
			{
				var files = FileSystem.Data.FindFile( Folder, "*.json" ).OrderBy( x => x, StringComparer.Ordinal ).ToArray();
				foreach ( var file in files )
				{
					var row = JsonSerializer.Deserialize<StoreStockRow>( FileSystem.Data.ReadAllText( $"{Folder}/{file}" ) ?? "", options );
					if ( row is null || $"{row.Seq:D10}.json" != file || !Apply( row ) )
					{
						error = $"{Folder}/{file} is malformed or conflicts with earlier rows";
						return false;
					}
				}
			}
			Ready = true;
			return true;
		}
		catch ( Exception ex )
		{
			error = ex.Message;
			return false;
		}
	}

	/// <summary>Validate, write one create-only row, then apply it. Returns Applied, Repeated (same receipt), Refused or
	/// Failed (storage error: the row may or may not exist; the store reloads before its next change).</summary>
	internal StoreStockResult Append( StoreStockKind kind, string product, int delta, int price, Guid receipt, long actor )
	{
		if ( !Ready ) return StoreStockResult.Failed;
		if ( receipts.Contains( receipt ) ) return StoreStockResult.Repeated;
		var row = new StoreStockRow( StoreStockRow.CurrentVersion, seq + 1, kind, product, delta, price, receipt, actor,
			DateTimeOffset.UtcNow.ToUnixTimeSeconds() );
		// Check against a copy of the rules before touching storage.
		var have = Units( product );
		var valid = receipt != Guid.Empty && AddonMetadata.ValidId( product ) && kind switch
		{
			StoreStockKind.Restock => delta > 0 && have + (long)delta <= MaxUnits,
			StoreStockKind.Sold => delta == -1 && have >= 1,
			StoreStockKind.Price => delta == 0 && price > 0,
			StoreStockKind.Ordered => delta > 0 && have + (long)OnOrder( product ) + delta <= MaxUnits,
			_ => false
		};
		if ( !valid ) return StoreStockResult.Refused;
		try
		{
			FileSystem.Data.CreateDirectory( Folder );
			var path = PathFor( row.Seq );
			if ( FileSystem.Data.FileExists( path ) ) { Ready = false; return StoreStockResult.Failed; }
			FileSystem.Data.WriteAllText( path, JsonSerializer.Serialize( row, options ) );
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] stock row for {site} not written: {error.Message}" );
			Ready = false;
			return StoreStockResult.Failed;
		}
		Apply( row );
		return StoreStockResult.Applied;
	}
}

internal enum StoreStockResult { Applied, Repeated, Refused, Failed }
