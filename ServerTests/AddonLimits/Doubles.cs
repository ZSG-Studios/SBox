// Engine and add-on stand-ins: only what the limits and their writer touch.
global using Sandbox;

static class Application { public static bool IsDedicatedServer = true; }
static class Networking { public static bool IsHost = true; }
static class RealTime { public static double NowDouble = 100; }
static class Game { public static Scene ActiveScene; }
static class FileSystem { public static DrnStandins.DiskFiles Data; }
static class Log
{
	public static readonly List<string> Lines = new();
	public static void Info( string text ) => Lines.Add( text );
	public static void Warning( string text ) => Lines.Add( "Warning " + text );
}

[Flags] enum ConVarFlags { None = 0, Protected = 1, Saved = 2, Hidden = 4 }
[AttributeUsage( AttributeTargets.Property )]
sealed class ConVarAttribute( string name, ConVarFlags flags ) : Attribute { public string Name => name; public ConVarFlags Flags => flags; }

namespace Sandbox
{
	public sealed class Connection { }
	public sealed class GameObject { }
	public sealed class Scene
	{
		public bool IsEditor, IsDestroyed;
		public Action Frame;
		public SafeguardHost Ledger = new();
		public IDisposable AddHook( GameObjectSystem.Stage stage, int order, Action run, string owner, string name ) { Frame = run; return null; }
	}
	public class GameObjectSystem( Scene scene ) : IDisposable
	{
		public enum Stage { StartUpdate }
		public Scene Scene => scene;
		public virtual void Dispose() { }
	}
}

namespace DarkRPNext
{
	static class DrnWriterLock
	{
		public static bool Free = true;
		public static int Tenure => 0;
		public static bool TryHold( out string refusal ) { refusal = Free ? null : "another server"; return Free; }
	}
}

// Server settings and the Safeguard bridge.
public static partial class DrnAddonLimits
{
	public static object Settings = new();
	public static bool SafeguardReady( Scene scene ) => true;
	public static bool SafeguardDue( GameObject ledger ) => Due( ledger, Settings );
}

public enum SafeguardLagAction { Freeze, Remove }
public sealed class SafeguardPhysics { public SafeguardPhysicsRules Rules { get; } = new(); }
static class SafeguardProtectionHost { public static void Mark( Scene scene, bool on ) { } }
static class Ownable { public static bool OwnershipChecks => false; }

/// <summary>Safeguard's ledger with its real rule bounds.</summary>
public sealed class SafeguardHost
{
	public int Writes;
	public Scene Scene => Game.ActiveScene;
	public GameObject GameObject { get; } = new();
	public SafeguardPhysics Physics { get; } = new();
	public int Seconds { get; set; } = 600;
	public int Limit { get; set; } = 8;
	public bool LockPicking { get; set; } = true;
	public bool Protection { get; set; }
	public bool IsValid() => true;
	public void ApplyLimit( int limit ) => Limit = limit;
	public void AppendRuleValues( List<string> lines ) => SafeguardAdminRules.AppendRules( this, lines );
	public bool SetSavedRule( string key, int value )
	{
		if ( !SafeguardAdminRules.SetRule( this, key, value ) ) return false;
		Writes++;
		return true;
	}
	public static SafeguardHost For( Scene scene ) => scene.Ledger;
}

public static class StackServerHost
{
	public static StackPolicy Now = new();
	public static StackPolicy Policy() => Now;
}
