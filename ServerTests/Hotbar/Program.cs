using DarkRPNext;
using DarkRPNext.Client;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	const string physgun = "w:weapons/physgun/physgun.prefab", toolgun = "w:weapons/toolgun/toolgun.prefab",
		mp5 = "w:weapons/mp5/mp5.prefab", m4 = "w:weapons/m4a1/m4a1.prefab";
	static DrnLayout Put( DrnLayout layout, int slot, string key ) => layout.Edit( "assign", slot, 0, key, _ => true );
	var saved = Put( Put( new DrnLayout(), 0, physgun ), 1, toolgun );

	var pickups = new DrnHotbarPickups();
	Check( pickups.Next( saved, [physgun, toolgun], 10 ) is null, "what the pawn starts with is not a pickup" );
	Check( pickups.Next( saved, [physgun, toolgun, m4], 11 ) is null, "a weapon arriving while carried items settle is not a pickup" );
	Check( pickups.Next( saved, [physgun, toolgun, m4, mp5], 13 ) is (mp5, 2), "a pickup takes the first free cell of the active bar" );
	Check( pickups.Next( saved, [mp5], 13.2 ) is (mp5, 2), "a request that was not sent is offered again" );
	pickups.Sent( mp5 );
	Check( pickups.Next( saved, [mp5], 14 ) is null, "a weapon taken off the bar stays off" );
	Check( pickups.Next( saved, [], 15 ) is null && pickups.Next( saved, [physgun, toolgun, mp5], 16 ) is null,
		"nor does it return after a death and respawn" );

	var second = saved.Edit( "select", 1, 0, "", _ => true );
	pickups.Reset();
	Check( pickups.Next( second, [], 0 ) is null && pickups.Next( second, [mp5], 3 ) is (mp5, 10), "the active bar receives it" );
	Check( pickups.Next( Put( second, 25, mp5 ), [mp5], 4 ) is null, "a weapon already on any bar is left where it is" );

	var full = new DrnLayout();
	for ( var i = 0; i < DrnLayout.Width; i++ ) full = Put( full, i, $"w:weapons/test/{i}.prefab" );
	pickups.Reset();
	Check( pickups.Next( full, [], 0 ) is null && pickups.Next( full, [mp5], 3 ) is null, "a full bar is not changed" );
	Check( pickups.Next( full.Edit( "clear", 4, 0, "", _ => true ), [mp5], 4 ) is null, "and the weapon is not placed later unasked" );
	pickups.Reset();
	Check( pickups.Next( saved, [""], 0 ) is null && pickups.Next( saved, [""], 3 ) is null, "a weapon without a prefab key is ignored" );

	Console.WriteLine( $"Hotbar passed {checks} checks" );
}
