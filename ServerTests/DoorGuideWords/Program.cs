// The card never tells a player to do something at another player's door that the server refuses.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Is( string got, string want )
	{
		if ( got != want ) throw new Exception( $"wanted '{want}', got '{got}'" );
		passed++;
	}
	const PropertyDoorOwnership owned = PropertyDoorOwnership.Owned;
	Is( Card.Guide( owned, false, true, "M", "R" ), "Locking needs the owner's permission · R knock" );
	Is( Card.Guide( owned, false, true, "M", "" ), "Locking needs the owner's permission" );
	Is( Card.Guide( owned, false, true, "M", "R", true ), "Verrouiller exige l'accord du propriétaire · R : frapper" );
	Is( Card.Guide( owned, false, false, "M", "R" ), null );
	Is( Card.Guide( owned, true, true, "M", "R" ), "Left click lock · Right click unlock · R knock" );
	Is( Card.Guide( owned, true, false, "M", "R" ), "Take out your Keys to lock or unlock" );
	Is( Card.Guide( PropertyDoorOwnership.ForSale, false, true, "M", "R" ), "Buy this building: M menu, Property page" );
	Console.WriteLine( $"DoorGuideWords: {passed} checks passed" );
} );
