#if SERVER
namespace DarkRPNext;

// Saved shortcut layouts. The on-disk format (drn_layouts/<account>/<0|1>.layout, DRN1 header) is unchanged.
internal static class DrnLayoutStore
{
	private static readonly DrnRevisionStore store = new( "drn_layouts", "DRN1", ".layout" );

	internal static bool TryRead( long account, out long revision, out string payload ) =>
		store.TryRead( account, out revision, out payload );

	internal static bool TryCommit( long account, long expected, string payload, out long revision ) =>
		store.TryCommit( account, expected, payload, out revision );
}

#endif
