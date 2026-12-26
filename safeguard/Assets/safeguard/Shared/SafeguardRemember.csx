/// <summary>The players this player shares all their builds with, kept on their own machine by Steam account
/// and offered to each host they join. The host takes it for their own builds only, within its limit.</summary>
public static class SafeguardRemember
{
	const int Most = 64;
	static readonly string[] file = { "safeguard_buddies.json" };
	// Asked for and not yet confirmed by the host: connection id to account and name.
	static readonly Dictionary<Guid, string[]> wanting = new();
	// The scene and connection already offered to, and when to offer.
	static readonly Scene[] scene = { null };
	static readonly Guid[] session = { Guid.Empty };
	static readonly double[] at = { 0 };

	public static string File() => file[0];

	/// <summary>Tests use their own file.</summary>
	public static void Use( string path ) => file[0] = path;

	static string Mine() => Connection.Local?.SteamId.ToString() ?? "";

	static Dictionary<string, Dictionary<string, string>> Load()
	{
		try
		{
			if ( FileSystem.Data.FileExists( File() ) &&
				Json.Deserialize<Dictionary<string, Dictionary<string, string>>>( FileSystem.Data.ReadAllText( File() ) ) is { } all ) return all;
		}
		catch ( Exception e ) { Log.Warning( $"Safeguard could not read its shared players: {e.Message}" ); }
		return new();
	}

	/// <summary>Account to name, for the local player.</summary>
	public static Dictionary<string, string> List() =>
		Load().TryGetValue( Mine(), out var list ) && list is not null ? list : new();

	static void Change( System.Action<Dictionary<string, string>> change )
	{
		var all = Load();
		if ( !all.TryGetValue( Mine(), out var list ) || list is null ) all[Mine()] = list = new();
		change( list );
		try { FileSystem.Data.WriteAllText( File(), Json.Serialize( all ) ); }
		catch ( Exception e ) { Log.Warning( $"Safeguard could not save its shared players: {e.Message}" ); }
	}

	public static void Add( string account, string name )
	{
		if ( string.IsNullOrEmpty( account ) || account == Mine() ) return;
		Change( list => { if ( list.ContainsKey( account ) || list.Count < Most ) list[account] = name ?? account; } );
	}

	public static void Remove( string account ) => Change( list => list.Remove( account ?? "" ) );

	/// <summary>What the player is about to ask the host. A removal is forgotten at once; an addition waits for the host.</summary>
	internal static void Asked( string op, Guid recipient, string key, int value )
	{
		if ( op == "clear" ) { wanting.Clear(); Change( list => list.Clear() ); }
		else if ( op == "drop" ) Remove( key );
		else if ( op == "trust" && key == "build" && Connection.Find( recipient ) is { } peer )
		{
			if ( value == 1 ) wanting[recipient] = new[] { peer.SteamId.ToString(), peer.DisplayName };
			else
			{
				wanting.Remove( recipient );
				Remove( peer.SteamId.ToString() );
			}
		}
	}

	internal static void Confirm( string reply )
	{
		if ( wanting.Count == 0 ) return;
		var rows = reply.Split( '\n' );
		foreach ( var id in wanting.Keys.ToArray() )
		{
			if ( !rows.Contains( $"trust.{id:D}.build=1" ) ) continue;
			Add( wanting[id][0], wanting[id][1] );
			wanting.Remove( id );
		}
	}

	/// <summary>Once in each session or map, a few seconds in, offer the host the remembered players.</summary>
	public static void Tick()
	{
		var local = Connection.Local;
		if ( local is null ) return;
		if ( scene[0] != Game.ActiveScene || session[0] != local.Id )
		{
			scene[0] = Game.ActiveScene;
			session[0] = local.Id;
			at[0] = RealTime.Now + 3;
			wanting.Clear();
		}
		if ( at[0] <= 0 || RealTime.Now < at[0] ) return;
		at[0] = 0;
		var list = List();
		if ( list.Count > 0 ) SafeguardMenu.Offer( string.Join( ",", list.Keys.Take( Most ) ) );
	}
}
