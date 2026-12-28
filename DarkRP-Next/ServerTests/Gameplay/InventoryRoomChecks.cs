using DarkRPNext;
using DarkRPNext.Api;
// The owner's capacity limits over the real Profile, RpSettings and purchase check: an open process keeps room for
// whatever settling it brings back.
internal static class InventoryRoomChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var limits = RpSettings.Parse( """{"MaxInventoryUnits":10,"MaxInventoryStacks":2}""" );
		var free = new Profile( 1, 5, JobId.Citizen, 0 ) { Inventory = new Dictionary<string, int> { ["a.a"] = 4 } };
		check( DrnInventoryRoom.Fits( free, limits, "a.a", 6 ) && !DrnInventoryRoom.Fits( free, limits, "a.a", 7 ), "limits: the unit total is the ceiling" );
		var two = free with { Inventory = new Dictionary<string, int> { ["a.a"] = 4, ["b.b"] = 1 } };
		check( DrnInventoryRoom.Fits( free, limits, "c.c", 1 ) && !DrnInventoryRoom.Fits( two, limits, "c.c", 1 )
			&& DrnInventoryRoom.Fits( two, limits, "b.b", 1 ), "limits: a new product needs a free stack, a held one does not" );
		var each = RpSettings.Parse( """{"MaxUnitsPerStack":5}""" );
		check( DrnInventoryRoom.Fits( free, each, "a.a", 1 ) && !DrnInventoryRoom.Fits( free, each, "a.a", 2 ), "limits: units per stack" );
		check( DrnInventoryRoom.Fits( free, RpSettings.Parse( "{}" ), "c.c", 64 ), "limits: zero is unlimited" );

		var making = free with
		{
			Processes = new Dictionary<Guid, OpenProcess>
			{
				[Guid.NewGuid()] = new( ProfileJournal.ProcessItems( [new( "i.i", 5 )] ), "o.o", 1, 0 )
			}
		};
		check( DrnInventoryRoom.Fits( making, limits, "a.a", 1 ) && !DrnInventoryRoom.Fits( making, limits, "a.a", 2 ),
			"limits: the inputs an open process can give back keep their units" );
		check( !DrnInventoryRoom.Fits( making, limits, "c.c", 1 ), "limits: and its inputs and output keep their stacks" );
	}
}
