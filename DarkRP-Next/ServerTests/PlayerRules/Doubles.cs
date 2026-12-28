global using Sandbox;
global using DarkRPNext;
using System.Collections.Generic;

// Engine stand-ins. The speeds, the meter and the pin rules under test are the shipped code.
namespace Sandbox
{
	public sealed class HideAttribute : Attribute { }
	public static class Time { public static float Delta = 0.1f; }
	public static class Application { public static bool IsDedicatedServer; }
	public static class Networking { public static bool IsActive; }
	public sealed class Connection { public Guid Id; public static Connection Local; }
	public sealed class Player : Component
	{
		public Scene Scene;
		public static Player FindLocalPlayer() => null;
		public bool IsValid() => true;
		public T AddComponent<T>( bool enabled ) where T : new() => new();
	}
	public static class Input
	{
		public static readonly HashSet<string> Held = new();
		public static readonly List<string> Cleared = new();
		public static bool Down( string action ) => Held.Contains( action );
		public static void Clear( string action ) => Cleared.Add( action );
	}
	public static class Game
	{
		public static Jar Cookies = new();
		public sealed class Jar
		{
			public readonly Dictionary<string, string> Values = new();
			public bool Lost;
			public string Get( string key, string fallback ) => Values.TryGetValue( key, out var v ) ? v : fallback;
			public void Set( string key, string value ) { if ( !Lost ) Values[key] = value; }
		}
	}
	[Flags] public enum ComponentFlags { None, NotNetworked = 1, NotSaved = 2, NotCloned = 4 }
	public class Component
	{
		public bool IsProxy, Enabled;
		public ComponentFlags Flags;
		public GameObject GameObject;
		public T GetComponent<T>() where T : class => GameObject?.Parts.OfType<T>().FirstOrDefault();
		protected virtual void OnUpdate() { }
		protected virtual void OnDisabled() { }
		public void Update() => OnUpdate();
		public void Disable() => OnDisabled();
	}
	public sealed class GameObject { public readonly List<object> Parts = new(); }
	public struct Vector3
	{
		public float x, y, z;
		public Vector3 WithZ( float value ) => this with { z = value };
		public float Length => MathF.Sqrt( x * x + y * y + z * z );
	}
	public class Scene { public bool IsEditor; }
	public class GameObjectSystem
	{
		public enum Stage { StartUpdate }
		protected Scene Scene;
		public GameObjectSystem( Scene scene ) => Scene = scene;
		protected void Listen( Stage stage, int order, Action run, string name ) { }
	}
	public class PlayerController : Component
	{
		public interface IEvents { void PreInput(); void OnJumped(); }
		public float WalkSpeed = 110, RunSpeed = 320, DuckedSpeed = 70;
		public Vector3 Velocity;
		public string AltMoveButton = "run";
		public bool RunByDefault, IsOnGround = true, IsSwimming, IsClimbing;
		public object Mode;
		public bool IsValid() => true;
	}
}
namespace Sandbox.Movement { public class SitMoveMode { } public class NoclipMoveMode { } }

namespace DarkRPNext
{
	public enum DrnNeed { Food, Water, Stamina }
	public static class DrnSurvival
	{
		public static bool Available = true, StaminaOn = true;
		public static int MoveSpeedPercent = 100, RegenPercent = 100, StaminaTrend;
		internal static StaminaMeter Meter = new();
		internal static StaminaRules Rules = StaminaRules.Default;
		public static bool Enabled( DrnNeed need ) => StaminaOn;
		public static void StaminaMoved() { }
		public static void StatusEffects() { }
		public static void Reset() { }
	}
	public static class DrnStatusEffects
	{
		public static void Register( string id, System.Delegate source ) { }
		public static void ResetSession() { }
	}
}

public class Dev { public void DevSurvivalTick() { } }
public static class GameManager
{
	public static int SprintMs, Jumps;
	public static Dev Current => null;
	public static void ReportStamina( int ms, int jumps ) { SprintMs += ms; Jumps += jumps; }
}

namespace DarkRPNext.Client
{
	public static partial class DrnPlayerSettings
	{
		public static long Account = 7;
		public static int Revision;
		private static long JoinedAccount() => Account;
	}
}
