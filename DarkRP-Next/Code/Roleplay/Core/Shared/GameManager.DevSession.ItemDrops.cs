#if !SERVER
using DarkRPNext;
using System;
using System.Linq;

/// <summary>
/// Editor dev session stand-in for item dropping (GameManager.ItemDrops.cs): the same requests and replies against the
/// throwaway dev profile, so the Inventory page's Drop action, drag-off-to-drop and the drop key can be seen in play mode.
/// Same per-request rules as the host (owned, unequipped, droppable, rate, reach); a despawned dev drop is simply gone.
/// </summary>
public sealed partial class GameManager
{
	private double devItemDropNext;

	partial void DevItemDrop( Connection caller, Guid request, string product, int quantity, bool held )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;
		void Send( DrnItemDropRefusal code, string id, int count )
		{
			using ( Rpc.FilterInclude( Connection.Local ) ) ReceiveItemDropResult( Connection.Local.Id, request, (int)code, id ?? "", count );
		}
		var now = Time.NowDouble;
		if ( now < devItemDropNext ) { Send( DrnItemDropRefusal.Busy, product, 0 ); return; }
		devItemDropNext = now + 0.5;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || pawn.Health <= 0 ) { Send( DrnItemDropRefusal.NoRoom, product, 0 ); return; }
		var bag = pawn.GetComponent<PlayerInventory>();
		if ( held )
		{
			var active = bag?.ActiveWeapon;
			var prefab = active.IsValid() ? active.GameObject.PrefabInstanceSource ?? "" : "";
			product = devItems.FirstOrDefault( x => x.WeaponPrefab.Length > 0 && DevOwned( dev, x.Id ) > 0
				&& string.Equals( x.WeaponPrefab.TrimStart( '/' ), prefab.TrimStart( '/' ), StringComparison.OrdinalIgnoreCase ) )?.Id;
			quantity = 1;
			if ( product is null ) { Send( DrnItemDropRefusal.NotDroppable, "", 0 ); return; }
		}
		var item = DevItem( product );
		var equipped = dev.Equipped.Values.Count( x => x == product );
		if ( product is not { Length: > 0 and <= 64 } || quantity is < 1 or > ItemDropMaxQuantity
			|| DevOwned( dev, product ) - equipped < quantity ) { Send( DrnItemDropRefusal.NotOwned, product, 0 ); return; }
		if ( item is not null && (item.Actions & DrnItemActions.Discard) == 0 ) { Send( DrnItemDropRefusal.NotDroppable, product, 0 ); return; }
		if ( Scene.GetAll<DrnItemDrop>().Count( x => x.IsValid() && !x.Taken ) >= 8 ) { Send( DrnItemDropRefusal.TooMany, product, 0 ); return; }

		var eye = pawn.EyeTransform;
		var forward = eye.Forward.WithZ( 0 );
		forward = forward.Length < 0.1f ? pawn.WorldRotation.Forward : forward.Normal;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + forward * 64f ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( hit.StartedSolid ) { Send( DrnItemDropRefusal.NoRoom, product, 0 ); return; }
		var at = hit.Hit ? hit.HitPosition - forward * 12f : eye.Position + forward * 64f;
		var drop = DrnItemDrop.Create( Scene, at, product, product,
			item is { Model.Length: > 0 } ? item.Model : DrnItemModels.Held( item?.WeaponPrefab ), 0, Connection.Local.Id );
		if ( drop is null ) { Send( DrnItemDropRefusal.Unavailable, product, 0 ); return; }

		var left = DevOwned( dev, product ) - quantity;
		if ( left > 0 ) dev.Inventory[product] = left; else dev.Inventory.Remove( product );
		dev.InventoryRevision++;
		// A dropped weapon item leaves the hands: DevCarry only adds weapons.
		if ( item is { WeaponPrefab.Length: > 0 } && left <= 0 && bag.IsValid() )
			foreach ( var weapon in bag.Weapons.Where( w => string.Equals( (w.GameObject.PrefabInstanceSource ?? "").TrimStart( '/' ),
				item.WeaponPrefab.TrimStart( '/' ), StringComparison.OrdinalIgnoreCase ) ).ToArray() )
				bag.Remove( weapon );
		drop.Publish( quantity );
		Send( DrnItemDropRefusal.None, product, quantity );
	}

	partial void DevItemPickup( Connection caller, Guid dropId )
	{
		if ( DevSessionFor( caller ) is not { } dev || dropId == Guid.Empty ) return;
		void Send( DrnItemDropRefusal code, string id, int count )
		{
			using ( Rpc.FilterInclude( Connection.Local ) ) ReceiveItemPickupResult( Connection.Local.Id, dropId, (int)code, id ?? "", count );
		}
		var pawn = Player.FindLocalPlayer();
		var drop = DrnItemDrop.Find( Scene, dropId );
		if ( !pawn.IsValid() || pawn.Health <= 0 || drop is null || !(pawn.WorldPosition.Distance( drop.WorldPosition ) <= 150f) )
		{
			Send( DrnItemDropRefusal.Gone, drop?.Product, 0 );
			return;
		}
		drop.Taken = true;
		dev.Inventory[drop.Product] = DevOwned( dev, drop.Product ) + drop.Quantity;
		dev.InventoryRevision++;
		var (product, quantity) = (drop.Product, drop.Quantity);
		drop.GameObject.Destroy();
		if ( pawn.GetComponent<PlayerInventory>() is { } bag && bag.IsValid() ) DevCarry( dev, bag );
		Send( DrnItemDropRefusal.None, product, quantity );
	}
}
#endif
