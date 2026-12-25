#if SERVER
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>
/// The five built-in vests, lightest to heaviest. Each is a product and an equippable item for the whole process. Like any
/// other product a server sells them only once they are listed with a price (Docs/Configuration/shop-prices.armor.json).
/// </summary>
internal static class DrnBuiltInArmor
{
	internal static readonly IReadOnlyList<(string Id, string Name, string Tier, int Points, string About)> All = new[]
	{
		("drn.vest_hg1", "Soft vest", "HG1", 20, "A thin vest worn close to the body."),
		("drn.vest_hg2", "Duty vest", "HG2", 40, "A padded vest with closed sides and pouches."),
		("drn.vest_rf1", "Plate carrier", "RF1", 60, "Front and back plates with magazine pouches."),
		("drn.vest_rf2", "Heavy carrier", "RF2", 80, "Adds side plates, shoulder pads and a back pack."),
		("drn.vest_rf3", "Assault armor", "RF3", 100, "Hard plates with shoulder and groin guards."),
	};

	internal static DrnItemDefinition Item( string id, string tier, int points ) => new()
	{
		Id = id, Category = DrnItemCategories.Armor, Slot = DrnEquipmentSlotDefinition.Armor, ArmorPoints = points, ArmorTier = tier,
		Actions = DrnItemActions.Equip | DrnItemActions.Hotbar | DrnItemActions.Discard | DrnItemActions.Protect,
	};

	private static bool registered;

	internal static void Register()
	{
		if ( registered || !Application.IsDedicatedServer || !Networking.IsHost ) return;
		registered = true;
		foreach ( var (id, name, tier, points, about) in All )
		{
			// An addon may already own the ID: it wins, and the vest is simply left out.
			if ( !DrnItems.TryRegister( Item( id, tier, points ), out var item, out var error ) ) { Log.Warning( $"Armor {id}: {error}" ); continue; }
			if ( CompiledProducts.TryRegister( new ProductDefinition( 1, id, name, $"{about} Armor {points}." ), out _, out error ) ) continue;
			item.Dispose();
			Log.Warning( $"Armor {id}: {error}" );
		}
	}
}
#endif
