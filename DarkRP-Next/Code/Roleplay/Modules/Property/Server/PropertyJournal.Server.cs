#nullable enable
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DarkRPNext;

/// <summary>
/// Single writer for all maps. Recover before use. Storage errors throw and disable access until
/// a complete replay succeeds. A false mutation result means the request was rejected.
/// </summary>
internal abstract partial class PropertyJournal( Func<Guid, PropertyActor> resolve )
{
	protected const string DirectoryName = "drn_property/titles";
	protected abstract IEnumerable<string> Files();
	protected abstract byte[] Read( string path );
	protected abstract void Create( string path, byte[] bytes );

	private sealed record Row( int Version, long Sequence, byte[] Previous, string MapId, string GroupId,
		long Revision, long? Owner, bool World, PropertyGrant[] Grants,
		[property: JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingDefault )] Guid TransactionId = default,
		[property: JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingDefault )] Guid ReleaseId = default,
		[property: JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingDefault )] long Seller = 0,
		[property: JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingDefault )] int Refund = 0 );
	private sealed record Entry( Row Data, byte[] Digest );
	private static readonly JsonSerializerOptions Options = new()
	{
		AllowDuplicateProperties = false,
		RespectRequiredConstructorParameters = true
	};

	private Dictionary<PropertyKey, PropertySnapshot> titles = new();
	private object replayIdentity = new();
	private long sequence;
	private byte[] digest = [];
	private bool busy;
	// The binding guard can read titles while the writer is busy. Exports additionally require an idle writer.
	internal bool Ready => generation is not null && generation.LogicalCount == acquisitions.Count;

	private static string Name( long index ) => $"{index:D19}.json";

	// Only the explicit first vacancy has a new wire format. A later sale remains v1.
	private static int RowVersion( PropertySnapshot snapshot, Guid transactionId, Guid releaseId = default )
	{
		if ( releaseId != Guid.Empty ) return 4;
		if ( transactionId != Guid.Empty ) return 2;
		return snapshot is { Revision: 1, Owner: null, IsWorld: false } ? 3 : 1;
	}

	private static Entry Encode( PropertySnapshot snapshot, long index, byte[] previous, Guid transactionId,
		PropertyRelease? release = null )
	{
		var row = new Row( RowVersion( snapshot, transactionId, release?.ReleaseId ?? default ), index, previous, snapshot.Key.MapId,
			snapshot.Key.GroupId, snapshot.Revision, snapshot.Owner, snapshot.IsWorld, snapshot.Grants.ToArray(), transactionId,
			release?.ReleaseId ?? default, release?.Seller ?? 0, release?.Refund ?? 0 );
		return new( row, SHA256.HashData( JsonSerializer.SerializeToUtf8Bytes( row, Options ) ) );
	}

	/// <summary>Publish only a complete validated history, including groups absent from the current catalog.</summary>
	internal void Recover()
	{
		if ( busy ) throw new InvalidOperationException( "Property journal is busy." );
		busy = true;
		generation = null;
		pending.Clear(); // Even a failed replay ends all in-memory reservations.
		try
		{
			var next = new Dictionary<PropertyKey, PropertySnapshot>();
			var receipts = new Dictionary<Guid, PropertyAcquisition>();
			var releasedRows = new Dictionary<Guid, PropertyRelease>();
			var rowDigests = new List<byte[]>();
			int acquisitionCount = 0;
			long index = 0;
			byte[] previous = [];
			foreach ( var file in Files().OrderBy( name => name, StringComparer.Ordinal ) )
			{
				index = checked(index + 1);
				if ( file != Name( index ) ) throw new InvalidOperationException( $"Expected property row {index}." );
				var bytes = Read( $"{DirectoryName}/{file}" );
				var row = JsonSerializer.Deserialize<Entry>( bytes, Options )?.Data;
				if ( row?.Grants is null ) throw new InvalidOperationException( $"Incomplete property row {index}." );
				var key = new PropertyKey( row.MapId, row.GroupId );
				var snapshot = new PropertySnapshot( key, row.Revision, row.Owner, row.World, row.Grants );
				var release = row.ReleaseId == Guid.Empty ? (PropertyRelease?)null
					: new PropertyRelease( row.ReleaseId, key, row.Revision, row.Seller, row.Refund );
				if ( row.Version != RowVersion( snapshot, row.TransactionId, row.ReleaseId )
					|| !snapshot.Follows( next.GetValueOrDefault( key ), row.Version == 2 )
					|| (release is { } released && (row.TransactionId != Guid.Empty || snapshot.Owner is not null
						|| next.GetValueOrDefault( key )?.Owner != released.Seller || released.Refund < 0
						|| !releasedRows.TryAdd( released.ReleaseId, released ))) )
					throw new InvalidOperationException( $"Invalid title transition at row {index}." );

				// Rebuild the entire canonical entry, including version, index, sorted grants and hash chain.
				var expected = Encode( snapshot, index, previous, row.TransactionId, release );
				if ( !bytes.SequenceEqual( JsonSerializer.SerializeToUtf8Bytes( expected, Options ) )
					|| (index == sequence && !digest.SequenceEqual( expected.Digest )) )
					throw new InvalidOperationException( $"Property history mismatch at row {index}." );
				if ( row.Version == 2 )
				{
					acquisitionCount = checked(acquisitionCount + 1);
					if ( !receipts.TryAdd( row.TransactionId, Receipt( row.TransactionId, snapshot ) ) )
						throw new InvalidOperationException( $"Duplicate property acquisition at row {index}." );
				}
				next[key] = snapshot;
				previous = expected.Digest;
				rowDigests.Add( expected.Digest );
			}
			if ( index < sequence ) throw new InvalidOperationException( "Property history was truncated." );
			replayIdentity = new();
			titles = next;
			acquisitions = receipts;
			releases = releasedRows;
			digests = rowDigests;
			sequence = index;
			digest = previous;
			generation = new Generation( acquisitionCount );
		}
		finally { busy = false; }
	}

	internal PropertySnapshot? Find( PropertyKey key ) => Ready ? titles.GetValueOrDefault( key ) : null;

	/// <summary>Trusted provisioning requires an explicit observation from this recovered journal.</summary>
	internal sealed class MissingTitle( PropertyKey key, object replay, long observedSequence )
	{
		internal PropertyKey Key { get; } = key;
		internal bool Matches( PropertyJournal journal ) =>
			replay == journal.replayIdentity && observedSequence == journal.sequence;
	}

	internal MissingTitle? ObserveMissing( PropertyKey key ) =>
		Ready && !busy && key.Valid && !titles.ContainsKey( key ) ? new( key, replayIdentity, sequence ) : null;

	internal bool ProvisionVacant( MissingTitle expected )
	{
		if ( expected is null || !expected.Matches( this ) ) return false;
		return CreateTitle( expected.Key, null, false );
	}

	/// <summary>Trusted initial assignment only. Null means protected world property, never a purchase.</summary>
	internal bool Initialize( PropertyKey key, long? owner ) => CreateTitle( key, owner, owner is null );

	private bool CreateTitle( PropertyKey key, long? owner, bool world )
	{
		if ( !Ready || busy || !key.Valid || titles.ContainsKey( key ) || owner is <= 0 ) return false;
		busy = true;
		try { return Append( new PropertySnapshot( key, 1, owner, world, [] ) ); }
		finally { busy = false; }
	}

	private bool Current( PropertySnapshot expected ) =>
		!busy && Ready && expected is not null && Find( expected.Key ) == expected;

	internal PropertyDecision Check( PropertySnapshot expected, Guid session, PropertyAction action, bool requestOverride = false )
	{
		if ( !Current( expected ) ) return PropertyDecision.Denied;
		busy = true;
		try
		{
			var access = PropertyAccess.Restore( expected, resolve );
			return access.Check( access.Title, session, action, requestOverride );
		}
		finally { busy = false; }
	}

	internal bool SetCoOwner( PropertySnapshot expected, Guid session, long account, PropertyAction action, bool allow,
		Func<bool>? stillAuthorized = null )
		=> Change( expected, policy => policy.SetCoOwner( policy.Title, session, account, action, allow ), stillAuthorized );

	internal bool Transfer( PropertySnapshot expected, Guid session, long account )
		=> Change( expected, policy => policy.Transfer( policy.Title, session, account ) );

	internal bool Sell( PropertySnapshot expected, Guid session )
		=> Change( expected, policy => policy.Sell( policy.Title, session ) );

	private bool Change( PropertySnapshot expected, Func<PropertyAccess, bool> apply, Func<bool>? stillAuthorized = null )
	{
		if ( !Current( expected ) ) return false;
		busy = true;
		try
		{
			var policy = PropertyAccess.Restore( expected, resolve );
			if ( !apply( policy ) ) return false;
			var next = policy.Capture( expected.Key, checked(expected.Revision + 1) );
			if ( next.Owner == expected.Owner && next.Grants.SequenceEqual( expected.Grants ) )
				return stillAuthorized?.Invoke() ?? true;
			return Append( next, stillAuthorized );
		}
		finally { busy = false; }
	}

	private bool Append( PropertySnapshot next, Func<bool>? stillAuthorized = null, Guid transactionId = default,
		PropertyRelease? release = null )
	{
		var acquisition = transactionId != Guid.Empty;
		if ( acquisition && acquisitions.ContainsKey( transactionId ) ) return false;
		if ( release is { } duplicate && (acquisition || releases.ContainsKey( duplicate.ReleaseId )) ) return false;
		if ( !next.Follows( titles.GetValueOrDefault( next.Key ), acquisition ) ) return false;
		if ( generation is null ) return false;
		var nextCount = checked(generation.LogicalCount + (acquisition ? 1 : 0));
		var index = checked(sequence + 1);
		var entry = Encode( next, index, digest, transactionId, release );
		var bytes = JsonSerializer.SerializeToUtf8Bytes( entry, Options );
		var path = $"{DirectoryName}/{Name( index )}";
		// Recheck after encoding, immediately before the create-only write. Rejection leaves the journal ready.
		if ( stillAuthorized is not null && !stillAuthorized() ) return false;

		// A failed acknowledgement can still leave a complete row. Never retry over it.
		generation = null;
		Create( path, bytes );
		if ( !bytes.SequenceEqual( Read( path ) ) ) throw new InvalidOperationException( $"Property row {index} failed readback." );
		if ( acquisition ) acquisitions.Add( transactionId, Receipt( transactionId, next ) );
		if ( release is { } released ) releases.Add( released.ReleaseId, released );
		digests.Add( entry.Digest );
		titles[next.Key] = next;
		sequence = index;
		digest = entry.Digest;
		generation = new Generation( nextCount );
		Appended?.Invoke( sequence, digest.ToArray() );
		return true;
	}
}
