// Minimal scene and drawing doubles for local callback behavior only.
namespace Sandbox
{
	public static class Application { public static bool IsDedicatedServer, IsFocused = true; }
	public static class Networking
	{
		public static bool IsActive = true;
		public static bool IsHost => !IsActive || Application.IsDedicatedServer;
		public static bool IsClient => IsActive && !IsHost;
	}
	public static class Game { public static Scene ActiveScene; }
	public static class Input
	{
		public static class Keyboard
		{
			public static bool Held, Preview, Next;
			public static bool FreshBell, FreshPreview, FreshAlder, Alder, Replies;
			public static bool Pressed( string key ) => key switch
			{
				"F7" => FreshBell, "F8" => FreshPreview, "F9" => Next, "F10" => FreshAlder, _ => false
			};
			public static bool Down( string key ) => (Held && key == "F7") || (Preview && key == "F8")
				|| (Alder && key == "F10") || (Replies && key == "F6");
		}
	}
	public sealed class Scene
	{
		public bool IsEditor, IsDestroyed;
		internal readonly List<GameObjectSystem> Systems = new();
		public T GetSystem<T>() where T : GameObjectSystem => Systems.OfType<T>().SingleOrDefault();
		public Camera Camera = new();
		public bool IsValid() => true;
	}
	public abstract class GameObjectSystem : IDisposable
	{
		public enum Stage { StartUpdate, FinishUpdate }
		public Scene Scene { get; }
		public Action Tick { get; private set; }
		public Action Finish { get; private set; }
		protected GameObjectSystem( Scene scene ) { Scene = scene; scene.Systems.Add( this ); }
		protected void Listen( Stage stage, int order, Action action, string name )
		{
			if ( stage == Stage.StartUpdate ) Tick += action;
			else Finish += action;
		}
		public void Dispose() { Tick = Finish = null; Scene.Systems.Remove( this ); }
	}
	public record struct Rect( float X, float Y, float Width, float Height );
	public record struct Color( float R, float G, float B, float A = 1 )
	{
		public static Color White => new( 1, 1, 1 );
		public Color WithAlpha( float alpha ) => this with { A = alpha };
	}
	public enum TextFlag { Center = 1, WordWrap = 2 }
	public struct TextStyle { public int FontSize, FontWeight; public Color Color; public TextFlag Alignment; }
	public sealed class Camera : IDisposable
	{
		public Rect Bounds = new( 0, 0, 320, 240 );
		public List<string> Lines = new();
		public Color Fill;
		public TextStyle TextStyle;
		public bool IsValid() => true;
		public Camera BeginHud() => this;
		public void Rect( Rect rect, int corners ) {}
		public void Text( string text, Rect rect ) => Lines.Add( text );
		public void Dispose() {}
	}
}
namespace Sandbox.UI
{
	public static class InputFocus { public static object Current, Next; }
}
namespace BellFixture
{
	using Sandbox.UI;
	using DarkRPNext;

	public static class Checks
	{
		public static void Run( string json )
		{
			var board = System.Text.Json.JsonSerializer.Deserialize<NoticeboardResource>( json,
				new System.Text.Json.JsonSerializerOptions {
					UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
				} );
			if ( board.BoardId != "bellsquare.club" || board.SchemaVersion != 1 ) throw new Exception( "Board identity" );
			var scene = Game.ActiveScene = new Scene();
			ResourceLibrary.Mounted = board;
			Application.IsDedicatedServer = true;
			using var server = new BellSquareReader( scene );
			if ( server.Tick != null ) throw new Exception( "Dedicated hook" );
			Application.IsDedicatedServer = false;
			server.Dispose();
			using var preview = new BellSquareReader( new Scene { IsEditor = true } );
			if ( preview.Tick != null ) throw new Exception( "Editor hook" );

			Networking.IsActive = false;
			var reader = new BellSquareReader( scene );
			var lines = scene.Camera.Lines;
			reader.Tick();
			Input.Keyboard.Held = true;
			reader.Tick();
			Networking.IsActive = true;
			Connection.Host.IsActive = false;
			reader.Tick();
			Connection.Host.IsActive = true;
			Connection.Local.IsActive = false;
			reader.Tick();
			Connection.Local.IsActive = true;
			reader.Tick();
			if ( lines.Count != 0 ) throw new Exception( "Bell Square held through join" );
			Input.Keyboard.FreshBell = true;
			NoticeboardPresentation.Draw( scene, "quayside.market" );
			Application.IsDedicatedServer = true;
			reader.Tick();
			Application.IsDedicatedServer = false;
			Application.IsFocused = false;
			reader.Tick();
			Application.IsFocused = true;
			InputFocus.Next = new object();
			reader.Tick();
			InputFocus.Next = null;
			Game.ActiveScene = new Scene();
			reader.Tick();
			Game.ActiveScene = scene;
			ResourceLibrary.Mounted = null;
			reader.Tick();
			ResourceLibrary.Mounted = board;
			board.BoardId = "other.club";
			reader.Tick();
			board.BoardId = "bellsquare.club";
			board.SchemaVersion = 2;
			reader.Tick();
			board.SchemaVersion = 1;
			var message = board.Message;
			board.Message = "<invalid>";
			reader.Tick();
			board.Message = message;
			if ( lines.Count != 0 ) throw new Exception( "Unexpected notice" );
			reader.Tick();
			if ( !lines.SequenceEqual( new[] { board.Heading, message, "Release F7 to close" } ) )
				throw new Exception( "Expected exactly one notice" );
			lines.Clear();
			Input.Keyboard.FreshBell = false;
			Input.Keyboard.Replies = true;
			reader.Tick();
			Input.Keyboard.Replies = false;
			reader.Tick();
			if ( lines.Count != 0 ) throw new Exception( "Bell Square held through F6" );
			Input.Keyboard.Held = false;
			reader.Tick();
			reader.Dispose();
			if ( lines.Count != 0 || reader.Tick != null ) throw new Exception( "Release or disposal" );
		}
	}
}
