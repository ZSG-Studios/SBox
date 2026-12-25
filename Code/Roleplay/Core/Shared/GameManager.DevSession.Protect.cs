#if !SERVER
using DarkRPNext;

// Editor dev session stand-in for Protect and Unprotect (GameManager.InventoryDiscard.cs): as on the host, the change
// happens only while the reviewed count and lock still match, and it lasts for the session.
public sealed partial class GameManager
{
	private void DevProtectStack( Connection caller, Guid request, string id, int expectedCount, bool expectedPersonal, bool enabled )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty || expectedCount <= 0 || !AddonMetadata.ValidId( id ) ) return;
		var held = dev.Inventory.GetValueOrDefault( id );
		if ( held == expectedCount && dev.ProtectedItems.Contains( id ) == expectedPersonal
			&& (enabled ? dev.ProtectedItems.Add( id ) : dev.ProtectedItems.Remove( id )) )
			dev.InventoryRevision++;
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveReviewedProtectionResult( Connection.Local.Id, request, id, held, dev.ProtectedItems.Contains( id ), false );
	}
}
#endif
