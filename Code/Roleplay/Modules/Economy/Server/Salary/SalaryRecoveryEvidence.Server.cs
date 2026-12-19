#if SERVER
namespace DarkRPNext;

internal readonly record struct SalaryBatchIdentity( Guid InstallationId, Guid AttemptId, Guid BeforeCheckpointId )
{
	internal bool Valid => InstallationId != Guid.Empty && AttemptId != Guid.Empty && BeforeCheckpointId != Guid.Empty;
}

internal enum SalaryStopKind { Unknown, BetweenRows, UncertainReceipt }

internal readonly record struct SalaryStop( SalaryBatchIdentity Batch, SalaryStopKind Kind,
	int ConfirmedCount, Guid UncertainReceipt );

// A fresh verification after the writer has stopped, even if no positions changed.
internal readonly record struct SalaryColdCheckpoint( SalaryBatchIdentity Batch, Guid CheckpointId, bool WriterQuiescent );

// Keep each source's own identity. The reviewer must independently establish
// the currently authorized attempt and cold verification before comparing them.
internal sealed class SalaryRecoveryEvidence
{
	private readonly SalaryBatchIdentity approval;
	private readonly SalaryBatchIdentity submission;
	private readonly SalaryStop stop;
	private readonly SalaryColdCheckpoint cold;
	private readonly AccountPosition[] before;
	private readonly AccountPosition[] verifiedCold;
	private readonly SalaryPosting[] original;
	private readonly SalaryPosting[] attempted;

	internal SalaryRecoveryEvidence( SalaryBatchIdentity approval, AccountPosition[] before, SalaryPosting[] original,
		SalaryBatchIdentity submission, SalaryPosting[] attempted, SalaryStop stop,
		SalaryColdCheckpoint cold, AccountPosition[] verifiedCold )
	{
		// Reject impossible sizes before duplicating input. A full roster may
		// legitimately include more accounts than the 64 selected payees.
		if ( original is not { Length: > 0 and <= 64 } || attempted?.Length != original.Length
			|| before is null || before.Length < original.Length || verifiedCold?.Length != before.Length )
			return;

		this.approval = approval;
		this.submission = submission;
		this.stop = stop;
		this.cold = cold;
		this.before = before.ToArray();
		this.original = original.ToArray();
		this.attempted = attempted.ToArray();
		this.verifiedCold = verifiedCold.ToArray();
	}

	internal bool TryReview( SalaryBatchIdentity expected, Guid expectedColdCheckpointId, out SalaryPosting[] suffix )
	{
		suffix = Array.Empty<SalaryPosting>();
		if ( !expected.Valid || approval != expected || submission != expected || stop.Batch != expected
			|| cold.Batch != expected || !cold.WriterQuiescent || cold.CheckpointId != expectedColdCheckpointId
			|| expectedColdCheckpointId == Guid.Empty || expectedColdCheckpointId == expected.BeforeCheckpointId )
			return false;

		switch ( stop.Kind )
		{
			case SalaryStopKind.BetweenRows when stop.UncertainReceipt == Guid.Empty:
				return SalaryReconciliation.TryReviewCleanStop( before, original, attempted,
					stop.ConfirmedCount, verifiedCold, out suffix );
			case SalaryStopKind.UncertainReceipt when stop.UncertainReceipt != Guid.Empty:
				var result = new SalaryBatchResult( SalaryBatchStatus.Reconcile, stop.ConfirmedCount, stop.UncertainReceipt );
				return SalaryReconciliation.TryReview( before, original, attempted, result, verifiedCold, out suffix );
			default:
				return false;
		}
	}
}
#endif
