// The checks are members so they can reach the private session, parcel and profile types.
return GameManager.RunChecks();

public sealed partial class GameManager
{
	private static int checks, failed;
	private static void Check( bool ok, string what )
	{
		checks++;
		if ( ok ) return;
		failed++;
		Console.WriteLine( "FAIL " + what );
	}

	internal static int RunChecks()
	{
		var host = new GameManager();
		var courier = new Connection();
		Connection.All.Add( courier );
		var session = host.sessions[courier.Id] = new();
		host.profiles.All[courier.Id] = new( 7, DarkRPNext.Api.JobId.Courier, 100 );
		var events = new List<DarkRPNext.Api.DeliveryCompleted>();
		host.deliveries.Events.TrySubscribe( "test.parcels", 0, events.Add, out _ );

		string Run( string action ) { string message = null; host.CourierRunCommand( courier, action, false, ref message ); return message; }
		string Challenge( string action ) { string message = null; host.CourierChallengeCommand( courier, action, false, Time.NowDouble, ref message ); return message; }
		// Services pays the cut, then tells Core, exactly as the handover does.
		(Guid Receipt, bool Published) Deliver( int cut )
		{
			Time.NowDouble += 5;
			long before = 0;
			host.ReadCourierMoney( courier, ref before );
			var profile = host.profiles.All[courier.Id];
			host.profiles.All[courier.Id] = profile with { Balance = profile.Balance + cut };
			var receipt = Guid.NewGuid();
			var published = false;
			host.ParcelDelivered( courier, receipt, before, ref published );
			return (receipt, published);
		}

		var held = Guid.NewGuid();
		host.parcels[held] = new() { Courier = courier };
		Check( Run( "runstart" ) == "Finish your current delivery first." && session.Run is null, "a run can't start with a parcel in hand" );
		Check( Challenge( "challengestart" ) == "Finish your current delivery first." && session.Challenge is null, "nor a challenge" );
		host.parcels.Clear();
		Check( Run( "runrules" ) == "Courier run — deliver 2 parcels. No bonus.", "the rules name parcels, not distances" );
		Check( Run( "runstart" ) == "Courier run 0/2 — Deliver your next parcel.", "the run asks for a parcel" );
		Challenge( "challengestart" );

		var (first, published) = Deliver( 40 );
		Check( published, "a published parcel tells the handover not to count it again" );
		Check( session.Route.CompletedCount == 1 && session.Route.EarnedTotal == 40, "the shift counts the parcel and the courier's cut" );
		Check( events.Count == 1 && events[0] == new DarkRPNext.Api.DeliveryCompleted( 7, first, 40 ), "DeliveryCompleted is published once with the cut" );
		Check( session.Run.Completed == 1 && session.Challenge.Count == 1, "the run and challenge advance" );
		Check( host.Replies.Single().Contains( "Courier challenge 1/2" ) && host.Replies.Single().Contains( "Courier run 1/2" ), "the courier is told" );
		Deliver( 40 );
		Check( session.Run.Completed == 2 && session.BestRunSeconds is > 0 && session.Challenge.Count == 2, "both finish on the second parcel" );
		Deliver( 0 );
		Check( session.Run.Completed == 2 && session.Challenge.Count == 2 && session.Route.CompletedCount == 3 && events.Count == 3,
			"a finished run stays finished; the delivery still counts and publishes" );

		session.CustomJob = "addon.job";
		Check( !Deliver( 40 ).Published, "another job's parcel is left for the handover to count" );
		session.CustomJob = null;
		host.profiles.All[courier.Id] = host.profiles.All[courier.Id] with { Job = DarkRPNext.Api.JobId.Citizen };
		Deliver( 40 );
		Check( session.Route.CompletedCount == 3 && events.Count == 3, "only the built-in Courier job counts, as before" );

		// Paths beside the ordinary delivery, with a second courier.
		var other = new Connection();
		Connection.All.Add( other );
		var second = host.sessions[other.Id] = new();
		host.profiles.All[other.Id] = new( 8, DarkRPNext.Api.JobId.Courier, 0 );
		host.parcels[Guid.NewGuid()] = new() { Courier = courier };
		string french = null;
		host.CourierRunCommand( other, "runstart", true, ref french );
		Check( second.Run is not null && french == "Tournée 0/2 — Livrez le colis suivant.", "another player's parcel doesn't block a run, and French reads as parcels" );
		host.parcels.Clear();
		french = null;
		host.CourierRunCommand( other, "runrules", true, ref french );
		Check( french == "Tournée — 2 colis à livrer. Aucun bonus.", "French rules name parcels" );
		string challenge = null;
		host.CourierChallengeCommand( other, "challengestart", false, Time.NowDouble, ref challenge );
		host.deliveries.Events.TrySubscribe( "test.throws", -1, _ => throw new InvalidOperationException(), out var broken );

		bool Hand( Connection to, int bank, int cash )
		{
			long before = 0;
			host.ReadCourierMoney( to, ref before );
			if ( host.profiles.All.TryGetValue( to.Id, out var p ) ) host.profiles.All[to.Id] = p with { Balance = p.Balance + bank, Cash = p.Cash + cash };
			var published = false;
			host.ParcelDelivered( to, Guid.NewGuid(), before, ref published );
			return published;
		}

		Time.NowDouble += 700;
		var had = events.Count;
		Check( Hand( other, 30, 12 ) && second.Route.EarnedTotal == 42, "a cut paid partly in cash is counted whole" );
		Check( second.Challenge.Count == 0 && second.Run.Completed == 1, "an expired challenge doesn't advance; the run does" );
		Check( events.Count == had + 1 && events[^1].Amount == 42, "a failing observer doesn't stop the next one" );
		broken.Dispose();

		host.CourierRunCommand( other, "runcancel", false, ref challenge );
		var replies = host.Replies.Count;
		Hand( other, 10, 0 );
		Check( second.Run is null && second.Route.CompletedCount == 2 && host.Replies.Count == replies, "a cancelled run stays cancelled, with nothing to say" );

		var stranger = new Connection();
		Check( !Hand( stranger, 10, 0 ), "without a ready profile nothing is published, so the handover counts it" );

		Console.WriteLine( failed == 0 ? $"ParcelProgress passed {checks} checks" : $"ParcelProgress: {failed} of {checks} checks FAILED" );
		return failed == 0 ? 0 : 1;
	}
}
