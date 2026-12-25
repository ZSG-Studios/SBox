// Stand-ins for what the copied plate code touches: a camera, traced obstacles, the HUD switches and the clock.
public class Player
{
	public static Player Local;
	public static Player FindLocalPlayer() => Local;
	public Sandbox.GameObject GameObject = new();
}

namespace Sandbox
{
	public static class Clock { public static double Now; }

	public struct RealTimeUntil
	{
		private double end;
		public static implicit operator RealTimeUntil( float seconds ) => new() { end = Clock.Now + seconds };
		public static implicit operator float( RealTimeUntil until ) => (float)(until.end - Clock.Now);
	}

	// Positions are on one line: the plate is at zero and everything else is a distance from it.
	public record struct Vector3( float X ) { public float Distance( Vector3 other ) => MathF.Abs( X - other.X ); }

	public class GameObject { public bool IsDestroyed; }
	public static class Valid
	{
		public static bool IsValid( this GameObject o ) => o is { IsDestroyed: false };
		public static bool IsValid( this Player p ) => p is not null;
		public static bool IsValid( this Camera c ) => c is not null;
		public static bool IsValid( this Panel p ) => p is not null;
		public static bool IsValid( this Scene s ) => s is not null;
		public static bool IsValid( this DarkRPNext.DrnBusinessNpc n ) => n is { Gone: false };
	}

	public class Camera { public Vector3 WorldPosition; }
	public record Obstacle( float At, GameObject Owner, params string[] Tags );

	public class Scene
	{
		public bool IsDestroyed;
		public Camera Camera = new();
		public List<Obstacle> Obstacles = [];
		public Tracer Trace => new( this );
	}

	public class Tracer( Scene scene )
	{
		private float from, to;
		private readonly HashSet<string> without = [];
		private readonly HashSet<GameObject> ignored = [];
		public Tracer Ray( Vector3 a, Vector3 b ) { from = a.X; to = b.X; return this; }
		public Tracer WithoutTags( params string[] tags ) { without.UnionWith( tags ); return this; }
		public Tracer IgnoreGameObjectHierarchy( GameObject o ) { ignored.Add( o ); return this; }
		public (bool Hit, int Unused) Run() => (scene.Obstacles.Any( o => o.At >= MathF.Min( from, to ) && o.At <= MathF.Max( from, to )
			&& !ignored.Contains( o.Owner ) && !o.Tags.Any( without.Contains ) ), 0);
	}

	public class Panel { }
	public class StyleSheet { }
	public static class Game { public static Scene ActiveScene; }
	public static class GamePreferences { public static bool DrawHud = true; }
	public enum HudElement { Nameplates }
	public static class Hud { public static bool Nameplates = true; public static bool IsVisible( HudElement _ ) => Nameplates; }
}

namespace DarkRPNext
{
	// Overlapping plates need two NPCs and the engine's camera: left to the game run. Here nothing covers this one.
	public static class DrnNpcPlates { public static bool Covered( params object[] _ ) => false; }

	public class DrnBusinessNpc
	{
		public bool Gone;
		public Sandbox.GameObjectWithRoot GameObject = new();
	}
	public readonly record struct DrnNpcLabel( string Name, string Role );
	public static class DrnNpcLabels
	{
		public static DrnNpcLabel? For( Sandbox.GameObject go ) => new DrnNpcLabel( "Test general store", "Clerk" );
	}
}

namespace Sandbox
{
	public class GameObjectWithRoot : GameObject { public GameObject Root => this; }
}

namespace DarkRPNext.Client
{
	using Sandbox;

	public static class DrnThemeSheet { public static void Bind( Panel panel, ref StyleSheet sheet ) { } }

	public class PlateBase
	{
		protected Panel Panel = new();
		public Scene Scene;
		public Vector3 WorldPosition;
		protected virtual void OnUpdate() { }
		public void Frame() => OnUpdate();
	}

	partial class NpcPlate { public DrnBusinessNpc Npc = new(); private StyleSheet palette; }
	partial class PlayerPlate { public global::Player Player = new(); private StyleSheet palette; }
}
