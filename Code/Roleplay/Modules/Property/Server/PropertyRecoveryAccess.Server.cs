#if SERVER
namespace DarkRPNext;

internal abstract partial class PropertyJournal
{
	// Authorization also runs inside grant writes. A normal grant does not change
	// the acquisition set, but a replay, failed write or new acquisition must close access.
	internal Func<bool> CaptureAcquisitionCheck()
	{
		if ( CurrentGeneration is not { } observed ) return () => false;
		var replay = replayIdentity;
		return () => Ready && ReferenceEquals( replayIdentity, replay )
			&& acquisitions.Count == observed.LogicalCount;
	}
}

internal sealed partial class PropertyTitleLookup
{
	internal bool UsesAccessGate( Func<PropertyKey, bool> gate ) => accessGate?.Allows == gate;
	internal PropertyJournal RecoveryJournal => Live && ReferenceEquals( Get( Scene ), this ) ? journal : null;
}
#endif
