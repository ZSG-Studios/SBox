#nullable enable
namespace DarkRPNext;

internal abstract partial class PropertyJournal
{
	/// <summary>Comparison against independently trusted evidence for one idle journal publication.</summary>
	internal sealed class ContinuityMatch
	{
		private readonly Generation observed;

		private ContinuityMatch( Generation observed ) => this.observed = observed;

		/// <summary>Compare the canonical row digest. Never derive the expectation from this journal.</summary>
		internal static ContinuityMatch? Compare( PropertyJournal journal, long expectedSequence, byte[]? expectedTip,
			bool firstInstallApproved = false )
		{
			if ( journal?.CurrentGeneration is not { } current || journal.sequence != expectedSequence
				|| expectedTip is null ) return null;

			// Before row one there is no digest. Require a deliberate empty tip and separate approval.
			if ( firstInstallApproved )
				return expectedSequence == 0 && expectedTip.Length == 0 && journal.digest.Length == 0
					? new( current ) : null;

			return expectedSequence > 0 && expectedTip.Length == 32 && journal.digest.SequenceEqual( expectedTip )
				? new( current ) : null;
		}

		// Every successful append or replay publishes a new generation, even for identical rows.
		internal bool IsCurrent( PropertyJournal journal ) => journal?.IsCurrent( observed ) == true;
	}
}
