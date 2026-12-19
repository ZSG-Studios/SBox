#if !SERVER
using DarkRPNext;

/// <summary>Editor dev session stand-in for inventory capacity: the dev profile's stacks against the real limit.</summary>
public sealed partial class GameManager
{
	partial void DevInventoryCapacity( Connection caller, Guid request )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;
		var used = dev.Inventory.Count( pair => pair.Value > 0 );
		var units = dev.Inventory.Where( pair => pair.Value > 0 ).Sum( pair => pair.Value );
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveInventoryCapacity( Connection.Local.Id, request, used, InventoryMaxStacks, units );
	}
}
#endif
