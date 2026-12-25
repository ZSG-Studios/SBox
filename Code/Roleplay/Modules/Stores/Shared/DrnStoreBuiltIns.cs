namespace DarkRPNext;

/// <summary>A built-in store site: where its counter stands, which way it faces and the property group that is its
/// building ("" for none). <see cref="MapCounter"/> means the map already has a counter there.</summary>
public sealed record DrnBuiltInStore( string Id, DrnStoreKind Kind, string Title, Vector3 Position, float Yaw,
	string Group, bool MapCounter = false );

/// <summary>Built-in sites per map, used while the map has no store file. In Shared so the editor dev session, which
/// has no server code, can place the same counters. Positions come from surveys (Modules/Stores/README.md); staff can
/// add more with rp_store_add.</summary>
public static class DrnStoreBuiltIns
{
	// Downtown survey (Docs/Downtown/Sites.md), including gun clerk clearance: the counter's back edge on the floor, yaw toward the customer.
	// Parker's and the corner shop already have the map's own counter, so ours is only the invisible Use target there.
	private static readonly DrnBuiltInStore[] downtown =
	{
		new( "downtown.gun_1", DrnStoreKind.Gun, "Ammonation", new Vector3( -3600, 2766, 0 ), -90, "downtown.trade_door086" ),
		new( "downtown.hardware_1", DrnStoreKind.Hardware, "Parker Building Materials", new Vector3( -1932, 24, 0 ), 180, "downtown.trade_pair008", MapCounter: true ),
		new( "downtown.general_1", DrnStoreKind.General, "Corner Shop", new Vector3( -984, 250, 0 ), 90, "downtown.trade_pair015", MapCounter: true ),
		// Downtown's round 2 survey: measured offline on the collision mesh, not yet walked in game.
		new( "downtown.armour_1", DrnStoreKind.Armour, "Armor Depot", new Vector3( 1300, 1409, 0 ), 180, "downtown.trade_singlesite161" ),
		new( "downtown.general_2", DrnStoreKind.General, "North Market", new Vector3( 1330, 1793, 0 ), 180, "downtown.trade_door020" ),
		new( "downtown.gun_2", DrnStoreKind.Gun, "Eastside Guns", new Vector3( 1700, 380, 0 ), -90, "downtown.bldg_p410" ),
		// A car dealer's desk on open ground, no lot: a bought car goes to the garage. Also measured offline only.
		new( "downtown.car_1", DrnStoreKind.Car, "Downtown Motors", new Vector3( -1820, 900, 0 ), 90, "" ),
	};

	public static IReadOnlyList<DrnBuiltInStore> For( string map ) =>
		map == "thieves.rpdowntown3t" ? downtown : Array.Empty<DrnBuiltInStore>();
}
