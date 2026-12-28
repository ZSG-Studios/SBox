using System.Text.Json;

namespace DarkRPNext;

/// <summary>One uncertain death-drop or pickup write as stored on disk: the exact <see cref="CashMove"/> to resend and
/// where its drop was. Values are stored; never renumber or rename.</summary>
internal sealed record PendingCashRecord( int Version, long Account, int Kind, int Amount, int Fee, Guid Receipt, Guid Reference,
	float X, float Y, float Z )
{
	internal CashMove Move => new( (CashMoveKind)Kind, Amount, Fee, Receipt, Reference );

	internal bool Valid => Version == 1 && Account > 0 && Kind is (int)CashMoveKind.DeathDrop or (int)CashMoveKind.Pickup
		&& Move.Valid && float.IsFinite( X ) && float.IsFinite( Y ) && float.IsFinite( Z );

	internal static PendingCashRecord From( long account, CashMove move, Vector3 at ) =>
		new( 1, account, (int)move.Kind, move.Amount, move.Fee, move.Receipt, move.Reference, at.x, at.y, at.z );
}

/// <summary>
/// Uncertain death-drop and pickup writes kept across restarts, create-only like the journals. Each write is
/// <c>drn_bank_pending/p-&lt;receipt&gt;.json</c>; once it is resolved, <c>d-&lt;receipt&gt;.json</c> is written before the
/// drop is shown or removed, so a crash in between can lose that drop but never show it twice. Nothing is deleted.
/// Pure: the caller passes the file functions (FileSystem.Data on the host, memory in tests).
/// </summary>
internal sealed class PendingCashStore( Func<string, IEnumerable<string>> files, Func<string, string> read, Action<string, byte[]> create )
{
	internal const string Root = "drn_bank_pending";
	private static readonly JsonSerializerOptions Options = new() { RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false };

	internal static string PendingPath( Guid receipt ) => $"{Root}/p-{receipt:N}.json";
	internal static string DonePath( Guid receipt ) => $"{Root}/d-{receipt:N}.json";

	internal static PendingCashRecord Decode( string json )
	{
		if ( string.IsNullOrEmpty( json ) ) return null;
		try { return JsonSerializer.Deserialize<PendingCashRecord>( json, Options ) is { Valid: true } record ? record : null; }
		catch ( JsonException ) { return null; }
	}

	/// <summary>Save one uncertain write. An exception means it may not be on disk; it still waits in memory.</summary>
	internal void Save( PendingCashRecord record )
	{
		if ( record?.Valid != true ) throw new ArgumentException( "Invalid pending cash row" );
		create( PendingPath( record.Receipt ), JsonSerializer.SerializeToUtf8Bytes( record, Options ) );
	}

	/// <summary>Mark a receipt resolved. Already marked counts as done. An exception means it may not be marked: do not act yet.</summary>
	internal void MarkDone( Guid receipt )
	{
		if ( read( DonePath( receipt ) ) is not null ) return;
		create( DonePath( receipt ), System.Text.Encoding.UTF8.GetBytes( "{}" ) );
	}

	/// <summary>Every saved write without a resolved marker, in file-name order. Unreadable files are reported in <paramref name="broken"/> and skipped.</summary>
	internal IReadOnlyList<PendingCashRecord> LoadOpen( out IReadOnlyList<string> broken )
	{
		var names = files( Root ).Select( f => f.Replace( '\\', '/' ).Split( '/' ).Last() ).ToHashSet( StringComparer.Ordinal );
		var open = new List<PendingCashRecord>();
		var bad = new List<string>();
		foreach ( var name in names.Where( n => n.StartsWith( "p-", StringComparison.Ordinal ) ).Order( StringComparer.Ordinal ) )
		{
			if ( names.Contains( "d-" + name[2..] ) ) continue;
			var record = Decode( read( $"{Root}/{name}" ) );
			if ( record is null || name != $"p-{record.Receipt:N}.json" ) bad.Add( name );
			else open.Add( record );
		}
		broken = bad;
		return open;
	}
}
