using DarkRPNext;

// The car lot display on the host (R-32): bollards along the street edge when the lot spawns, and one display car per
// bay for what the dealer sells now: the priced cars while the NPC sells, the cars in stock while staff run it, none
// while closed or changing shift. Re-checked every 2 s; cars are rebuilt only when that list changes. Everything is
// placed from the lot anchor (store file Lot: Position, Yaw, Bays), so a re-surveyed lot moves as one.
public sealed partial class GameManager
{
	private const float StoreLotRefreshSeconds = 2f;
	private RealTimeSince sinceStoreLots;

	private GameObject SpawnStoreLotBollards( StoreSiteSpec spec, StoreLotSpec lot )
	{
		try
		{
			var root = BuildStoreLotBollards( Scene, $"drn_store_lot_edge {spec.Id}", lot.Position, lot.Yaw, lot.Bays );
			if ( root is null ) return null;
			root.Enabled = true;
			root.NetworkSpawn();
			return root;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] lot bollards for {spec.Id} not spawned: {error.Message}" );
			return null;
		}
	}

	/// <summary>The car ids a lot shows now, in bay order.</summary>
	private IReadOnlyList<string> StoreLotListed( StoreSpawn spawn )
	{
		if ( spawn.Spec.Lot is not { } lot || spawn.Site is not { } site || !site.IsValid() ) return Array.Empty<string>();
		IEnumerable<string> listed = site.Mode switch
		{
			DrnStoreMode.Staffed => (spawn.Stock?.Stocked ?? Enumerable.Empty<string>()).Where( id => StoreCar( spawn, id ) is not null ),
			_ when DrnStoreRules.NpcSells( site.Mode ) => StoreCarIds( spawn ),
			_ => Enumerable.Empty<string>()
		};
		return DrnStoreLot.Display( listed, lot.Bays );
	}

	private void AdvanceStoreLots()
	{
		if ( sinceStoreLots < StoreLotRefreshSeconds ) return;
		sinceStoreLots = 0;
		foreach ( var spawn in storeSpawns )
		{
			if ( spawn.Spec.Lot is not { } lot ) continue;
			var shown = StoreLotListed( spawn );
			var key = string.Join( ",", shown );
			if ( key == spawn.LotShown && spawn.LotCars.All( x => x.IsValid() ) ) continue;
			ClearStoreLotCars( spawn );
			spawn.LotShown = key;
			for ( var bay = 0; bay < shown.Count; bay++ )
			{
				var model = OwnedVehicleModels.Find( shown[bay] );
				var car = BuildStoreLotCar( Scene, $"drn_store_lot_car {spawn.Spec.Id} {bay}", model,
					StoreLotPose( lot.Position, lot.Yaw, DrnStoreLot.Bay( bay, lot.Bays ) ) );
				if ( car is null ) continue;
				try
				{
					car.Enabled = true;
					car.NetworkSpawn();
					spawn.LotCars.Add( car );
				}
				catch ( Exception error )
				{
					Log.Warning( $"[drn.stores] display car {shown[bay]} at {spawn.Spec.Id} not spawned: {error.Message}" );
					if ( car.IsValid() ) car.Destroy();
				}
			}
		}
	}

	private static void ClearStoreLotCars( StoreSpawn spawn )
	{
		foreach ( var car in spawn.LotCars ) if ( car.IsValid() ) car.Destroy();
		spawn.LotCars.Clear();
		spawn.LotShown = null;
	}
}
