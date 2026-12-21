using DarkRPNext;

internal static class ItemEffectChecks
{
	internal static void Run( Action<bool, string> check )
	{
		DrnEquipmentSlotDefinition Slot( string id ) =>
			DrnEquipmentSlotDefinition.BuiltIn.FirstOrDefault( slot => slot.Id == id );

		var vest = new DrnItemDefinition
		{
			Id = "harbor.vest",
			Category = DrnItemCategories.Armor,
			Actions = DrnItemActions.Equip,
			Slot = DrnEquipmentSlotDefinition.Armor,
			ArmorPoints = DrnItemDefinition.MaxArmorPoints,
			Resistances = new Dictionary<string, int> { ["shock"] = 20, ["fall"] = 30 },
		};
		var boots = new DrnItemDefinition
		{
			Id = "harbor.boots",
			Category = DrnItemCategories.Gear,
			Actions = DrnItemActions.Equip,
			Slot = DrnEquipmentSlotDefinition.Special,
			Resistances = new Dictionary<string, int> { ["fall"] = 40, ["crush"] = 1 },
		};
		DrnItemDefinition BootsWithFall( int percent ) =>
			boots with { Resistances = new Dictionary<string, int> { ["fall"] = percent } };

		check( vest.Validate( Slot ) is null && boots.Validate( Slot ) is null && vest.TracksCondition
			&& !boots.TracksCondition, "valid equipped effects track condition only for armor points" );
		check( (vest with { ArmorPoints = 101 }).Validate( Slot ) is not null
			&& (vest with { Slot = DrnEquipmentSlotDefinition.Special }).Validate( Slot ) is not null,
			"armor points are capped and require an armor slot" );
		check( DrnItemEffects.Resistance( [vest, boots], "fall" ) == 40
			&& DrnItemEffects.Resistance( [boots, vest], "fall" ) == 40
			&& DrnItemEffects.Resistance( [boots, vest, boots], "fall" ) == 40,
			"the highest equipped resistance wins without stacking or depending on order" );
		check( DrnItemEffects.Resistance( [vest, boots], "shock" ) == 20
			&& DrnItemEffects.Resistance( [vest, boots], "crush" ) == 1
			&& DrnItemEffects.Resistance( [vest, boots], "explosion" ) == 0,
			"resistance uses only the requested damage tag" );
		check( DrnItemEffects.Resistance( null, "fall" ) == 0
			&& DrnItemEffects.Resistance( [], "fall" ) == 0
			&& DrnItemEffects.Resistance( [null, new DrnItemDefinition()], "fall" ) == 0,
			"empty equipment has no resistance" );
		check( BootsWithFall( 75 ).Validate( Slot ) is null && BootsWithFall( 76 ).Validate( Slot ) is not null
			&& BootsWithFall( 0 ).Validate( Slot ) is not null,
			"configured resistance accepts only 1 through 75 percent" );
		check( DrnItemEffects.Resistance( [BootsWithFall( 76 )], "fall" ) == 75
			&& DrnItemEffects.Resistance( [BootsWithFall( -1 )], "fall" ) == 0,
			"resistance aggregation clamps even unvalidated input" );

		var wire = DrnItemEffects.Encode( vest );
		check( wire == "armor:100,resist.fall:30,resist.shock:20"
			&& DrnItemEffects.Parse( wire ).SequenceEqual( new[] { ("armor", 100), ("resist.fall", 30), ("resist.shock", 20) } ),
			"effect wire uses stable tag order and preserves exact displayed values" );
		check( DrnItemEffects.Encode( null ) == "" && DrnItemEffects.Encode( new DrnItemDefinition() ) == ""
			&& DrnItemEffects.Parse( "unknown:5,resist.bullet:30,armor:-1,resist.fall:no,resist.shock:20" )
				.SequenceEqual( new[] { ("resist.shock", 20) } ),
			"effect wire omits empty items and skips malformed or unknown entries" );
		check( DrnItemEffects.Describe( "armor", 100 ) == "Armor 100"
			&& DrnItemEffects.Describe( "resist.fall", 30 ) == "30% less fall damage",
			"effect descriptions display the exact armor and resistance values" );
	}
}
