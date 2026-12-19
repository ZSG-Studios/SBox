public sealed class PlayerData : Component { }
public sealed class Player : Component
{
	internal static Player Current { get; set; }
	internal UndoLog Undo { get; } = new();
	internal sealed class UndoLog
	{
		internal string Name, Icon;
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
	public static bool Has( Connection actor, string key ) => actor.IsHost;
}
#if ENGINE
public readonly ref struct ContextMenuBuilder
{
	public GameObject Target => null;
	public ContextMenuBuilder AddSubmenu( string name, string icon ) => default;
	public void AddOption( string name, Action action, string icon = null ) { }
}
#endif
