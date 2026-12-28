#if ENGINE
// The ledger compiles against the real engine and Ownable. Only the stock player-count boundary is doubled.
public sealed class PlayerData : Component
{
	private readonly Dictionary<int, int> spawnCounts = new();

	public static PlayerData For( Connection connection ) =>
		connection is null ? null : Game.ActiveScene?.GetAll<PlayerData>().FirstOrDefault( data => data.Network.Owner == connection );

	internal void AdjustSpawnCounts( int mask, int delta )
	{
		for ( var bit = 0; bit < 32; bit++ )
		{
			var category = 1 << bit;
			if ( (mask & category) == 0 ) continue;
			var count = spawnCounts.GetValueOrDefault( category ) + delta;
			if ( count <= 0 ) spawnCounts.Remove( category );
			else spawnCounts[category] = count;
		}
	}
}

public sealed class LimitsSystem( Scene scene ) : GameObjectSystem<LimitsSystem>( scene ) { }
#else
public sealed class PlayerData : Component { }
#endif
public sealed class Player : Component
{
	internal static Player Current { get; set; }
	public float Health = 100;
	internal UndoLog Undo { get; } = new();
	internal sealed class UndoLog
	{
		internal string Name { get; set; }
		internal string Icon { get; set; }
		internal List<GameObject> Roots { get; } = [];
		internal int Entries { get; private set; }
		internal UndoLog Create() { Entries++; return this; }
		internal void Add( GameObject root ) => Roots.Add( root );
	}
	internal static Player FindForConnection( Connection owner ) => Current?.Network.Owner == owner ? Current : null;
}
public static class Permissions
{
	public const string Admin = "admin";
	public static readonly HashSet<long> Admins = new();
	public static bool Has( Connection actor, string key ) => actor.IsHost || Admins.Contains( actor.SteamId.Value );
}
#if ENGINE
public readonly ref struct ContextMenuBuilder
{
	public GameObject Target => null;
	public ContextMenuBuilder AddSubmenu( string name, string icon ) => default;
	public void AddOption( string name, Action action, string icon = null ) { }
}
#endif
