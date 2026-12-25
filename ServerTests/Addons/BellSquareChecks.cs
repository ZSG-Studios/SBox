// Minimal scene and drawing doubles for local callback behavior only.
namespace DarkRPNext
{
	internal static class DrnFocus { public static bool Has => Sandbox.Application.IsFocused; }
}
namespace DarkRPNext.Client
{
	internal static class DrnControls { public static bool AnyHeld() => Sandbox.NoticeInput.Replies; }
}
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

	public sealed class ConCmdAttribute( string name ) : Attribute
	{
		public string Name => name;
		public string Help { get; set; }
	}
	public static class NoticeInput
	{
		public static bool Replies;
		public static void Run( string command, params object[] args )
		{
			var method = typeof( DarkRPNext.NoticeboardPresentation )
				.GetMethods( System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static )
				.Single( m => m.GetCustomAttributes( typeof( ConCmdAttribute ), false )
					.Cast<ConCmdAttribute>().Any( a => a.Name == command ) );
			method.Invoke( null, args );
		}
		public static void Open( string name )
		{
			void Toggle()
			{
				if ( name == "card" || name == "preview" ) Run( "rp_notice_" + name );
				else Run( "rp_notice_toggle", name );
			}
			if ( DarkRPNext.NoticeboardPresentation.IsOpen( name ) ) Toggle();
			Toggle();
			if ( !DarkRPNext.NoticeboardPresentation.IsOpen( name ) ) throw new Exception( name );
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
			bool fresh = false;
			void Frame()
			{
				if ( fresh ) NoticeInput.Open( "card" );
				NoticeboardPresentation.AdvanceFrame();
				reader.Tick();
			}
			Frame();
			NoticeInput.Open( "card" );
			Frame();
			Networking.IsActive = true;
			Connection.Host.IsActive = false;
			Frame();
			Connection.Host.IsActive = true;
			Connection.Local.IsActive = false;
			Frame();
			Connection.Local.IsActive = true;
			Frame();
			if ( lines.Count != 0 ) throw new Exception( "Bell Square held through join" );
			fresh = true;
			NoticeboardPresentation.Draw( scene, "quayside.market" );
			Application.IsDedicatedServer = true;
			Frame();
			Application.IsDedicatedServer = false;
			Application.IsFocused = false;
			Frame();
			Application.IsFocused = true;
			InputFocus.Next = new object();
			Frame();
			InputFocus.Next = null;
			Game.ActiveScene = new Scene();
			Frame();
			Game.ActiveScene = scene;
			ResourceLibrary.Mounted = null;
			Frame();
			ResourceLibrary.Mounted = board;
			board.BoardId = "other.club";
			Frame();
			board.BoardId = "bellsquare.club";
			board.SchemaVersion = 2;
			Frame();
			board.SchemaVersion = 1;
			var message = board.Message;
			board.Message = "<invalid>";
			Frame();
			board.Message = message;
			if ( lines.Count != 0 ) throw new Exception( "Unexpected notice" );
			Frame();
			if ( !lines.SequenceEqual( new[] { board.Heading, message, "Run rp_notice_card again to close" } ) )
				throw new Exception( "Expected exactly one notice" );
			lines.Clear();
			fresh = false;
			NoticeInput.Replies = true;
			Frame();
			NoticeInput.Replies = false;
			Frame();
			if ( lines.Count != 0 ) throw new Exception( "Bell Square open through private replies" );
			NoticeInput.Run( "rp_notice_card" );
			Frame();
			reader.Dispose();
			if ( lines.Count != 0 || reader.Tick != null ) throw new Exception( "Release or disposal" );
		}
	}
}
