using DarkRPNext;

// The service NPC screen wire (Services' desk overlay). Compiled only when DrnServices.cs has UnpackDesk (Services.csproj).
static partial class P
{
	static partial void Desk( Action<bool, string> Check )
	{
		// --- service NPC desk wire
		var desk = new DrnServiceDesk( Guid.NewGuid(), "downtown.garage", DrnServicePostKind.Mechanic, "drn.mechanic", "Sal", "Buggy", 62.5f, 18f, 76, -1,
			DrnBusinessStaffing.Npc, false, 0, 0 );
		Check( DrnServiceWire.UnpackDesk( DrnServiceWire.Pack( desk ) ) == desk, "desk: pack/unpack round trip" );
		var board = desk with { Kind = DrnServicePostKind.Dispatcher, Vehicle = "", RepairPrice = -1, OnDuty = true, PayMin = 20, PayMax = 400 };
		Check( DrnServiceWire.UnpackDesk( DrnServiceWire.Pack( board ) ) == board, "desk: dispatcher round trip" );
		Check( DrnServiceWire.UnpackDesk( "" ) is null && DrnServiceWire.UnpackDesk( DrnServiceWire.Pack( desk ).Replace( "\t0\t0\t0", "\t2\t0\t0" ) ) is null,
			"desk: malformed rejected" );
		Check( DrnServiceWire.UnpackDesk( DrnServiceWire.Pack( desk with { Title = "a\tb\nc" } ) )?.Title == "abc", "desk: control characters dropped" );
	}
}
