// Stand-ins for input, focus, panels and the other screens. Which press wins is decided by the game's code only.
using DarkRPNext;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

namespace Sandbox
{
	public static class Game { public static bool IsMainMenuVisible; public static Scene ActiveScene; }
	public sealed class Scene
	{
		public readonly List<object> Components = new();
		public bool IsDestroyed;
		public T Get<T>() where T : class => Components.OfType<T>().FirstOrDefault();
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>().ToArray();
		public bool IsValid() => true;
	}
	public static class Component { public interface ISceneStage { void Start(); } }
	public static class Application { public static ulong FrameCount = 100; }
	public static class Mouse { public static bool Active; }
	public record struct Vector2( float x, float y )
	{
		public static Vector2 operator +( Vector2 a, Vector2 b ) => new( a.x + b.x, a.y + b.y );
		public static Vector2 operator -( Vector2 a, Vector2 b ) => new( a.x - b.x, a.y - b.y );
		public static Vector2 operator /( Vector2 a, float b ) => new( a.x / b, a.y / b );
	}

	public static class Input
	{
		public static readonly HashSet<string> Now = new(), Held = new();
		public static bool EscapePressed, Suppressed, UsingController;
		public static bool Pressed( string action ) => Now.Contains( action );
		public static bool Down( string action ) => Held.Contains( action );
		public static void Clear( string action ) { Now.Remove( action ); Held.Remove( action ); }
		public static class Keyboard
		{
			public static bool Pressed( string key ) => Now.Contains( "key:" + key );
			public static bool Down( string key ) => Held.Contains( "key:" + key );
		}
	}
}

namespace Sandbox.UI
{
	public sealed class MousePanelEvent { public Panel Target; }

	public class Panel
	{
		private Panel parent;
		public readonly List<Panel> Children = new();
		public Panel Parent
		{
			get => parent;
			set { parent?.Children.Remove( this ); parent = value; value?.Children.Add( this ); }
		}
		public bool IsDeleting, IsVisible = true, AcceptsFocus = true;
		public Vector2 ScrollOffset;
		public float ScaleToScreen = 1f;
		public readonly Box Box = new();
		public T AddChild<T>( string classes ) where T : Panel, new() { var child = new T(); child.Parent = this; return child; }
		public IEnumerable<Panel> AncestorsAndSelf { get { for ( var p = this; p != null; p = p.Parent ) yield return p; } }
		public Panel FindPopupPanel() => null;
		public Panel FindRootPanel() => AncestorsAndSelf.Last();
		public void AddClass( string name ) { }
		public void SetClass( string name, bool on ) { }
		public void Focus() => InputFocus.Current = this;
		public void Blur() { if ( InputFocus.Current == this ) InputFocus.Current = null; if ( InputFocus.Next == this ) InputFocus.Next = null; }
		// Deferred like the engine: the panel stays a child until the frame ends.
		public void Delete() => IsDeleting = true;
		public void ScrollTo( Vector2 offset ) => ScrollOffset = offset;
		public virtual void Tick() { }
		protected virtual void OnClick( MousePanelEvent e ) { }
	}
	public class TextEntry : Panel { }
	public class Label : Panel { public bool Tokenize; public string Text; }
	public class IconPanel : Panel { public string Text; }
	public sealed class Box { public Rect Rect; }
	public struct Rect { public Vector2 Position, Size; }
	public static class InputFocus { public static Panel Current, Next; }
}

namespace DarkRPNext.Client
{
	public class DrnThemedPanel : Sandbox.UI.Panel { }

	public static class DrnFocus { public static bool Has = true; }
	public static class SpawnMenuHost { public static bool IsOpen; }
	public class Inventory { public static bool IsOpen; }
	public class DrnScoreboard { }
	public enum HudElement { Inventory, ToolMenu }
	public static class Hud { public static bool Visible = true; public static bool IsVisible( HudElement element ) => Visible; }
	public class ReplyRow { public double Expires = 1; }
	public class PrivateReplies { public bool HandlesInput, CoversEditor; public readonly List<ReplyRow> Entries = new() { new() }; }
	public static class RealTime { public static double NowDouble; }
	public static class CityKeyRelay { public static ulong HandledFrame; }

	public enum DrnControl { City = 1, CityAlternate, Inventory, ScoreboardToggle, PrivateReplies, PrivateRepliesAlternate, HotbarSelect1, HotbarSelect2, HotbarSelect3, HotbarManage, Emotes, MedicalAccept, MedicalDecline }
	public enum DrnControlState { Off, Ready }
	public readonly record struct Chord( string Key, bool Alt, bool IsOff );
	public static class DrnControls
	{
		public static bool AltHeld;
		public static readonly HashSet<DrnControl> Now = new();
		public static bool Pressed( DrnControl control ) => Now.Contains( control );
		public static DrnControlState State( DrnControl control ) => DrnControlState.Off;
		public static Chord Binding( DrnControl control ) => default;
	}

	public class PlayerInventory
	{
		public readonly List<BaseCombatWeapon> Weapons = new();
		public BaseCombatWeapon ActiveWeapon;
		public void SwitchWeapon( BaseCombatWeapon weapon ) => ActiveWeapon = weapon;
	}
	public class BaseCombatWeapon { public PlayerInventory Inventory; }
	public class Toolgun : BaseCombatWeapon { }
	public static class Valid
	{
		public static bool IsValid( this BaseCombatWeapon weapon ) => weapon != null;
		public static bool IsValid( this Panel panel ) => panel is { IsDeleting: false };
		public static bool IsValid( this Inventory inventory ) => inventory != null;
		public static bool IsValid( this DrnScoreboard board ) => board != null;
		public static bool IsValid( this Scene scene ) => scene != null;
	}

	internal static class DrnLoadout
	{
		internal static State Layout = new();
		internal static bool Ready = true;
		internal static readonly List<string> Sent = new();
		internal static void Send( string action, int a = 0, int b = 0, string key = "" ) => Sent.Add( $"{action} {a} {key}".Trim() );
		internal sealed class State
		{
			internal int Active;
			internal readonly string[] Slots = Enumerable.Repeat( "", DrnLayout.Size ).ToArray();
			internal int Start => Active * DrnLayout.Width;
			internal string this[int slot] => Slots[slot];
		}
	}

	// The HUD mount's state around the copied gate and shortcut read.
	internal sealed partial class Hotbar
	{
		internal Scene Scene;
		internal PlayerInventory inventory = new();
		internal readonly List<BaseCombatWeapon> weaponHistory = new();
		internal BaseCombatWeapon[] sources = new BaseCombatWeapon[DrnLayout.Width];
		internal BaseCombatWeapon equipped;
		internal bool keyboard, pointer, swapping;
		private ulong? lastAction;
		private bool CurrentInventory( out PlayerInventory current ) { current = inventory; return true; }
		private bool SameItems() => true;
		private void RevealBar() { }
		private BaseCombatWeapon WeaponAt( int column ) => sources[column];

		internal bool Open() => Available();
		internal void Read() { equipped = inventory.ActiveWeapon; ReadShortcut(); }
	}

	// The menu overlay around its copied frame handler.
	public partial class CityOverlay : Component.ISceneStage
	{
		internal Scene Scene;
		internal Panel Panel = new();
		private protected Panel Sheet = new();
		private bool closing;
		internal bool Closed => closing;
		private bool SessionValid() => true;
		private void EnsureOverlaySheet() { }
		private void Close() => closing = true;
		private bool CloseForNavigation() { Close(); return true; }
		internal void Frame() => ((Component.ISceneStage)this).Start();
	}

	// One page with an inner layer, standing for the pages that override DismissLayer.
	internal sealed class DrnMenuShell : CityOverlay
	{
		internal bool Layer;
		internal int Shortcuts, Pages;
		private protected override bool HandleShortcut() { if ( !Input.Now.Contains( "key:M" ) ) return false; Shortcuts++; return true; }
		private protected override bool DismissLayer() { if ( !Layer ) return false; Layer = false; return true; }
		private protected override void ChangePage( int step ) => Pages += step;
	}

	// The level-5 and level-7 keys, around their copied gates.
	internal sealed class Player { internal Scene Scene; }
	internal static partial class DrnBuilderWheel { internal static bool Opens( Player player ) => Gate( player, true ); }
	internal static partial class DrnUsePrompt { }

	internal sealed partial class EmoteKey
	{
		internal Scene Scene;
		internal int Opened;
		private bool open;
		private const DrnControl key = DrnControl.Emotes;
		private void OpenWheel( bool keepOpen ) => Opened++;
	}

	internal sealed record Offer( Guid Id );
	internal static class GameManager
	{
		internal static Offer LocalMedicalOffer = new( Guid.NewGuid() );
		internal static int Answers, Drops;
		internal static void RequestHeldWeaponDrop( Guid request ) => Drops++;
		internal static void RequestMedicalOfferAnswer( Guid id, bool accept, Guid request ) => Answers++;
	}
	internal sealed partial class CareKeys
	{
		private bool Ready => true;
		private Guid Begin() => Guid.NewGuid();
		partial void Poll();
		internal void Frame() => Poll();
	}

	internal sealed partial class DropKey { }

	internal sealed class Dialog : DrnOverlayHost
	{
		internal bool Attach( Panel source, bool _ ) => Attach( source );
	}

	internal static partial class Roster { internal static string Blocked( Scene scene ) => Blocker( scene ); }
}
