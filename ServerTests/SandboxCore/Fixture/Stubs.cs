// Engine stand-ins for the Sandbox patch-hook fixtures. Compiled at test time (Roslyn) together with the real
// patched Sandbox source, never into the test exe. Only what Ownable.cs, GameManager.OnHostInitialize,
// DuplicatorTool.MakeCopy and the SignalSystem wiring RPCs use.
global using System;
global using System.Linq;
global using System.Collections.Generic;

public interface ISceneEvent<T> { }
public interface ISceneStartup { void OnHostInitialize(); }

public sealed class Scene
{
	public readonly List<object> Listeners = new();
	public readonly List<Component> Components = new();
	public bool IsDestroyed { get; set; }
	public void RunEvent<T>( Action<T> action ) { foreach ( var l in Listeners.OfType<T>().ToList() ) action( l ); }
	public IEnumerable<T> GetAll<T>() => Components.OfType<T>();
}

public static class Game { public static Scene ActiveScene { get; set; } = new(); }

public sealed class Connection
{
	public static readonly List<Connection> All = new();
	public Connection( bool host = false ) { IsHost = host; All.Add( this ); }
	public Guid Id { get; } = Guid.NewGuid();
	public bool IsHost { get; }
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
}

public static class Networking
{
	public static bool IsHost { get; set; } = true;
	public static bool IsActive { get; set; }
	public static readonly List<Sandbox.Network.LobbyConfig> Created = new();
	public static void CreateLobby( Sandbox.Network.LobbyConfig config ) { Created.Add( config ); IsActive = true; }
}

public static class Permissions
{
	public const string Admin = "admin";
	public static readonly HashSet<Connection> Admins = new();
	public static bool Has( Connection c, string permission ) => c is not null && (c.IsHost || Admins.Contains( c ));
}

public sealed class PlayerData
{
	public static PlayerData For( Connection c ) => null;
	public void AdjustSpawnCounts( int mask, int delta ) { }
	public void AddStat( string name ) { }
}

[Flags] public enum FindMode { Enabled = 1, Disabled = 2, InSelf = 4, InAncestors = 8 }
[Flags] public enum SyncFlags { FromHost = 1 }
[Flags] public enum ConVarFlags { Replicated = 1, Server = 2, GameSetting = 4 }
public sealed class SyncAttribute : Attribute { public SyncAttribute( SyncFlags flags = 0 ) { } }
public sealed class PropertyAttribute : Attribute { }
public sealed class ReadOnlyAttribute : Attribute { }
public sealed class TitleAttribute : Attribute { public TitleAttribute( string title ) { } }
public sealed class ConVarAttribute : Attribute { public ConVarAttribute( string name, ConVarFlags flags ) { } public string Help { get; set; } }

public abstract class Component
{
	public GameObject GameObject { get; internal set; }
	public Scene Scene => GameObject?.Scene;
	protected virtual void OnDestroy() { }
}

public sealed class NetworkInfo { public Connection Owner { get; set; } }
public sealed partial class Player : Component { public NetworkInfo Network { get; } = new(); }

public sealed class GameObject
{
	public GameObject( Scene scene, GameObject parent = null ) { Scene = scene; Parent = parent; Components = new ComponentList( this ); }
	public Scene Scene { get; }
	public GameObject Parent { get; }
	public GameObject Root => Parent?.Root ?? this;
	public string Name { get; set; }
	/// <summary>Roots joined to this one (the duplicator fixture's stand-in for joints).</summary>
	public readonly List<GameObject> Linked = new();
	public bool IsRoot => Parent is null;
	public ComponentList Components { get; }
	internal readonly List<Component> Own = new();
	public T AddComponent<T>() where T : Component, new()
	{
		var c = new T { GameObject = this };
		Own.Add( c );
		Scene.Components.Add( c );
		return c;
	}
	public T GetOrAddComponent<T>() where T : Component, new() => Own.OfType<T>().FirstOrDefault() ?? AddComponent<T>();
}

public sealed class ComponentList
{
	private readonly GameObject owner;
	public ComponentList( GameObject owner ) { this.owner = owner; }
	public T Get<T>( FindMode mode ) where T : Component
	{
		if ( mode.HasFlag( FindMode.InSelf ) && owner.Own.OfType<T>().FirstOrDefault() is { } self ) return self;
		if ( !mode.HasFlag( FindMode.InAncestors ) ) return null;
		for ( var p = owner.Parent; p is not null; p = p.Parent )
			if ( p.Own.OfType<T>().FirstOrDefault() is { } found ) return found;
		return null;
	}
}

public static class ValidExtensions { public static bool IsValid( this object o ) => o is not null; }

namespace Sandbox.Network
{
	public enum LobbyPrivacy { Public, Private, FriendsOnly }
	public sealed record class LobbyConfig
	{
		public LobbyPrivacy Privacy { get; set; }
		public int MaxPlayers { get; set; }
		public string Name { get; set; }
		public bool DestroyWhenHostLeaves { get; set; }
		public bool Hidden { get; set; }
	}
}
