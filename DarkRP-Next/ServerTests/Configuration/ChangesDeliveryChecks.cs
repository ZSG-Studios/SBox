using DarkRPNext;
using Sandbox;

internal static class ChangesDeliveryChecks
{
	internal static void Run( Action<bool, string> check ) => new GameManager().CheckChangesDelivery( check );
}

public sealed partial class GameManager
{
	private sealed record ChangesReply( Connection Included, Guid Recipient, string Id, string Date, string Lines, string Help );
	private readonly List<ChangesReply> changesReplies = new();
	partial void LeaveChanges( Guid session );

	private void ReceiveChanges( Guid recipient, string id, string date, string lines, string help ) =>
		changesReplies.Add( new( Rpc.Included, recipient, id, date, lines, help ) );

	internal void CheckChangesDelivery( Action<bool, string> check )
	{
		const string path = "darkrp/changes.json";
		var data = FileSystem.Data;
		var hadFile = data.Files.TryGetValue( path, out var previous );
		var previousTime = RealTime.Now;
		var previousReads = data.Reads;
		var previousProbes = data.Probes;
		var hadProbe = data.ProbedPaths.Contains( path );
		var previousAfterProbe = data.AfterProbe;
		var previousNextRead = data.NextRead;
		var first = new Connection( false );
		var second = new Connection( false );
		var newcomer = new Connection( false );
		try
		{
			RealTime.Now = 100;
			data.AfterProbe = null;
			data.NextRead = null;
			Connection.All.AddRange( new[] { first, second } );
			data.Files.Remove( path );
			ChangesOnHost( first );
			check( changesReplies.Count == 1 && changesReplies[0] == new ChangesReply( first, first.Id, "", "", "", "" )
				&& data.Reads == previousReads && Rpc.Included is null,
				"missing changes notice sends an empty reply scoped to the requesting connection" );

			data.Files[path] = """{"Id":"civic-2","Date":"Today","Lines":[" First ","Second"],"Help":"city.help"}""";
			RealTime.Now = 104.75;
			var probes = data.Probes;
			ChangesOnHost( first );
			check( changesReplies.Count == 1 && data.Probes == probes,
				"repeat changes request inside five seconds is suppressed before file access" );
			ChangesOnHost( second );
			ChangesReply Valid( Connection who ) => new( who, who.Id, "civic-2", "Today", "First\nSecond", "city.help" );
			check( changesReplies.Count == 2 && changesReplies[1] == Valid( second ) && Rpc.Included is null,
				"another connection is paced independently and receives its own valid notice" );

			RealTime.Now = 105;
			ChangesOnHost( first );
			check( changesReplies.Count == 3 && changesReplies[2] == Valid( first ) && Rpc.Included is null,
				"changes request at the five-second boundary can receive the current notice" );

			Connection.All.Remove( first );
			LeaveChanges( first.Id );
			probes = data.Probes;
			ChangesOnHost( second );
			check( !changesAsked.ContainsKey( first.Id ) && changesAsked.ContainsKey( second.Id )
				&& changesReplies.Count == 3 && data.Probes == probes,
				"leaving drops only the departed connection's pacing entry and keeps another caller throttled" );
			Connection.All.Add( newcomer );
			RealTime.Now = 110;
			probes = data.Probes;
			ChangesOnHost( first );
			check( changesReplies.Count == 3 && data.Probes == probes,
				"a disconnected caller receives no changes reply even after the pace interval" );
			ChangesOnHost( newcomer );
			check( changesReplies.Count == 4 && changesReplies[3] == Valid( newcomer ) && Rpc.Included is null,
				"a new connection receives a notice independently of the departed connection" );
		}
		finally
		{
			foreach ( var connection in new[] { first, second, newcomer } ) Connection.All.Remove( connection );
			RealTime.Now = previousTime;
			if ( hadFile ) data.Files[path] = previous;
			else data.Files.Remove( path );
			data.AfterProbe = previousAfterProbe;
			data.NextRead = previousNextRead;
			data.Reads = previousReads;
			data.Probes = previousProbes;
			if ( !hadProbe ) data.ProbedPaths.Remove( path );
		}
	}
}
