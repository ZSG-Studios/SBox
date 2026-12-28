// Stand-ins for the engine and for the screen and mount members the real code reads. No HUD rule lives here.
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

namespace Sandbox
{
	public static class Game { public static readonly Cookies Cookies = new(); public static Scene ActiveScene; }
	public sealed class Cookies
	{
		public readonly Dictionary<string, string> Store = new();
		public T Get<T>( string key, T fallback ) => Store.TryGetValue( key, out var value ) ? (T)(object)value : fallback;
		public void Set<T>( string key, T value ) => Store[key] = (string)(object)value;
	}
	public sealed class Connection
	{
		public static Connection Local;
		public Guid Id = Guid.NewGuid();
		public bool IsActive = true;
		public SteamIdValue SteamId;
	}
	public struct SteamIdValue { public long Value; }
	public static class Log { public static void Warning( string text ) { } }
	[Flags] public enum NetFlags { HostOnly = 1 }
	public static class Rpc { [AttributeUsage( AttributeTargets.Method )] public sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } } }
	public sealed class Scene
	{
		public bool IsDestroyed, IsLoading;
		public readonly List<object> Components = new();
		public T Get<T>() where T : class => Components.OfType<T>().FirstOrDefault();
		public bool IsValid() => !IsDestroyed;
	}
	public sealed class GameObject { public bool IsDestroyed; }
	public static class Application { public static ulong FrameCount = 100; public static bool IsDedicatedServer => false; }
	public static class RealTime { public static double NowDouble = 1000; public static float Now => (float)NowDouble; }
	public static class Input
	{
		public static bool UsingController;
		public static class Keyboard
		{
			public static bool Down( string key ) => false;
			public static bool Pressed( string key ) => false;
			public static IEnumerable<ActionInfo> GetBoundActions( string[] buttons ) => Array.Empty<ActionInfo>();
		}
		public sealed record ActionInfo( string Name );
	}
	public struct RealTimeSince
	{
		private double since;
		public static implicit operator float( RealTimeSince value ) => (float)(RealTime.NowDouble - value.since);
		public static implicit operator RealTimeSince( float ago ) => new() { since = RealTime.NowDouble - ago };
	}
	public struct Rect { public float Width, Height; }
	public readonly record struct Length( float Value ) { public static Length Pixels( float value ) => new( value ); }
}

namespace Sandbox.Utility
{
	public static class Steam { public static Sandbox.SteamIdValue SteamId; }
}

namespace Sandbox.UI
{
	public sealed class PanelStyle
	{
		public string Text = "";
		public float? Opacity;
		public Length? Bottom;
		public Length? Left;
		public void Set( string css ) => Text = css;
	}
	public sealed class Box { public Rect ClipRect; }
	public class Panel
	{
		public readonly PanelStyle Style = new();
		public readonly Box Box = new();
		public Panel Parent;
		public float ScaleFromScreen = 1f;
		public bool IsDeleting;
		public bool IsValid() => !IsDeleting;
		public void SetClass( string name, bool on ) { }
	}
	public class TextEntry : Panel { }
	public static class InputFocus { public static Panel Current, Next; }
}

public sealed class GameManager { public static GameManager Current; }

public sealed class Player
{
	public static Player Local;
	public static Player FindLocalPlayer() => Local;
	public Scene Scene;
	public readonly NetworkState Network = new();
	public bool IsValid() => true;
	public sealed class NetworkState { public Connection Owner; }
}

namespace DarkRPNext.Client
{
	static class Appearance
	{
		public const int Original = 1;
		public static bool Valid( int preset ) => preset is > 0 and < 10;
	}

	public static class DrnTheme
	{
		public static readonly Palette Current = new( "#101010", "#f0f0f0", "#303030" );
		public sealed record Palette( string Background, string Text, string Raised ) { public string Accent => Text; }
		public static string Mix( string a, string b, int share ) => a;
	}
	public static class DrnThemeSheet { public static bool HighContrast, ReducedMotion = false; public static float MenuScale = 1f; }

	public sealed partial class DrnBarOptions { }
	public sealed class DrnWeaponBar : Panel { public bool Numbers, Indicator; }
	public sealed class DrnAmmo : Panel { }

	// The PanelComponent members the copied OnUpdate reads.
	public class HudComponent
	{
		public Panel Panel = new();
		public Scene Scene = new();
		protected virtual void OnUpdate() { }
	}
	public class DrnScoreboard { }
	public static class Inventory { public static bool IsOpen; }
	public class ContextMenuHost { }
	public static class SpawnMenuHost { public static bool IsOpen; public static object GetActiveMode() => null; }
	public static class CityOverlay { public static object ActiveOverlay( Scene scene ) => null; }

	public sealed partial class DrnPlayerHud : HudComponent
	{
		static partial void ApplyOptions( ref Economy pay );

		// Reading helpers for the checks. Each calls the copied or real member.
		internal void Frame() => OnUpdate();
		internal (string Wallet, string Bank, string Salary, bool HidePortrait) Read()
		{
			var pay = new Economy( 500, 75, 60, false, "role", 2500 );
			ApplyOptions( ref pay );
			return (pay.Balance, pay.Savings, pay.Rate, PortraitHidden());
		}
		internal string Card() => CardStyle( DrnTheme.Current );
	}

	// The HUD mount's bar, its owner and the session guard. UpdateBarDisplay and everything under it is the real file.
	internal sealed partial class DrnHudMount
	{
		// The real reader is in DrnHudMount.Weapons.cs, which is not compiled here.
		internal int DisplayedBar => displayedBar;
		internal Scene Scene;
		internal GameManager manager;
		internal Connection recipient;
		internal Guid recipientId;
		internal long account;
		internal Player pawn;
		internal DrnPlayerHud view = new();
		internal DrnWeaponBar bar;
		internal DrnAmmo ammo = new();
		internal BagStandin inventory = new();
		internal bool detached;
		internal static bool InSession( Scene scene, Connection local ) => scene != null && local != null;
		private bool Attached() => bar != null && !bar.IsDeleting;
		private void DetachBar() => detached = true;
		internal void Draw( Panel parent, bool managing = false ) => UpdateBarDisplay( parent, managing );

		internal sealed class BagStandin
		{
			public readonly List<Notice> PickupNotices = new();
			public sealed record Notice( float ExpiresAt );
		}
	}

	internal static class ViewValid { public static bool IsValid( this DrnScoreboard board ) => board != null; public static bool IsValid( this HudComponent view ) => view != null; public static bool IsValid( this DrnAmmo ammo ) => ammo != null; }
}

// The Settings screen's state around the copied members.
internal sealed partial class SettingsScreen
{
	internal DrnSettingsDraft draft;
	internal DrnHudChoices.Draft hudDraft;
	internal DrnSettingGroup group = DrnSettingGroup.Hud;
	internal string status, reported;
	private readonly PaletteStandin Colors = null;
	private readonly PageStandin page = null;
	private const string PaletteReview = "review";

	private bool Live() => true;
	private void Report( string title, DrnBadge.Tone tone, string text ) => reported = title;

	internal void Open() => BeginDrafts();
	internal static DrnSettingDefinition Row( string id ) => DrnSettingsCatalog.Find( id );
	internal string Shown( string id ) => Value( Row( id ) );
	internal void Choose( string id, string value ) => SetValue( Row( id ), value );
	internal bool Editable( string id ) => CanEdit( Row( id ) );
	internal void PressApply() => Apply();
	internal void PressDiscard() => Discard();
	internal void PressReset() => ResetGroup();

	private sealed class PaletteStandin
	{
		public bool HasChanges, HasPaletteConflict, CanApplyChanges;
		public bool ApplyChanges() => true;
		public void DiscardChanges() { }
		public void ResetHotbar() { }
	}
	private sealed class PageStandin { public void ScrollToTop() { } }
	private static class DrnBadge { public enum Tone { Neutral, Success, Warning, Danger } }
}
