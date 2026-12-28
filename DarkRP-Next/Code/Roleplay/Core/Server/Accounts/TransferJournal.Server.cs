using System.Text.Json;

namespace DarkRPNext;

// The intent itself is the commit record. Both postings live in that single file.
// Rebuild the indexes privately on restart, exposing neither leg until both validate.
internal sealed class TransferJournal(
	Func<string, IEnumerable<string>> files,
	Func<string, string> read,
	Action<string, byte[]> create,
	Action<Guid> validateReceipt = null,
	Func<string, IEnumerable<string>> warmFiles = null )
{
	private const string Directory = "drn_transfers";
	// v1 bank pair, v2 cash pair, v3 business entry (Business, no Pair). Null members are never written, so v1 and v2 keep their bytes.
	private sealed record Intent( int Version, int Index,
		[property: System.Text.Json.Serialization.JsonIgnore( Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull )] Transfer Pair = null,
		[property: System.Text.Json.Serialization.JsonIgnore( Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull )] BusinessTransfer Business = null )
	{
		internal LinkedIntent Linked => Pair is not null ? LinkedIntent.From( Pair ) : LinkedIntent.From( Business );
	}
	private static readonly JsonSerializerOptions Options = new()
	{
		RespectRequiredConstructorParameters = true,
		AllowDuplicateProperties = false
	};

	private static string PathFor( int index ) => $"{Directory}/{index}.json";

	private TransferHistory cached;
	private readonly List<string> contents = new();
	internal int Decoded { get; private set; }
	internal bool IsCurrent( TransferHistory history ) => ReferenceEquals( cached, history );

	// Fail closed at every level of the v1 or v2 transfer, including both positions on each leg.
	private static void ValidateFields( JsonElement value, int depth = 0 )
	{
		if ( value.ValueKind != JsonValueKind.Object ) throw new JsonException();
		foreach ( var field in value.EnumerateObject() )
		{
			var known = depth switch
			{
				0 => field.Name is "Version" or "Index" or "Pair" or "Business",
				1 => field.Name is "Receipt" or "Debit" or "Credit" or "Fee" or "Time",
				2 => field.Name is "Before" or "Delta" or "After" or "Cash",
				3 => field.Name is "Account" or "Sequence" or "Balance" or "Receipt",
				_ => false
			};
			if ( !known ) throw new JsonException();
			if ( depth == 0 && field.Name == "Business" ) ValidateBusiness( field.Value );
			else if ( field.Name is "Pair" or "Debit" or "Credit" or "Before" or "After" )
				ValidateFields( field.Value, depth + 1 );
		}
	}

	// Version 3: the same fail-closed field rules for a business entry, its player legs and its account legs.
	private static void ValidateBusiness( JsonElement value )
	{
		static void Fields( JsonElement value, Func<string, bool> known )
		{
			if ( value.ValueKind != JsonValueKind.Object ) throw new JsonException();
			foreach ( var field in value.EnumerateObject() )
				if ( !known( field.Name ) ) throw new JsonException();
		}
		static void Each( JsonElement array, Action<JsonElement> item )
		{
			if ( array.ValueKind != JsonValueKind.Array ) throw new JsonException();
			foreach ( var element in array.EnumerateArray() ) item( element );
		}
		static bool Position( string name ) => name is "Account" or "Sequence" or "Balance" or "Receipt";

		Fields( value, name => name is "Receipt" or "Kind" or "Business" or "Actor" or "Time" or "Players" or "Accounts" or "Outside" );
		if ( value.TryGetProperty( "Players", out var players ) )
			Each( players, leg =>
			{
				Fields( leg, name => name is "Before" or "Delta" or "After" or "CashDelta" );
				if ( leg.TryGetProperty( "Before", out var before ) ) Fields( before, Position );
				if ( leg.TryGetProperty( "After", out var after ) ) Fields( after, Position );
			} );
		if ( value.TryGetProperty( "Accounts", out var accounts ) )
			Each( accounts, leg => Fields( leg, name => name is "Account" or "Before" or "Delta" or "After" ) );
	}

	private Intent Decode( int index, string json )
	{
		try
		{
			Decoded++;
			using var document = JsonDocument.Parse( json );
			ValidateFields( document.RootElement );
			var intent = document.RootElement.Deserialize<Intent>( Options );
			// Version 1 moves bank money and never names Cash; version 2 moves carried cash (both legs Cash: true);
			// version 3 is a business entry with no pair; version 4 is a bank pair with a Fee and/or Time (never Cash).
			if ( intent is null || intent.Index != index ) throw new InvalidOperationException( $"Invalid transfer intent at {index}" );
			if ( intent.Version == 3 )
			{
				if ( intent.Pair is not null || intent.Business?.Valid != true )
					throw new InvalidOperationException( $"Invalid business entry at {index}" );
				return intent;
			}
			if ( intent.Version is not (1 or 2 or 4) || intent.Business is not null || intent.Pair?.Valid != true
				|| (intent.Version == 2) != intent.Pair.Cash || (intent.Version == 4) != intent.Pair.Stamped || (intent.Version == 1 && json.Contains( "\"Cash\"", StringComparison.Ordinal )) )
				throw new InvalidOperationException( $"Invalid transfer intent at {index}" );
			return intent;
		}
		catch ( JsonException e )
		{
			throw new InvalidOperationException( $"Unreadable transfer intent at {index}", e );
		}
	}

	private TransferHistory Replay( out int count, bool stageGrowth = false )
	{
		if ( Tampered ) throw new InvalidOperationException( "Transfer log changed during session" );
		// The warm path reads the writer's own name set (D-78 step 4); cold and frozen checks still list the folder.
		var listing = (warmFiles ?? files)( Directory );
		// A writer-kept set is used as is (no copy), so a warm payment costs the same at any history length.
		var warm = listing is IReadOnlySet<string>;
		IReadOnlySet<string> unique;
		if ( listing is IReadOnlySet<string> set ) { unique = set; count = set.Count; }
		else
		{
			var names = listing.ToArray();
			var listed = new HashSet<string>( names, StringComparer.Ordinal );
			count = names.Length;
			if ( count != listed.Count ) throw new InvalidOperationException( "Duplicate intent filenames" );
			unique = listed;
		}

		// An immutable prefix must still match byte-for-byte as text. File count and
		// tail checks alone miss same-size edits and missing interior receipts.
		if ( cached is not null && count < contents.Count )
			throw new InvalidOperationException( "Transfer log shortened during session" );
		var history = cached ?? new TransferHistory();
		if ( cached is null ) contents.Clear();
		// A suffix found on disk is provisional until its linked profiles validate.
		// Normal warm recovery without growth shares the immutable validated prefix.
		if ( stageGrowth && cached is not null && count > contents.Count )
		{
			history = new TransferHistory();
			for ( int i = 0; i < cached.Count; i++ ) history.Add( cached.IntentAt( i ) );
		}
		// A writer-kept set only changes by this writer's creates (outside changes fail VerifyListing), so its verified prefix needs no
		// per-name check.
		for ( int index = warm && cached is not null ? Math.Min( contents.Count, count ) : 0; index < count; index++ )
		{
			if ( !unique.Contains( $"{index}.json" ) )
				throw new InvalidOperationException( $"Missing transfer at {index}" );
			// Rows this writer already verified this session are trusted here; the rolling verifier (VerifyRolling) re-reads them
			// a few per tick and fails closed on any change (D-78, Docs/Operations/Proposals/TransferHistoryCost.md).
			if ( index < contents.Count ) continue;
			var json = read( PathFor( index ) );
			var linked = Decode( index, json ).Linked;
			validateReceipt?.Invoke( linked.Receipt );
			if ( !history.Add( linked ) )
				throw new InvalidOperationException( $"Conflicting transfer at {index}" );
			contents.Add( json );
		}
		cached = history;
		return history;
	}

	/// <summary>Set when the rolling verifier found a verified row changed or missing; every later replay fails closed.</summary>
	internal bool Tampered { get; private set; }
	private int rollingCursor;

	/// <summary>Re-read up to <paramref name="budget"/> rows already verified this session and compare them byte for byte,
	/// wrapping around. False (and Tampered) on the first changed or missing row. Returns how many rows it read.</summary>
	internal bool VerifyRolling( int budget, out int checkedRows )
	{
		checkedRows = 0;
		if ( Tampered ) return false;
		if ( contents.Count == 0 ) return true;
		for ( ; checkedRows < budget && checkedRows < contents.Count; checkedRows++ )
		{
			if ( rollingCursor >= contents.Count ) rollingCursor = 0;
			var index = rollingCursor++;
			string json;
			try { json = read( PathFor( index ) ); }
			catch ( Exception ) { json = null; }
			if ( json != contents[index] ) { Tampered = true; return false; }
		}
		return true;
	}

	internal readonly record struct ReplayStep( bool Valid, bool ReadRow = false );

	// Called only on a private, empty journal. Publish this instance to the
	// writer only after both legs and the complete profile roster validate.
	internal IEnumerable<ReplayStep> ReplayCold( TransferHistory history )
	{
		if ( cached is not null || contents.Count != 0 || history.Count != 0 )
			throw new InvalidOperationException( "Expected an empty transfer journal." );
		var names = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var name in files( Directory ) ) yield return new( names.Add( name ) );
		for ( var i = 0; i < names.Count; i++ )
		{
			if ( !names.Contains( $"{i}.json" ) ) { yield return new( false ); yield break; }
			var json = read( PathFor( i ) );
			var linked = Decode( i, json ).Linked;
			validateReceipt?.Invoke( linked.Receipt );
			if ( !history.Add( linked ) ) { yield return new( false ); yield break; }
			contents.Add( json );
			yield return new( true, ReadRow: true );
		}
		cached = history;
	}

	// A frozen salary pass may only consume the exact transfer index covered by
	// its checkpoint. Even a valid new suffix needs a new checkpoint.
	internal IEnumerable<ReplayStep> VerifyFrozenRows( TransferHistory expected, int count )
	{
		if ( cached is null || cached != expected || cached.Count != count || contents.Count != count )
		{
			yield return new( false );
			yield break;
		}

		var names = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var name in files( Directory ) )
			yield return new( names.Add( name ) && names.Count <= count );

		yield return new( names.Count == count );
		for ( var i = 0; i < count; i++ )
			yield return new( names.Contains( $"{i}.json" ) && contents[i] == read( PathFor( i ) ), ReadRow: true );
	}

	internal TransferHistory Recover( Action<TransferHistory> validateAccounts )
	{
		var history = Replay( out _ );
		validateAccounts( history );
		return history;
	}

	// A connected component includes every peer that can affect any of its balances.
	// Share its traversal only within this recovery, never across separate reads or writes.
	internal TransferHistory RecoverAccounts( IReadOnlyCollection<long> requested, Action<long, TransferHistory> validate )
	{
		var prior = cached;
		var prefix = prior?.Count ?? 0;
		try
		{
			var history = Replay( out _, stageGrowth: true );
			var visited = new HashSet<long>();
			foreach ( var root in requested )
			{
				if ( visited.Contains( root ) ) continue;
				foreach ( var account in history.LinkedAccounts( root ) )
				{
					visited.Add( account );
					validate( account, history );
				}
			}
			return history;
		}
		catch
		{
			cached = prior;
			contents.RemoveRange( prefix, contents.Count - prefix );
			throw;
		}
	}

	internal bool Append( Transfer pair, Action<TransferHistory> validateAccounts ) =>
		pair is not null && Append( LinkedIntent.From( pair ), validateAccounts );

	internal bool Append( LinkedIntent intent, Action<TransferHistory> validateAccounts )
	{
		return AppendVerified( intent, Replay( out _ ), validateAccounts );
	}

	// Do not expose an append API that accepts a history from a previous call.
	internal bool AppendWithRoster( LinkedIntent pair, IReadOnlyCollection<long> roster,
		Action<long, TransferHistory> inspect, Func<TransferHistory, bool> approve,
		Action<TransferHistory> validateAccounts )
	{
		var history = RecoverAccounts( roster, inspect );
		return approve( history ) && AppendVerified( pair, history, validateAccounts );
	}

	private bool AppendVerified( LinkedIntent pair, TransferHistory history, Action<TransferHistory> validateAccounts )
	{
		var index = history.Count;
		if ( !history.Add( pair ) ) return false;
		// The candidate may now be in both in-memory postings. On any failure
		// discard the index and rebuild from actual storage on the next access.
		try
		{
			validateAccounts( history );
			var intent = pair.Business is { } entry ? new Intent( 3, index, Business: entry ) : new Intent( pair.Pair.Cash ? 2 : pair.Pair.Stamped ? 4 : 1, index, pair.Pair );
			var bytes = JsonSerializer.SerializeToUtf8Bytes( intent, Options );
			create( PathFor( index ), bytes );
			// No reopen of the new file (Ops measured it as nearly all of a payment's time, and a reopen only reaches the OS cache):
			// the written text is what this writer trusts, and the rolling verifier re-reads it from disk within one cycle.
			var json = System.Text.Encoding.UTF8.GetString( bytes );
			if ( Decode( index, json ) != intent ) throw new InvalidOperationException( "Transfer readback mismatch" );
			contents.Add( json );
			return true;
		}
		catch
		{
			cached = null;
			contents.Clear();
			throw;
		}
	}
}
