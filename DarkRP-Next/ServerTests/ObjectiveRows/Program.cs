return GameManager.Run();

public sealed partial class GameManager
{
	public static int Run()
	{
		var failures = 0;
		var count = 0;
		void Check( bool ok, string what ) { count++; if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } }

		var me = new Connection( "Me" );
		var other = new Connection( "Ada" );
		Connection.All.AddRange( [me, other] );
		var m = Current = new GameManager { Local = me };
		m.Ready.Add( me.Id );
		m.Ready.Add( other.Id );
		var card = new DrnObjective();
		Rpc.Caller = me;
		string Look() { card.Tick(); return card.Shown; }
		void Later() => Time.NowDouble += 1;

		Check( Look() == "", "no job: no card" );
		var shop = Guid.NewGuid();
		m.parcels[shop] = new( me, new( "Bakery", "4 Dock Street" ) );
		Later(); m.SyncServiceObjectives();
		Check( Look() == "Deliver the parcel to Bakery, 4 Dock Street", "a courier sees where to take the parcel" );
		var hash = card.Hash();
		m.parcels[shop] = new( me, new( "", "" ) );
		m.SyncServiceObjectives();
		Check( Look() == "Deliver the parcel to the recipient" && card.Hash() != hash, "unnamed recipient; the card redraws" );
		m.parcels.Clear(); m.SyncServiceObjectives();
		Check( Look() == "", "delivered: the card clears" );

		var ride = Guid.NewGuid();
		m.taxiCalls[ride] = new( me, other, DrnTaxiStage.Called );
		m.SyncServiceObjectives();
		Check( Look() == "Pick up Ada", "a driver is told whom to pick up" );
		m.taxiCalls[ride] = new( me, other, DrnTaxiStage.Riding );
		m.SyncServiceObjectives();
		Check( Look() == "Drive Ada to their stop", "then to drive them" );
		m.taxiCalls.Clear();
		m.repairJobs[Guid.NewGuid()] = new( me, "refuel", "Van" );
		m.SyncServiceObjectives();
		Check( Look() == "Refuel Van", "a mechanic sees the vehicle" );

		Check( !m.SetObjective( me, "medical", "" ) && Look() == "Refuel Van", "another module can't clear it" );
		Check( m.SetObjective( me, "medical", "Answer the EMS call" ) && Look() == "Answer the EMS call", "a newer objective replaces it" );
		m.repairJobs.Clear(); m.SyncServiceObjectives();
		Check( Look() == "Answer the EMS call", "ending the old job leaves the newer objective" );

		Rpc.Sent.Clear();
		Check( m.SetObjective( other, "services", "Secret" ) && Rpc.Sent.SequenceEqual( [other] ) && Look() == "Answer the EMS call", "only its owner receives it" );
		Check( !m.SetObjective( me, "services", new string( 'x', ObjectiveMaxLength + 1 ) ) && !m.SetObjective( me, "services", "a\nb" ), "bad text refused" );

		// A new manager (reconnect) asks once and shows the answer.
		CurrentObjective = ("", "");
		var again = Current = new GameManager { Local = me };
		again.Ready.Add( me.Id );
		again.objectives[me.Id] = ("Resume the run", "services");
		Later();
		Look(); // the card reads first, then asks; the answer shows on the next frame
		Check( Look() == "Resume the run", "after rejoining the card asks the host and shows the objective" );
		GamePreferences.DrawHud = false;
		Check( Look() == "", "HUD off: hidden" );
		GamePreferences.DrawHud = true;
		DrnPlayerSettings.Objectives = "off";
		Check( Look() == "", "objective indicators off: hidden" );
		DrnPlayerSettings.Objectives = "on";
		Check( Look() == "Resume the run", "and back on" );

		Console.WriteLine( failures == 0 ? $"ObjectiveRows passed {count} checks" : $"{failures} of {count} checks FAILED" );
		return failures == 0 ? 0 : 1;
	}
}
