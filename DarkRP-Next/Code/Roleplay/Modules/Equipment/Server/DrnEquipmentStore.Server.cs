#if SERVER
namespace DarkRPNext;

// Saved equipment records (DrnEquipmentState payloads) beside the layouts, with their own revision.
// The on-disk format (drn_equipment/<account>/<0|1>.equipment, DRE1 header) is unchanged.
internal static class DrnEquipmentStore
{
	private static readonly DrnRevisionStore store = new( "drn_equipment", "DRE1", ".equipment" );

	internal static bool TryRead( long account, out long revision, out string payload ) =>
		store.TryRead( account, out revision, out payload );

	internal static bool TryCommit( long account, long expected, string payload, out long revision ) =>
		store.TryCommit( account, expected, payload, out revision );
}
#endif
