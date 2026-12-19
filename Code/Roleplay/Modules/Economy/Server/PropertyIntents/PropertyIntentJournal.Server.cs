#nullable enable
using System.Security.Cryptography;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>Agreed historical terms. No authorization, debit or title assignment.</summary>
internal readonly record struct PropertyIntent(
	Guid TransactionId, long Buyer, string MapId, string GroupId, long VacantRevision, int Price )
{
	internal bool Valid => Price > 0 && ValidIdentity( TransactionId, Buyer, MapId, GroupId, VacantRevision );

	// A historical title receipt carries this identity without a price.
	internal static bool ValidIdentity( Guid id, long buyer, string map, string group, long revision ) =>
		id != Guid.Empty && buyer > 0 && revision is > 0 and < long.MaxValue
		&& !string.IsNullOrEmpty( map ) && RpConfig.NormalizeMapId( map ) == map
		&& NamespacedId.IsValid( group );
}

internal enum PropertyIntentResult { Unavailable, Invalid, Missing, Conflict, Recorded, AlreadyRecorded }

/// <summary>One synchronous writer per installation. Recover before use and after any storage exception.</summary>
internal abstract partial class PropertyIntentJournal
{
	protected const string DirectoryName = "drn_property/intents";
	protected abstract IEnumerable<string> Files();
	protected abstract byte[] Read( string path );
	protected abstract void Create( string path, byte[] bytes );

	private sealed record Row( int Version, int Sequence, byte[] Previous, PropertyIntent Intent );
	private sealed record Entry( Row Data, byte[] Digest );
	private static readonly JsonSerializerOptions Options = new()
	{
		RespectRequiredConstructorParameters = true,
		AllowDuplicateProperties = false
	};

	private Dictionary<Guid, PropertyIntent> intents = new();
	private List<byte[]> prefix = new();
	private byte[] tail = [];
	private byte[]? uncertain;
	private bool busy;

	// Each validated sequence contributes exactly one intent. Count the journal prefix
	// independently of the dictionary used to export terms.
	internal sealed class Generation
	{
		internal int LogicalCount { get; }

		public Generation( int logicalCount )
		{
			LogicalCount = logicalCount;
		}
	}

	/// <summary>Opaque match against an independent checkpoint for one idle publication.</summary>
	internal sealed class ContinuityMatch
	{
		private readonly Generation observed;

		private ContinuityMatch( Generation observed ) => this.observed = observed;

		internal static ContinuityMatch? Compare( PropertyIntentJournal journal, long expectedSequence, byte[]? expectedTip,
			bool firstInstallApproved = false )
		{
			if ( journal?.CurrentGeneration is not { } current || expectedTip is null ) return null;

			var count = journal.prefix.Count;
			var tip = journal.tail;
			if ( expectedSequence != count ) return null;
			if ( firstInstallApproved )
				return count == 0 && expectedTip.Length == 0 && tip.Length == 0 ? new( current ) : null;

			return count > 0 && expectedTip.Length == 32 && tip.SequenceEqual( expectedTip ) ? new( current ) : null;
		}

		internal bool IsCurrent( PropertyIntentJournal journal ) => journal?.IsCurrent( observed ) == true;
	}

	private Generation? generation;
	internal Generation? CurrentGeneration =>
		!busy && generation != null && generation.LogicalCount == prefix.Count && generation.LogicalCount == intents.Count
			? generation : null;
	internal bool Ready => CurrentGeneration != null;

	internal bool IsCurrent( Generation? expected ) =>
		expected != null && ReferenceEquals( expected, CurrentGeneration );

	private static string Name( int sequence ) => $"{sequence:D10}.json";
	private static string PathFor( int sequence ) => $"{DirectoryName}/{Name( sequence )}";

	private static byte[] Encode( int sequence, byte[] previous, PropertyIntent intent, out byte[] digest )
	{
		var row = new Row( 1, sequence, previous, intent );
		digest = SHA256.HashData( JsonSerializer.SerializeToUtf8Bytes( row, Options ) );
		return JsonSerializer.SerializeToUtf8Bytes( new Entry( row, digest ), Options );
	}

	private IEnumerable<byte[]> Rows()
	{
		var index = 0;
		foreach ( var name in Files().OrderBy( name => name, StringComparer.Ordinal ) )
		{
			index = checked(index + 1);
			if ( name != Name( index ) ) throw new InvalidOperationException( $"Expected property intent {index}." );
			var bytes = Read( PathFor( index ) );
			if ( index <= prefix.Count && !prefix[index - 1].SequenceEqual( bytes ) )
				throw new InvalidOperationException( $"Property intent {index} changed." );
			yield return bytes;
		}
		if ( index < prefix.Count ) throw new InvalidOperationException( "Property intent history shortened." );
	}

	/// <summary>Rebuild the complete index privately. Never skip a malformed or duplicate row.</summary>
	internal void Recover()
	{
		if ( busy ) throw new InvalidOperationException( "Property intent journal is busy." );
		busy = true;
		generation = null;
		try
		{
			var next = new Dictionary<Guid, PropertyIntent>();
			var rows = new List<byte[]>();
			byte[] previous = [];
			foreach ( var bytes in Rows() )
			{
				var sequence = checked(rows.Count + 1);
				if ( uncertain != null && sequence > prefix.Count && !uncertain.SequenceEqual( bytes ) )
					throw new InvalidOperationException( "Unexpected property intent after uncertain write." );

				var row = JsonSerializer.Deserialize<Entry>( bytes, Options )?.Data;
				if ( row == null || !row.Intent.Valid || !next.TryAdd( row.Intent.TransactionId, row.Intent ) )
					throw new InvalidOperationException( $"Invalid property intent {sequence}." );
				var canonical = Encode( sequence, previous, row.Intent, out previous );
				if ( !canonical.SequenceEqual( bytes ) )
					throw new InvalidOperationException( $"Property intent history mismatch at {sequence}." );
				rows.Add( canonical );
			}
			intents = next;
			prefix = rows;
			tail = previous;
			uncertain = null;
			generation = new( prefix.Count );
		}
		finally { busy = false; }
	}

	/// <summary>Snapshot for trusted reconciliation, including intents for unmounted maps.</summary>
	internal PropertyIntent[] Snapshot()
	{
		if ( !Ready ) throw new InvalidOperationException( "Property intents unavailable." );
		return intents.Values.ToArray();
	}

	private PropertyIntentResult Compare( PropertyIntent request )
	{
		if ( !intents.TryGetValue( request.TransactionId, out var saved ) ) return PropertyIntentResult.Missing;
		return saved == request ? PropertyIntentResult.AlreadyRecorded : PropertyIntentResult.Conflict;
	}

	/// <summary>Last fully recovered or acknowledged state. Does not check external storage changes.</summary>
	internal PropertyIntentResult Status( PropertyIntent request ) =>
		!Ready ? PropertyIntentResult.Unavailable : !request.Valid ? PropertyIntentResult.Invalid : Compare( request );

	/// <summary>Revalidate every historical byte before accepting even an exact retry.</summary>
	internal PropertyIntentResult Record( PropertyIntent request )
	{
		if ( !Ready ) return PropertyIntentResult.Unavailable;
		if ( !request.Valid ) return PropertyIntentResult.Invalid;
		busy = true;
		try
		{
			if ( Rows().Count() != prefix.Count ) throw new InvalidOperationException( "Unexpected property intent append." );
			var status = Compare( request );
			if ( status != PropertyIntentResult.Missing ) return status;

			var sequence = checked(prefix.Count + 1);
			var path = PathFor( sequence );
			var bytes = Encode( sequence, tail, request, out var digest );
			uncertain = bytes;
			Create( path, bytes.ToArray() );
			if ( !bytes.SequenceEqual( Read( path ) ) )
				throw new InvalidOperationException( "Property intent readback failed." );

			intents.Add( request.TransactionId, request );
			prefix.Add( bytes );
			tail = digest;
			uncertain = null;
			generation = new( prefix.Count );
			return PropertyIntentResult.Recorded;
		}
		catch
		{
			generation = null;
			throw;
		}
		finally { busy = false; }
	}
}
