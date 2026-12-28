using System.Reflection;
using System.Text.Json;

/// <summary>L-01, "not editable in game": everything a player can send that reaches the log is run against it, and
/// what was already saved must stay byte for byte where it was.</summary>
static class NoEdit
{
	public static void Run( Action<bool, string> check, DrnAdminLog log, Connection staff, Connection player, Action<double> tick, Func<DrnLogEntry[]> saved )
	{
		var files = FileSystem.Data.Files;

		// The only doors in: what the game can call on the log's types.
		var types = typeof( DrnAdminLog ).Assembly.GetTypes().Where( t => t.Name is "DrnAdminLog" or "DrnLogLink" or "DrnLogStore" or "DrnLogQueue" or "DrnLogPolicy" or "DrnLogDataFiles" ).ToArray();
		check( types.Length == 6, $"the log's types are all looked at ({types.Length})" );
		var members = types.SelectMany( t => t.GetMethods( BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly ) ).ToArray();
		var requests = members.Where( m => m.GetCustomAttributes().Any( a => a.GetType().Name is "HostAttribute" or "RpcHostAttribute" ) ).ToArray();
		check( requests.Length == 1 && requests[0].Name == "Search", "a client can send the log one request, a search: " + string.Join( ", ", requests.Select( m => m.Name ) ) );
		check( members.All( m => m.GetCustomAttributes().All( a => !a.GetType().Name.StartsWith( "Con" ) ) ), "no console command or variable reaches it" );

		Dictionary<string, byte[]> before = null;
		void Keep() => before = files.Where( f => f.Key.StartsWith( "drn_logs/" ) ).ToDictionary( f => f.Key, f => f.Value.ToArray() );
		void Unchanged( string after )
		{
			foreach ( var (name, bytes) in before )
				check( files.TryGetValue( name, out var now ) && now.Length >= bytes.Length && now.AsSpan( 0, bytes.Length ).SequenceEqual( bytes ), $"{name} is only added to after {after}" );
			check( files.Keys.All( k => k.StartsWith( "drn_logs/" ) || k == DrnLogPolicy.Path ), $"nothing is written elsewhere after {after}" );
		}

		// Text a player types can't start a line of its own, so it can't pass for an entry.
		Keep();
		var count = saved().Length;
		var forged = "hi\r\n{\"t\":1,\"c\":0,\"a\":\"forged\",\"actor\":\"1\",\"d\":\"planted\"}\n";
		var name = player.DisplayName;
		player.DisplayName = forged;
		tick( 11 );
		((IChatEvent)log).OnChatMessage( new ChatMessageEvent { Sender = player, Message = forged } );
		DrnCommandRegistry.Run( player, "rp_note", forged, "../../darkrp/logging.json" );
		tick( 3 );
		player.DisplayName = name;
		var added = saved().Skip( count ).ToArray();
		check( added.Length == 2 && added.All( e => e.Action is "local" or "rp_note" ), "two things typed make two entries, none of them forged" );
		var lines = files.Where( f => f.Key.StartsWith( "drn_logs/" ) ).Sum( f => f.Value.Count( b => b == (byte)'\n' ) );
		check( lines >= saved().Length && saved().All( e => e.Action != "forged" ), "no typed text becomes a line" );
		Unchanged( "typed line breaks and JSON" );

		// The search request with hostile contents, from staff who may search and from a player who may not.
		var link = new DrnLogLink( Scene.Current );
		var search = requests[0];
		var sent = new[]
		{
			null, "", "not json", "null", "[]", "{\"delete\":true}", "{\"Page\":-1}", "{\"Page\":2147483647}",
			"{\"Categories\":-1,\"From\":9223372036854775807,\"To\":-9223372036854775808}",
			JsonSerializer.Serialize( new DrnLogQuery { Player = "../../darkrp/logging.json", Text = "\"; delete" } ),
			JsonSerializer.Serialize( new DrnLogQuery { Text = new string( 'x', 100_000 ) } )
		};
		foreach ( var who in new[] { staff, player } )
			foreach ( var payload in sent )
			{
				Keep();
				tick( 2 );
				Rpc.Caller = who;
				search.Invoke( link, [Guid.NewGuid(), payload] );
				for ( var i = 0; i < 4; i++ ) tick( 3 );
				Unchanged( $"a search of {payload?.Length ?? 0} characters from {who.DisplayName}" );
			}
	}
}
