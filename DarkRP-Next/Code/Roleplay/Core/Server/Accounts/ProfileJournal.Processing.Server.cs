using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DarkRPNext;

// Version 9 is processing (P-11): a recipe turns held inputs into an output after a delay. No money moves.
// Stage 0 (start) removes every input in one row and opens the process named by Reference; Items lists the inputs as
//   "product*quantity" joined by ',' in ordinal order, ProductId and Amount the promised output, Time the unix second it is due.
// Stage 1 (finish) closes an open process and credits its output. Stage 2 (refund) closes it and credits its inputs back.
// A process closes at most once and only after it was opened, so units are never doubled or lost; an open process with no
// running job (a restart, a disconnect) is refunded by the host on the owner's next ready session. Like versions 4 and 8,
// each row carries a digest of what it was built from, and replay rebuilds it and rejects any difference.
internal abstract partial class ProfileJournal : IProcessingStore
{
	internal const int MaxProcessInputs = 4;
	internal const int MaxProcessUnits = 64;

	private readonly record struct ProcessRow( AccountPosition Before, int Stage, string Items, string Held, string ProductId,
		int Quantity, long Time, Guid Receipt, Guid Reference );

	/// <summary>The canonical input list, or null when it is invalid (1–4 distinct products, 1–64 units each).</summary>
	internal static string ProcessItems( IEnumerable<KeyValuePair<string, int>> inputs )
	{
		if ( inputs is null ) return null;
		var sorted = new SortedDictionary<string, int>( StringComparer.Ordinal );
		foreach ( var (product, quantity) in inputs )
			if ( !Purchase.ValidProduct( product ) || quantity is < 1 or > MaxProcessUnits || !sorted.TryAdd( product, quantity ) ) return null;
		if ( sorted.Count is < 1 or > MaxProcessInputs ) return null;
		return string.Join( ",", sorted.Select( x => $"{x.Key}*{x.Value}" ) );
	}

	internal static IReadOnlyList<KeyValuePair<string, int>> ParseProcessItems( string items )
	{
		if ( string.IsNullOrEmpty( items ) ) return null;
		var list = new List<KeyValuePair<string, int>>();
		foreach ( var part in items.Split( ',' ) )
		{
			var star = part.IndexOf( '*' );
			if ( star <= 0 || !int.TryParse( part.AsSpan( star + 1 ), System.Globalization.NumberStyles.None,
				System.Globalization.CultureInfo.InvariantCulture, out var quantity ) ) return null;
			list.Add( new( part[..star], quantity ) );
		}
		// Only the canonical spelling is accepted, so one list has exactly one stored form.
		return ProcessItems( list ) == items ? list : null;
	}

	private static string HeldText( AccountIndex index, IEnumerable<KeyValuePair<string, int>> items ) =>
		string.Join( ",", items.Select( x => $"{x.Key}*{index.Holdings.GetValueOrDefault( x.Key )}" ) );

	private static Entry ProcessEntry( AccountIndex index, int stage, string items, string productId, int quantity, long time,
		Guid receipt, Guid reference )
	{
		var before = index.Last;
		if ( before is null || before.Sequence >= int.MaxValue - 1 || receipt == Guid.Empty || reference == Guid.Empty
			|| receipt == reference || time <= 0 || !Purchase.ValidProduct( productId ) || quantity is < 1 or > MaxProcessUnits ) return null;

		IReadOnlyList<KeyValuePair<string, int>> held;
		switch ( stage )
		{
			case 0:
				var inputs = ParseProcessItems( items );
				if ( inputs is null || index.ProcessIds.Contains( reference ) ) return null;
				foreach ( var (product, need) in inputs )
					if ( index.Holdings.GetValueOrDefault( product ) < need ) return null;
				held = inputs;
				break;
			case 1:
				if ( !index.Processes.TryGetValue( reference, out var open ) || items is not null || open.ProductId != productId
					|| open.Quantity != quantity || time < open.Due ) return null;
				held = [new( productId, quantity )];
				if ( index.Holdings.GetValueOrDefault( productId ) > int.MaxValue - quantity ) return null;
				break;
			case 2:
				if ( !index.Processes.TryGetValue( reference, out var refund ) || items != refund.Items || refund.ProductId != productId
					|| refund.Quantity != quantity ) return null;
				held = ParseProcessItems( items );
				foreach ( var (product, back) in held )
					if ( index.Holdings.GetValueOrDefault( product ) > int.MaxValue - back ) return null;
				break;
			default:
				return null;
		}

		return new()
		{
			Version = 9, Account = before.Account, Sequence = before.Sequence + 1, Receipt = receipt,
			Balance = before.Balance, Credit = 0, Stage = stage, Items = items, ProductId = productId, Amount = quantity,
			Time = time, Reference = reference,
			InventoryDigest = Convert.ToBase64String( SHA256.HashData( JsonSerializer.SerializeToUtf8Bytes(
				new ProcessRow( before, stage, items, HeldText( index, held ), productId, quantity, time, receipt, reference ), Options ) ) )
		};
	}

	private static bool ValidProcess( Entry entry, int sequence, AccountIndex index ) =>
		sequence > 0 && entry.Stage is { } stage && entry.ProductId is { } product && entry.Amount is { } quantity
			&& entry.Time is { } time && entry.Reference is { } reference
			&& ProcessEntry( index, stage, entry.Items, product, quantity, time, entry.Receipt, reference ) == entry;

	private static void PublishProcess( AccountIndex index, Entry entry )
	{
		var reference = entry.Reference.Value;
		switch ( entry.Stage )
		{
			case 0:
				foreach ( var (product, quantity) in ParseProcessItems( entry.Items ) )
				{
					var remaining = index.Holdings[product] - quantity;
					if ( remaining == 0 ) index.Holdings.Remove( product );
					else index.Holdings[product] = remaining;
				}
				index.ProcessIds.Add( reference );
				index.Processes.Add( reference, new( entry.Items, entry.ProductId, entry.Amount.Value, entry.Time.Value ) );
				break;
			case 1:
				index.Processes.Remove( reference );
				index.Holdings[entry.ProductId] = checked(index.Holdings.GetValueOrDefault( entry.ProductId ) + entry.Amount.Value);
				break;
			case 2:
				var open = index.Processes[reference];
				index.Processes.Remove( reference );
				foreach ( var (product, quantity) in ParseProcessItems( open.Items ) )
					index.Holdings[product] = checked(index.Holdings.GetValueOrDefault( product ) + quantity);
				break;
		}
	}

	public Profile TryStartProcess( Profile before, IEnumerable<KeyValuePair<string, int>> inputs, string output, int quantity,
		long due, Guid receipt, Guid process )
	{
		var items = ProcessItems( inputs );
		if ( items is null || !Usable( before, receipt ) || process == Guid.Empty ) return null;
		var index = RecoverForMutation( before.Account, receipt, out var history );
		if ( !Matches( index, before, history, receipt ) || history.Contains( process ) || index.Receipts.Contains( process ) ) return null;
		foreach ( var (product, need) in ParseProcessItems( items ) )
			if ( before.Inventory.GetValueOrDefault( product ) != index.Holdings.GetValueOrDefault( product ) || index.Holdings.GetValueOrDefault( product ) < need )
				return null;
		var entry = ProcessEntry( index, 0, items, output, quantity, due, receipt, process );
		if ( entry is null ) return null;
		Append( index, entry );
		return before with { Sequence = entry.Sequence, Receipt = receipt, Inventory = index.Snapshot(), Processes = index.ProcessSnapshot() };
	}

	public Profile TrySettleProcess( Profile before, Guid process, bool finish, long time, Guid receipt )
	{
		if ( !Usable( before, receipt ) || process == Guid.Empty ) return null;
		var index = RecoverForMutation( before.Account, receipt, out var history );
		if ( !Matches( index, before, history, receipt ) || !index.Processes.TryGetValue( process, out var open ) ) return null;
		var entry = finish
			? ProcessEntry( index, 1, null, open.ProductId, open.Quantity, time, receipt, process )
			: ProcessEntry( index, 2, open.Items, open.ProductId, open.Quantity, time, receipt, process );
		if ( entry is null ) return null;
		Append( index, entry );
		return before with { Sequence = entry.Sequence, Receipt = receipt, Inventory = index.Snapshot(), Processes = index.ProcessSnapshot() };
	}

	private bool Usable( Profile before, Guid receipt ) =>
		!inUse && !RosterBlocked && before is not null && before.ValidFor( before.Account ) && before.Account > 0
			&& before.Inventory is not null && receipt != Guid.Empty;

	private static bool Matches( AccountIndex index, Profile before, TransferHistory history, Guid receipt ) =>
		index is not null && index.Last == new AccountPosition( before.Account, before.Sequence, before.Balance, before.Receipt )
			&& index.Cash == before.Cash && !history.Contains( receipt ) && !index.Receipts.Contains( receipt )
			&& !index.PropertyDebits.ContainsKey( receipt );

	/// <summary>Derive a stable identity from text (process ids and their receipts), so a retry never writes a second row.</summary>
	internal static Guid ProcessIdentity( string text ) => new( SHA256.HashData( Encoding.UTF8.GetBytes( text ) )[..16] );
}

/// <summary>An open process: its inputs (canonical text), the promised output and when it is due (unix seconds).</summary>
internal sealed record OpenProcess( string Items, string ProductId, int Quantity, long Due );

internal interface IProcessingStore
{
	/// <summary>Remove all inputs and open <paramref name="process"/> (a version 9 stage 0 row). Null when refused or repeated.</summary>
	Profile TryStartProcess( Profile before, IEnumerable<KeyValuePair<string, int>> inputs, string output, int quantity, long due,
		Guid receipt, Guid process );

	/// <summary>Close an open process: credit its output (<paramref name="finish"/>, only once due) or refund its inputs.</summary>
	Profile TrySettleProcess( Profile before, Guid process, bool finish, long time, Guid receipt );
}

internal interface IProcessingSession
{
	/// <summary>A positive sequence identifies a fresh commitment. Zero means refused or repeated.</summary>
	int TryStartProcess( Guid session, Profile before, IEnumerable<KeyValuePair<string, int>> inputs, string output, int quantity,
		long due, Guid receipt, Guid process );

	/// <summary>A positive sequence identifies a fresh commitment. Zero means refused or repeated.</summary>
	int TrySettleProcess( Guid session, Profile before, Guid process, bool finish, long time, Guid receipt );
}
