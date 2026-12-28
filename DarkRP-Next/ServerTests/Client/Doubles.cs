// Only the s&box surface used by the linked panels and notice catalog. No renderer or network.
global using System.Numerics;
global using AssetTypeAttribute = Sandbox.AssetTypeAttribute;
using DarkRPNext.Client;
using Sandbox.UI;

public class ConCmdAttribute( string name ) : Attribute { public string Help { get; set; } = name; }
public class ConVarAttribute( string name ) : Attribute { public string Help { get; set; } = name; }
public static class Validity { public static bool IsValid( this object value ) => value != null; }
public static class Application { public static bool IsDedicatedServer, IsEditor, IsFocused = true; public static ulong FrameCount { get; set; } }
public static class Log { public static List<string> Messages = []; public static void Info( string s ) => Messages.Add( s ); public static void Warning( string s ) => Messages.Add( s ); }
public static class Game
{
	public static Scene ActiveScene = new();
	internal static GuideLanguage Language;
	internal static PaletteStore Cookies { get; set; } = new();
	public static bool IsMainMenuVisible { get; set; }
	public static bool IsOnMenu { get; set; }
}
internal record InputAction( string Name, string Title );
internal sealed class GuideLanguage( Dictionary<string,string> phrases )
{
	internal string SelectedCode { get; init; } = "en";
	internal string GetPhrase( string key, Dictionary<string,object> data = null )
	{
		var phrase = phrases.GetValueOrDefault( key, key );
		if ( data != null )
			foreach ( var (name,value) in data ) phrase = phrase.Replace( "{" + name + "}", value?.ToString() );
		return phrase;
	}
}
public abstract class GameObjectSystem( Scene scene ) : IDisposable
{
	protected Scene Scene { get; } = scene;
	public virtual void Dispose() { }
}

namespace DarkRPNext.Client
{
	internal sealed class RosterShortcut( Scene scene ) : GameObjectSystem( scene )
	{
		internal bool Mounted { get; set; }
	}
}

public partial class Scene
{
	internal GameObjectSystem ReceiptSystem;
	internal RosterShortcut RosterSystem;
	public T GetSystem<T>() where T : GameObjectSystem => RosterSystem as T ?? ReceiptSystem as T;
	public bool IsEditor;
	public bool IsDestroyed;
	public DrnMenuShell Guide;
	public OtherOverlay Other;
	public CivicBallotPanel Ballot;

	public StaffInbox Inbox;
	public StaffComposer Composer;
	public DrnIntro Intro;
	public DrnWhatsNew WhatsNew;
	public PrivateReplies Replies;
	public List<Component> Retiring = [];
	internal Action OnNextPrivateReplyLookup;
	internal int PrivateReplyLookups { get; private set; }
	public IEnumerable<T> GetAllComponents<T>()
	{
		if ( typeof(T) == typeof(PrivateReplies) )
		{
			PrivateReplyLookups++;
			var callback = OnNextPrivateReplyLookup;
			OnNextPrivateReplyLookup = null;
			callback?.Invoke();
		}
		return Retiring.Concat( Maps ).Concat( new Component[] { Guide, Other, Ballot, Inbox, Composer, Replies, Intro, WhatsNew } ).OfType<T>();
	}
}
public readonly record struct Vector2( float X, float Y )
{
	public float y => Y;
	public static Vector2 Zero => default;
	public static Vector2 operator +( Vector2 a, Vector2 b ) => new( a.X + b.X, a.Y + b.Y );
	public static Vector2 operator -( Vector2 a, Vector2 b ) => new( a.X - b.X, a.Y - b.Y );
}
public readonly partial record struct Vector3( float X, float Y, float Z )
{
	public float x => X;
	public float y => Y;
	public float Distance( Vector3 b ) => System.Numerics.Vector3.Distance( new( X, Y, Z ), new( b.X, b.Y, b.Z ) );
	public bool IsFinite => float.IsFinite( X ) && float.IsFinite( Y ) && float.IsFinite( Z );
}

public class Connection( long account )
{
	public bool IsActive { get; set; } = true;
	public string DisplayName { get; set; } = "QA Resident";
	public static Connection Local;
	public static Connection[] All = [];
	public static Connection Find( Guid id ) => All.FirstOrDefault( actor => actor.Id == id );
	public Guid Id { get; set; } = Guid.NewGuid();
	public bool IsHost;
	public TestSteamId SteamId { get; internal set; } = new( account );
	public record TestSteamId( long Value );
}

public sealed partial class GameManager
{
	public static GameManager Current;
#if !DRN_REAL_HUD_ECONOMY
	internal static (long? Wallet, long? Gross, int? IntervalSeconds) LocalHudEconomy { get; set; }
#endif
	internal void DeliverJobTitle( Guid recipient, Guid pawnId, string english, string french, bool changed ) =>
		ReceiveTitledJobRevision( recipient, pawnId, english, french, changed );
	internal void DeliverJobChange( Guid recipient ) => ReceiveJobRevision( recipient );
	public Scene Scene = Game.ActiveScene;
	// The editor dev session's Protect stand-in (GameManager.DevSession.Protect.cs) needs the dev session, which this
	// suite does not compile. Outside the editor it does nothing, as here.
	private void DevProtectStack( Connection caller, Guid request, string id, int expectedCount, bool expectedPersonal, bool enabled ) { }
	public static List<string> Requests = [];
	public static List<(string Recipient, string Amount)> Quotes = [];
	internal static readonly List<(string Recipient,string Amount,Guid Request)> PaymentReviews = [];
	internal static readonly List<Guid> PaymentCancellations = [];
	internal static readonly List<string> PaymentConfirmations = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestPaymentQuote( string recipient, string amount, bool capture = true ) => Quotes.Add( (recipient, amount) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestGuidePayment( string recipient, string amount, Guid request, bool capture = true ) =>
		PaymentReviews.Add( (recipient,amount,request) );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestPaymentCancellation( Guid code, bool capture = true ) => PaymentCancellations.Add( code );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestPaymentConfirmation( string code, bool capture = true ) => PaymentConfirmations.Add( code );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestScreenPaymentConfirmation( string code, bool capture = true ) => PaymentConfirmations.Add( code );
	internal void DeliverPaymentReview( Guid player, Guid request, string id, int amount, Guid code ) =>
		ReceivePaymentReview( player, request, id, amount, code );
	// Capture picker calls without requiring the engine's outbound RPC generator.
	// The parameterless command and both inbound methods still use production code.
	public static void PreviewAccess( string recipient, string right, string change ) =>
		Requests.Add( $"rp_access {recipient} {right} {change}" );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	public static void RoleplayCommand( string command, bool capture = true ) => Requests.Add( command );
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	public static void ScreenRoleplayCommand( string command, bool capture = true ) => Requests.Add( command );
	public static void ReadNoticeboard() => Requests.Add( "nearby" );
}
public partial class Component
{
	protected virtual void OnDestroy() { }
	internal void ForceDestroy()
	{
		GameObject.IsDestroyed = true;
		OnDestroy();
		GameObject.Destroy();
	}
	public interface ISceneStage { void Start(); }
	public Scene Scene = Game.ActiveScene;
	public GameObject GameObject;
}
public class ScreenPanel : Component { public int ZIndex; }
public enum GameObjectFlags { NotSaved = 1, NotNetworked = 2 }
public partial class GameObject( bool active, string name )
{
	private readonly Scene scene = Game.ActiveScene;
	public Guid Id { get; } = Guid.NewGuid();
	public bool IsDestroyed;
	public GameObjectFlags Flags;
	public T AddComponent<T>() where T : Component, new()
	{
		var component = new T { GameObject = this };
		if ( active && name != null && component is DrnMenuShell guide ) scene.Guide = guide;
		if ( active && component is PrivateReplies replies ) scene.Replies = replies;
		if ( active && name != null && component is OtherOverlay other ) scene.Other = other;
		if ( active && name != null && component is CivicBallotPanel ballot ) scene.Ballot = ballot;
		if ( active && component is StaffInbox inbox ) scene.Inbox = inbox;
		if ( active && component is StaffComposer composer ) scene.Composer = composer;
		if ( active && component is DrnIntro intro ) scene.Intro = intro;
		if ( active && component is DrnWhatsNew notice ) scene.WhatsNew = notice;
		return component;
	}
	internal Action DuringDestroy;
	public void Destroy()
	{
		var overlay = scene.GetAllComponents<CityOverlay>().FirstOrDefault( item => item.GameObject == this );
		if ( overlay != null )
		{
			scene.Retiring.Add( overlay );
			if ( InputFocus.Current?.AncestorsAndSelf.Contains( overlay.Panel ) == true ) InputFocus.Current = null;
		}
		if ( scene.Guide?.GameObject == this ) scene.Guide = null;
		if ( scene.Replies?.GameObject == this ) scene.Replies = null;
		if ( scene.Other?.GameObject == this ) scene.Other = null;
		if ( scene.Ballot?.GameObject == this ) scene.Ballot = null;
		if ( scene.Intro?.GameObject == this ) scene.Intro = null;
		if ( scene.WhatsNew?.GameObject == this ) scene.WhatsNew = null;
		if ( scene.Inbox?.GameObject == this ) scene.Inbox = null;
		if ( scene.Composer?.GameObject == this ) scene.Composer = null;
		var callback = DuringDestroy;
		DuringDestroy = null;
		callback?.Invoke();
	}
}
public sealed class ParameterAttribute : Attribute { }
public enum InputGlyphSize { Medium }
public sealed class TestGlyph( int width, int height )
{
	public int Width => width;
	public int Height => height;
}
public static partial class Input
{
	internal static TestGlyph UseGlyph { get; set; }
	internal static TestGlyph GetGlyph( string action, InputGlyphSize size, bool fallback ) =>
		action == "Use" && size == InputGlyphSize.Medium && !fallback ? UseGlyph : null;
	public static bool EscapePressed, Suppressed, UsingController;
	public static bool Down( string action ) => ControllerAction == action;
	public static string ControllerAction;
	public static bool Pressed( string action ) => !Suppressed && ControllerAction == action;
	public static class Keyboard
	{
		internal static TestGlyph GetGlyph( string key, InputGlyphSize size, bool fallback ) => null;
		public static string[] Keys = [], Held = [], Bindings = [];
		public static bool Down( string key ) => Held.Contains( key ) || Pressed( key );
		public static string BoundKey;
		public static IReadOnlyList<string> GetBoundActions( string[] keys ) =>
			keys.Length == 1 && (keys[0] is "F4" or "M" or "P" or "F6" or "L") && (BoundKey == null || keys[0] == BoundKey) ? Bindings : [];
		public static bool Pressed( string key ) => Keys.Contains( key );
	}
}

namespace Sandbox.UI
{
	public static class InputFocus { public static Panel Current, Next; public static void Clear() => Current = Next = null; }
	public class TextEntry : Panel
	{
		public string Placeholder;
		public int MaxLength;
		public bool Multiline, UndoCleared;
		public bool HasFocus => InputFocus.Current == this;
		internal int TextWrites { get; private set; }
		public string Text { get => field; set { field = value; TextWrites++; } } = "";
		public void ClearUndoHistory() => UndoCleared = true;
	}
	public class PanelComponent : Component
	{
		public bool Active => GameObject?.IsDestroyed == false;
		public Panel Panel = new();
		protected virtual void OnTreeFirstBuilt() { }
		protected virtual void OnTreeBuilt() { }
		internal void RenderTree() => OnTreeFirstBuilt();
		protected virtual int BuildHash() => 0;
		internal int Redraws { get; private set; }
		protected void StateHasChanged() => Redraws++;
	}
	public partial class Panel
	{
		protected virtual void OnAfterTreeRender( bool firstTime ) { }
		private bool locallyVisible = true;
		public bool IsVisible
		{
			get => AncestorsAndSelf.All( panel => panel.locallyVisible && !panel.IsDeleting && panel.Display != DisplayMode.None );
			set => locallyVisible = value;
		}
		public bool HasHovered { get; set; }
		public TestGlyph BackgroundImage { get; set; }
		public float? AspectRatio { get; set; }
		public T AddChild<T>( string css ) where T : Panel, new()
		{
			var child = AddChild<T>();
			child.SetClass( css, true );
			return child;
		}
		public Panel[] Descendants = [];
		public Panel Parent;
		public IEnumerable<Panel> AncestorsAndSelf
		{
			get
			{
				for ( var panel = this; panel != null; panel = panel.Parent ) yield return panel;
			}
		}
		public bool Selected;
		public void Blur()
		{
			if ( InputFocus.Next == this ) InputFocus.Next = null;
			if ( InputFocus.Current == this ) InputFocus.Current = null;
		}
		internal bool RejectNextFocus;
		public bool Focus()
		{
			if ( RejectNextFocus ) { RejectNextFocus = false; return false; }
			InputFocus.Current = this;
			return true;
		}
		public int? ScrollTarget;
		public Vector2 ScrollOffset;
		public void ScrollTo( Vector2 offset ) => ScrollOffset = offset;
		// Keep the fixture's scroll target ID separate from the measured height.
		public readonly record struct LayoutRect( int Target, int Height )
		{
			public float Width { get; init; }
			public float Top { get; init; }
			public float Bottom => Top + Height;
		}
		public readonly record struct LayoutBox( LayoutRect Rect )
		{
			public static implicit operator LayoutBox( (int Target, int Height) value ) =>
				new( new LayoutRect( value.Target, value.Height ) );
		}
		public LayoutBox Box;
		internal string RowClass = "choice";
		public IEnumerable<Panel> Children => Descendants;
		private readonly HashSet<string> classes = [];
		public bool HasClass( string name ) => name == RowClass || classes.Contains( name );
		public void SetClass( string name, bool enabled ) { if ( name == "selected" ) Selected = enabled; else if ( enabled ) classes.Add( name ); else classes.Remove( name ); }
		internal List<int> ScrollCalls { get; } = [];
		public void ScrollIntoView( LayoutRect rect )
		{
			ScrollCalls.Add( rect.Target );
			ScrollTarget = rect.Target;
		}
	}
}

namespace DarkRPNext.Client
{
	public abstract partial class CityOverlay
	{
		internal void ClickDismiss() => Dismiss();
	}

	public partial class DrnMenuShell
	{
		internal bool OnCourierTopic => topic == Courier; // Topics (the name list) is deleted after R-11 step 7
        internal int SelectedPage => Page;
		// Retired (R-11 step 3, Client UI): the header Jobs, Notices and payment link helpers (NoticesLink, PaymentLink, OpenPayment).
		internal Sandbox.UI.Panel RenderGuide() => Sheet = new();
		internal void SelectTopic( int index ) => Show( index );
		// DrnMenuShell.BuildOpener.cs needs the Build workspace (DrnWorkspace), which this suite does not compile; DrnMenu.TryOpenBuild
		// forwards here, so a stand-in records the page.
		internal static readonly List<DrnBuild.Page> BuildOpens = [];
		internal static bool TryOpenBuild( DrnBuild.Page page = DrnBuild.Page.Guide ) { BuildOpens.Add( page ); return true; }
	}
}


namespace Sandbox
{
	public class GameResource { }
	public enum AssetTypeFlags { NoEmbedding }
	public class AssetTypeAttribute : Attribute
	{
		public string Name { get; set; }
		public string Extension { get; set; }
		public AssetTypeFlags Flags { get; set; }
	}

	public static class ResourceLibrary
	{
		public static GameResource[] Mounted = [];
		public static bool Unavailable;
		public static IEnumerable<T> GetAll<T>() => Unavailable
			? throw new InvalidOperationException( "Test mount failure" )
			: Mounted.Cast<T>();
	}
}

namespace DarkRPNext.Client
{
	// d202721/284e293: the old CityNotices window is gone; City > Notices (DrnCityPage) replaced it. DrnMenuShell.razor.cs and
	// Api/CityGuide.cs still name CityNotices on HEAD (Open, OpenAttendance, type patterns), so this entry-point-only
	// double mirrors the product stub, compiled instead (DRN_CITYNOTICES_STUB) while that file exists. Never mounted.
#if !DRN_CITYNOTICES_STUB
	public class CityNotices : CityOverlay
	{
		public static void Toggle() => Open();
		internal static void Open() => DrnCityPage.OpenNotices();
		internal static void OpenAttendance() => DrnCityPage.OpenNotices();
	}
#endif

	// The real page is not compiled into the suite; checks count the route into City > Notices only.
	public partial class DrnCityPage
	{
		internal static int NoticeOpens;
		internal static bool OpenNotices()
		{
			NoticeOpens++;
			return true;
		}
	}

	// A plain city overlay for checks that need "another overlay is open" (formerly CityNotices).
	public sealed class OtherOverlay : CityOverlay
	{
		public static void Toggle() => Switch<OtherOverlay>( "Other overlay" );
	}
}

public readonly struct Transform { }
public static class Networking { public static bool IsHost { get; set; } public static bool IsActive { get; set; } = true; }
public sealed partial class Player : Component
{
	public new Player Network => this;
	public Connection Owner { get; init; }
}
