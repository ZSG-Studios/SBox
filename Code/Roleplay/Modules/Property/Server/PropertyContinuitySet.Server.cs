#if SERVER
#nullable enable
namespace DarkRPNext;

/// <summary>Three independent checkpoint matches for one paused installation.
/// Does not reconcile receipts, prove checkpoint provenance or authorize any write.</summary>
internal sealed partial class PropertyContinuitySet
{
	/// <summary>Explicit approval for previously unused journals. The default value is invalid.</summary>
	internal enum Installation { Existing = 1, FirstInstall, TitlesOnly }

	/// <summary>External physical row count and canonical SHA256 bytes. Null never means empty.</summary>
	internal sealed class JournalCheckpoint( long sequence, byte[]? sha256 )
	{
		private readonly byte[]? tip = sha256 is { Length: 0 or 32 } ? sha256.ToArray() : null;
		internal long Sequence { get; } = sequence;
		internal byte[]? ExpectedTip => tip?.ToArray();
	}

	/// <summary>Supply all three entries from the same independently verified backup checkpoint.</summary>
	/// <remarks>
	/// Offline, verify the installation, restore point, integrity and freshness against a separately
	/// protected manifest before comparing the paused writers. Never fill gaps from the restore itself.
	/// Each populated entry requires a positive physical row count and the final canonical row's
	/// 32 raw SHA256 bytes, including the previous digest in the hashed data. A hold and settlement
	/// count as two funds rows. An approved unused journal requires zero and an explicit empty array.
	/// Existing requires three populated entries. FirstInstall approves three unused journals.
	/// TitlesOnly approves unused intents and funds alongside populated titles with no acquisitions.
	/// Other mixtures require investigation. Never substitute an empty approval for a missing backup.
	/// Recheck the returned set against the actual writers before reconciliation. Recompare after
	/// append, replay or writer replacement. This input cannot authenticate the manifest itself.
	/// </remarks>
	internal sealed record Checkpoint( Installation Policy, JournalCheckpoint Intents,
		JournalCheckpoint Titles, JournalCheckpoint Funds );

	private readonly PropertyIntentJournal.ContinuityMatch intentMatch;
	private readonly PropertyJournal.ContinuityMatch titleMatch;
	private readonly PropertyFundsJournal.ContinuityMatch fundsMatch;

	private PropertyContinuitySet( PropertyIntentJournal.ContinuityMatch intents,
		PropertyJournal.ContinuityMatch titles, PropertyFundsJournal.ContinuityMatch funds )
	{
		intentMatch = intents;
		titleMatch = titles;
		fundsMatch = funds;
	}

	/// <summary>Compare one trusted external checkpoint under exclusive access to the paused writers.</summary>
	internal static PropertyContinuitySet? Compare( PropertyIntentJournal? intents, PropertyJournal? titles,
		PropertyFundsJournal? funds, Checkpoint? checkpoint )
	{
		if ( intents is null || titles is null || funds is null
			|| checkpoint?.Intents is not { } intent || checkpoint.Titles is not { } title
			|| checkpoint.Funds is not { } funding ) return null;

		// Never infer first installation from an empty directory or a zero supplied count.
		if ( checkpoint.Policy is not (Installation.Existing or Installation.FirstInstall or Installation.TitlesOnly) )
			return null;
		if ( checkpoint.Policy == Installation.TitlesOnly && titles.CurrentGeneration?.LogicalCount != 0 )
			return null; // Historical acquisitions require their intent and payment evidence.

		var firstPayment = checkpoint.Policy is Installation.FirstInstall or Installation.TitlesOnly;
		var firstTitle = checkpoint.Policy == Installation.FirstInstall;
		return Create( intents, titles, funds,
			PropertyIntentJournal.ContinuityMatch.Compare( intents, intent.Sequence, intent.ExpectedTip, firstPayment ),
			PropertyJournal.ContinuityMatch.Compare( titles, title.Sequence, title.ExpectedTip, firstTitle ),
			PropertyFundsJournal.ContinuityMatch.Compare( funds, funding.Sequence, funding.ExpectedTip, firstPayment ) );
	}

	internal static PropertyContinuitySet? Create( PropertyIntentJournal? intents, PropertyJournal? titles,
		PropertyFundsJournal? funds, PropertyIntentJournal.ContinuityMatch? intentMatch,
		PropertyJournal.ContinuityMatch? titleMatch, PropertyFundsJournal.ContinuityMatch? fundsMatch )
	{
		if ( intentMatch is null || titleMatch is null || fundsMatch is null ) return null;

		var set = new PropertyContinuitySet( intentMatch, titleMatch, fundsMatch );
		return set.IsCurrent( intents, titles, funds ) ? set : null;
	}

	// Each match pins a unique generation by reference, including after identical cold replay.
	// Check the funds store's availability before the two in-memory generation comparisons.
	internal bool IsCurrent( PropertyIntentJournal? intents, PropertyJournal? titles, PropertyFundsJournal? funds )
	{
		if ( !Matches( intents, titles, funds ) ) return false;
		return verifyPreHold is null || (ApprovalCurrent() && Matches( intents, titles, funds ));
	}

	private bool Matches( PropertyIntentJournal? intents, PropertyJournal? titles, PropertyFundsJournal? funds ) =>
		intents is not null && titles is not null && funds is not null
		&& fundsMatch.IsCurrent( funds ) && intentMatch.IsCurrent( intents ) && titleMatch.IsCurrent( titles );
}
#endif
