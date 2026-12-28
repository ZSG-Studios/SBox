#nullable enable
namespace DarkRPNext;

/// <summary>One recorded release: the title went from <see cref="Seller"/> to vacant at <see cref="Revision"/>,
/// owing <see cref="Refund"/> to the seller under credit receipt <see cref="ReleaseId"/>.</summary>
internal readonly record struct PropertyRelease( Guid ReleaseId, PropertyKey Key, long Revision, long Seller, int Refund );

internal abstract partial class PropertyJournal
{
	private Dictionary<Guid, PropertyRelease> releases = new();
	private List<byte[]> digests = new();

	/// <summary>Raised after every durable append with the new row count and tip digest, for the host checkpoint.
	/// The journal is still busy here: handlers must not read or write titles, and must not throw.</summary>
	internal event Action<long, byte[]>? Appended;

	/// <summary>Physical row count and the last row's digest. Null while unavailable.</summary>
	internal (long Sequence, byte[] Tip)? Tip => CurrentGeneration is null ? null : (sequence, digest.ToArray());

	/// <summary>
	/// True when this journal still holds the checkpointed row: the same digest at the same position.
	/// Rows after it (a crash before the next checkpoint) are allowed; a shorter or rewritten history is not.
	/// </summary>
	internal bool Extends( long checkpointSequence, byte[] checkpointTip )
	{
		if ( CurrentGeneration is null || checkpointTip is null || checkpointSequence < 0 || checkpointSequence > digests.Count )
			return false;
		if ( checkpointSequence == 0 ) return checkpointTip.Length == 0;
		return digests[(int)checkpointSequence - 1].AsSpan().SequenceEqual( checkpointTip );
	}

	/// <summary>Every recorded release. Null while unavailable.</summary>
	internal IReadOnlyList<PropertyRelease>? CaptureReleases() =>
		CurrentGeneration is null ? null : Array.AsReadOnly( releases.Values.ToArray() );

	/// <summary>Release by the host itself, for a title whose unit no longer exists: the owner need not be online.</summary>
	internal bool ReleaseForConversion( PropertySnapshot expected, Guid releaseId, int refund )
	{
		if ( releaseId == Guid.Empty || refund < 0 || expected.Owner is not long seller || !Current( expected )
			|| releases.ContainsKey( releaseId ) || pending.ContainsKey( expected.Key ) ) return false;
		busy = true;
		try
		{
			var next = new PropertySnapshot( expected.Key, checked(expected.Revision + 1), null, false, Array.Empty<PropertyGrant>() );
			return Append( next, null, default, new PropertyRelease( releaseId, expected.Key, next.Revision, seller, refund ) );
		}
		finally { busy = false; }
	}

	/// <summary>Historical lookup of an acquisition by transaction ID.</summary>
	internal bool HasAcquisition( Guid transactionId ) => acquisitions.ContainsKey( transactionId );

	/// <summary>
	/// The owner gives up the title: one row from owner to vacant carrying the release ID, seller and refund owed.
	/// The caller credits the refund afterwards, using the release ID as the receipt.
	/// </summary>
	internal bool Release( PropertySnapshot expected, Guid session, Guid releaseId, int refund, Func<bool>? stillAuthorized = null )
	{
		if ( releaseId == Guid.Empty || refund < 0 || expected.Owner is not long seller || !Current( expected )
			|| releases.ContainsKey( releaseId ) || pending.ContainsKey( expected.Key ) ) return false;
		busy = true;
		try
		{
			var policy = PropertyAccess.Restore( expected, resolve );
			if ( !policy.Sell( policy.Title, session ) ) return false;
			var next = policy.Capture( expected.Key, checked(expected.Revision + 1) );
			if ( next.Owner is not null || next.Grants.Count != 0 ) return false;
			return Append( next, stillAuthorized, default, new PropertyRelease( releaseId, expected.Key, next.Revision, seller, refund ) );
		}
		finally { busy = false; }
	}
}

internal abstract partial class PropertyJournal
{
	/// <summary>Owned titles that count toward the live property limit.</summary>
	internal int OwnedCount( long account ) => account <= 0 ? 0 : titles.Values.Count( title => title.Owner == account && !IsRetiredHatch( title.Key ) );

	/// <summary>The latest acquisition of this title, or null if it was never bought through the journal.</summary>
	internal PropertyAcquisition? LastAcquisition( PropertyKey key )
	{
		PropertyAcquisition? latest = null;
		foreach ( var acquisition in acquisitions.Values )
			if ( acquisition.Key == key && (latest is null || acquisition.VacantRevision > latest.Value.VacantRevision) )
				latest = acquisition;
		return latest;
	}
}
