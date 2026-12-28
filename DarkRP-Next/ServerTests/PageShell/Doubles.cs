// Stand-ins for the engine and game types the compiled files touch. They hold test state and decide nothing the panels decide.
global using Sandbox;
global using Sandbox.UI;
global using DarkRPNext;
global using DarkRPNext.Client;

public static class Application { public static ulong FrameCount; }
public static class Input { public static bool EscapePressed; }

namespace Sandbox
{
	public static class RealTime { public static double NowDouble; }
	public sealed class Connection
	{
		public static Connection Local;
		public string DisplayName;
		public SteamId SteamId;
	}
	public record struct SteamId( long Value );
}

namespace Sandbox.UI
{
	public record struct Rect( float Width, float Height, float Top = 0 )
	{
		public float Bottom => Top + Height;
	}
	public sealed class Box { public Rect Rect; }
	public sealed class Sheet { public void Load( string path ) { } }
	public sealed class ButtonEvent { public string Button; public bool StopPropagation; }

	public class Panel
	{
		public Panel Parent;
		public readonly List<Panel> Children = new();
		public bool Valid = true, IsDeleting, IsVisible = true, IsDragScrolling;
		public readonly Box Box = new();
		public float ScaleFromScreen = 1;
		public Sheet StyleSheet = new();
		public int Focused;
		public Rect? ScrolledTo;
		public T Add<T>( T child ) where T : Panel { child.Parent = this; Children.Add( child ); return child; }
		public IEnumerable<Panel> AncestorsAndSelf { get { for ( var p = this; p != null; p = p.Parent ) yield return p; } }
		public IEnumerable<Panel> Descendants => Children.SelectMany( c => new[] { c }.Concat( c.Descendants ) );
		public void Focus() { Focused++; InputFocus.Current = this; }
		public void ScrollIntoView( Rect rect ) => ScrolledTo = rect;
		public void AddClass( string name ) { }
		public void StateHasChanged() { }
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
		public virtual void OnButtonTyped( ButtonEvent e ) { }
		protected virtual int BuildHash() => 0;
	}
	public sealed class Button : Panel { }
	public static class PanelValid { public static bool IsValid( this Panel panel ) => panel is { Valid: true }; }
	public static class InputFocus { public static Panel Current, Next; }
}

namespace DarkRPNext
{
	public static class DrnFocus { public static bool Has = true; }
}

namespace DarkRPNext.Client
{
	public static class DrnTheme { public static int Revision; }
	public class DrnThemedPanel : Panel { }
	public static class DrnFormat { public static string Duration( long seconds ) => seconds + "s"; }
	public enum DrnNameRefusal { None, Taken, Invalid, Cooldown, NotAllowed, Failed }
	public static class DrnDevPageState
	{
		public enum Forced { None, Loading, Error }
		public static int Revision;
		public static Forced Value;
		public static Forced For( string key ) => Value;
	}
}

public sealed class GameManager
{
	public static string LocalJobTitle = "Citizen";
	public static event Action<Guid, bool, DrnNameRefusal, int> CharacterNameResult;
	public static readonly List<(Guid Request, string Was, string Next)> Renames = new();
	public static bool Accepts = true;
	public static int Listeners => CharacterNameResult?.GetInvocationList().Length ?? 0;
	public static void Answer( Guid request, bool accepted, DrnNameRefusal code, int waitMs ) => CharacterNameResult?.Invoke( request, accepted, code, waitMs );
	public static bool RequestCharacterNameChange( Guid request, string was, string next )
	{
		if ( Accepts ) Renames.Add( (request, was, next) );
		return Accepts;
	}
}

namespace DarkRPNext.Api
{
	public static class CivilianNames
	{
		// The real rule belongs to the API and is tested there; here "two words" is enough.
		public static bool IsValidLabel( string text ) => text?.Split( ' ' ) is { Length: 2 } words && words.All( w => w.Length > 1 && w.All( char.IsLetter ) );
	}
	public static class SocialActions
	{
		private sealed class Read : IDisposable { public bool Disposed; public void Dispose() => Disposed = true; }
		public static Action<string, string, int> Pending;
		public static IDisposable Last;
		public static int Reads;
		public static bool LastDisposed => Last is Read { Disposed: true };
		public static bool TryRequestCharacterSnapshot( Action<string, string, int> reply, out IDisposable request )
		{
			Reads++;
			Pending = reply;
			request = Last = new Read();
			return true;
		}
	}
}

namespace Sandbox
{
	public sealed class Texture
	{
		public static readonly Dictionary<string, Texture> Loaded = new();
		public static readonly List<string> Decoded = new();
		public static Texture Find( string path ) => Loaded.GetValueOrDefault( path );
		public static Texture Load( string path ) { Decoded.Add( path ); return path.Contains( "missing" ) ? null : Loaded[path] = new(); }
	}
}
