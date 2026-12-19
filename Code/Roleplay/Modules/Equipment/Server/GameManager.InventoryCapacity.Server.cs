using DarkRPNext;

public sealed partial class GameManager
{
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
		using ( Rpc.FilterInclude( caller ) )
			ReceiveInventoryCapacity( caller.Id, request, used, InventoryTransfer.MaxStacks, (int)Math.Min( units, int.MaxValue ) );
	}
}
