using DarkRPNext;

public sealed partial class GameManager
{
	private static bool StackableInventoryItem( string productId, bool meal )
	{
		var item = DrnItems.Resolve( productId, meal );
		if ( item.Category is DrnItemCategories.Consumables or DrnItemCategories.Materials ) return true;
		var name = productId[(productId.LastIndexOf( '.' ) + 1)..];
		return item.Category is not (DrnItemCategories.Weapons or DrnItemCategories.Armor or DrnItemCategories.Gear or DrnItemCategories.Tools)
			&& name.StartsWith( "ammo", StringComparison.Ordinal );
	}

	private readonly Dictionary<Guid, double> capacityReads = new();

	private void SendInventoryCapacity( Connection caller, Guid request )
	{
		if ( caller is null || !caller.IsActive || request == Guid.Empty || !Application.IsDedicatedServer || !ProfileReady( caller )
			|| Accounts.Get( caller.Id ) is not { } profile ) return;
		var now = Time.NowDouble;
		if ( capacityReads.TryGetValue( caller.Id, out var next ) && now < next ) return;
		capacityReads[caller.Id] = now + 0.25;
		if ( capacityReads.Count > 512 )
			foreach ( var id in capacityReads.Keys.Where( id => Connection.Find( id ) is null ).ToArray() ) capacityReads.Remove( id );
		var used = 0;
		long units = 0;
		foreach ( var (_, count) in profile.Inventory )
			if ( count > 0 ) { used++; units += count; }
		// The limits the shop enforces. 0 is unlimited, and nothing is shown for it.
		var settings = RpConfig.Current;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveInventoryCapacity( caller.Id, request, used, settings?.MaxInventoryStacks ?? 0,
				(int)Math.Min( units, int.MaxValue ), settings?.MaxInventoryUnits ?? 0 );
	}
}
