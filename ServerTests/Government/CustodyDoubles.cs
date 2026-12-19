using DarkRPNext.Api;

// Engine stand-ins for CustodyTransitions.Server.cs: the scene, the host flags it checks before every call, Log and the
// CustodyEvents publisher (a GameObjectSystem in the game). Each flag can be flipped by the checks.
namespace DarkRPNext
{
	public sealed class Scene
	{
		public bool Valid = true, IsDestroyed, IsEditor;
		public bool IsValid() => Valid;
	}

	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Game
	{
		public static bool IsOnMenu;
		public static Scene ActiveScene;
	}

	public static class Log
	{
		public static readonly List<string> Warnings = new();
		public static void Warning( string text ) => Warnings.Add( text );
	}

	internal static class CustodyEvents
	{
		internal static readonly List<CustodyChanged> Published = new();
		/// <summary>Runs inside Publish, as an observer would.</summary>
		internal static Action<CustodyChanged> Observer;
		internal static void Publish( Scene scene, CustodyChanged change )
		{
			Published.Add( change );
			Observer?.Invoke( change );
		}
	}
}
