// Stand-ins for the roster model, the roster's selection and Tab route, the kill feed and the bar preferences.
using Sandbox;
using Sandbox.Platform;
using Sandbox.UI;

namespace Sandbox
{
	[AttributeUsage( AttributeTargets.Method )]
	public sealed class ConCmdAttribute( string name ) : Attribute { public string Name = name; public string Help { get; set; } }

	public struct SteamId
	{
		public enum AccountTypes { Individual, GameServer }
		public long Value;
		public AccountTypes AccountType => Value > 0 ? AccountTypes.Individual : AccountTypes.GameServer;
	}

	public class Connection
	{
		public static readonly List<Connection> All = new();
		public static Connection Local;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
		public string DisplayName;
		public float Ping;
		public bool IsActive = true;
		public ProfileLink FriendInfo = new();
	}

	public static class Rounding { public static int CeilToInt( this float value ) => (int)Math.Ceiling( value ); }
	// Like the engine's IsValid, these accept null.
	public static class Validity
	{
		public static bool IsValid( this Texture value ) => value != null;
		public static bool IsValid( this Scene value ) => value != null;
		public static bool IsValid( this Sandbox.UI.Panel value ) => value is { IsDeleting: false };
		public static bool IsValid( this Sandbox.Npcs.BaseNpc value ) => value != null;
	}
	public static class VoiceChat { public static readonly HashSet<Guid> Muted = new(); public static bool IsMuted( Connection c ) => Muted.Contains( c.Id ); }
	public sealed class ProfileLink { public int Opened; public void OpenInOverlay() => Opened++; }
	public sealed class Overlays { public readonly List<SteamId> Cards = new(); public void ShowPlayerCard( SteamId id ) => Cards.Add( id ); }
	public static class Clipboard { public static string Text; public static void SetText( string value ) => Text = value; }
	public static class Notices { public static void AddNotice( string icon, string text, int seconds ) { } }
	public static class Game { public static Scene ActiveScene; public static Scene.Lang Language = new(); public static readonly Overlays Overlay = new(); }
	public static class GamePreferences { public static bool DrawHud = true, DrawKillFeed = true; }
	public enum HudElement { KillFeed, Scoreboard }
	public static class Hud { public static bool Shown = true; public static bool IsVisible( HudElement element ) => Shown; }
	public static class RealTime { public static double NowDouble; }
	public class Texture { public int Width = 1, Height = 1; }
	public static class DamageTags { public const string Fall = "fall", Crush = "crush", Headshot = "head", Explosion = "explosion"; }
	public enum FindMode { EverythingInSelfAndAncestors }
	public struct Rect { public float Width, Height; }

	public class GameObject
	{
		public sealed class Bag { public object Post; public T Get<T>( FindMode mode ) where T : class => Post as T; }
		public readonly Bag Components = new();
		public readonly HashSet<string> Set = new();
		public bool Has( string tag ) => Set.Contains( tag );
		public GameObject Tags => this;
	}

	public class Scene
	{
		public sealed class Lang { public string SelectedCode = "en"; }
		public bool IsDestroyed;
		public readonly List<object> Components = new();
		
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>();
	}
}

namespace Sandbox.Platform
{
	public readonly struct Friend( SteamId id ) { public bool IsFriend => id.Value == 1003; }
}

namespace Sandbox.Npcs
{
	public class BaseNpc { public string DisplayName; public GameObject GameObject = new(); }
}

namespace Sandbox.UI
{
	public enum PointerEvents { None }
	public enum DisplayMode { None, Flex }
	public static class Length { public static float Pixels( float value ) => value; }

	public class Panel
	{
		public sealed class Styles
		{
			public PointerEvents PointerEvents;
			public DisplayMode Display = DisplayMode.Flex;
			public float Top, Right, Width;
			public string Text = "";
			public void Set( string css ) => Text = css;
			public void SetBackgroundImage( Texture texture ) { }
		}
		public sealed class Sheets { public void Load( string path ) { } }
		public sealed class Layout { public Rect Rect, ClipRect; }
		public readonly Styles Style = new();
		public readonly Sheets StyleSheet = new();
		public readonly Layout Box = new();
		public readonly List<Panel> Children = new();
		public Panel Parent;
		public bool IsDeleting;
		public float ScaleFromScreen = 1;
		public string Css;
		public bool HasChildren => Children.Count > 0;
		public T AddChild<T>( string css = null ) where T : Panel, new()
		{
			var child = new T { Parent = this, Css = css };
			Children.Add( child );
			return child;
		}
		public void DeleteChildren( bool now ) => Children.Clear();
		public void Delete( bool now ) { IsDeleting = true; Parent?.Children.Remove( this ); }
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
	}

	public class Label : Panel { public bool Tokenize; public string Text; }
	public class TextEntry : Panel { }
}

namespace DarkRPNext
{
	public static class Permissions
	{
		public const string Admin = "admin";
		public static bool Has( Connection c, string permission ) => PlayerData.For( c )?.Permissions?.Contains( permission ) == true;
	}

	public class PlayerData
	{
		public static readonly Dictionary<Connection, PlayerData> Rows = new();
		public static PlayerData For( Connection c ) => c != null && Rows.TryGetValue( c, out var data ) ? data : null;
		public HashSet<string> Permissions;
		public int Kills, Deaths;
		public string PublicBusinessName, PublicBusinessRole, PublicJobLabel, PublicJobId;
	}

	public static class DrnActivities { public static bool AfkOn => false; public static bool IsAway( Guid id ) => false; }
}

namespace DarkRPNext.Client
{
	public static class DrnDevSession { public static bool Active; }

	public static class DrnTheme
	{
		public static int Revision;
		public static readonly Palette Current = new();
		public sealed class Palette { public string Success = "s", Warning = "w", Accent = "a", Raised = "r", Panel = "p", Text = "t"; }
	}

	public static class GameManager
	{
		public sealed record Party( string Name );
		public static Party LocalParty;
		public static readonly HashSet<long> Members = new();
		public static bool IsLocalPartyMember( long account ) => Members.Contains( account );
	}

	public sealed class DrnBusinessNpc : Sandbox.Npcs.BaseNpc { }
	public sealed class DrnNpcPost { }
	public static class DrnThemeSheet { public static float MenuScale = 1; }

	// The roster screen as the Tab route sees it.
	public sealed class DrnScoreboard
	{
		public bool IsOpen = true, Pinned, Typing;
		public Action CloseRequested;
		public Panel Field;
		public bool Owns( Panel focus ) => focus != null && ReferenceEquals( focus, Field );
		public void Present( bool pinned ) => Pinned = pinned;
		public void Dismiss() => IsOpen = false;
	}

	public static class ScreenValid { public static bool IsValid( this DrnScoreboard board ) => board != null; }
	public static class InputFocus { public static Panel Current, Next; }

	internal sealed partial class RouteProbe
	{
		[Flags] internal enum GameObjectFlags { NotSaved = 1, NotNetworked = 2 }
		internal sealed class ScreenPanel { public int ZIndex; public float Scale = 1; }
		internal sealed class GameObject( bool enabled, string name )
		{
			public bool Enabled => enabled;
			public string Name => name;
			public GameObjectFlags Flags;
			public T AddComponent<T>() where T : new() => new T();
		}
		internal sealed class Root
		{
			public readonly List<DrnScoreboard> Boards = new();
			public IEnumerable<T> GetAll<T>() => Boards.OfType<T>().ToList();
		}

		internal DrnScoreboard board;
		internal bool toggleRequested, announced, quietReset = false;
		internal bool Playing = true, Toggle;
		internal string Cover;
		internal float quiet;
		internal readonly Root Scene = new();
		internal int Mounts;
		internal bool Mounted => board != null && board.IsValid() && board.IsOpen;

		private void RetireStockScoreboard() { }
		private void HideHintUnderMenu() { }
		private void Announce() { }
		private bool Gameplay( Root scene ) => Playing;
		private bool TogglePressed() => Toggle;
		private string Blocker( Root scene ) => Cover;

		// One frame of Tab input.
		internal void Frame( bool pressed = false, bool held = false, bool toggle = false, bool escape = false, bool command = false )
		{
			Input.Now.Clear();
			Input.Held.Remove( "Score" );
			if ( pressed ) Input.Now.Add( "Score" );
			if ( pressed || held ) Input.Held.Add( "Score" );
			Toggle = toggle;
			Input.EscapePressed = escape;
			toggleRequested = command;
			var before = board;
			Update();
			if ( board != null && !ReferenceEquals( before, board ) ) { Mounts++; Scene.Boards.Add( board ); }
		}
	}

	// The roster's own selection and sorting members, compiled unchanged from DrnScoreboard.razor.cs.
	internal sealed partial class BoardProbe
	{
		internal DrnRosterModel.Scope scope;
		internal DrnRosterModel.SortKey sort = DrnRosterModel.SortKey.Job;
		internal bool descending;
		internal (Guid Id, long Account, Connection Player)? expanded;
		internal Connection viewer;
		internal bool open = true;
		internal readonly HashSet<string> collapsedJobs = new( StringComparer.OrdinalIgnoreCase );
		internal string Query { get; set; } = "";
		internal readonly Panel Panel = new();
		private void StateHasChanged() { }

		internal void Click( DrnRosterModel.Row row ) => Expand( row );
		internal Connection Target( DrnRosterModel.Row row ) => ActionTarget( row );
		internal void Header( DrnRosterModel.SortKey key ) => SortBy( key );
		internal void Card( DrnRosterModel.Row row ) => PlayerCard( row );
		internal void ReportRow( DrnRosterModel.Row row ) => Report( row );
		internal void Punish( DrnRosterModel.Row row, DrnSanctionKind kind ) => Sanction( row, kind );
		private void Close() => open = false;
	}

	public enum DrnSanctionKind { Warn, Mute, Kick, Ban }
	public static class DrnReportsPage { public static readonly List<long> Forms = new(); public static void OpenForm( long account, string name ) => Forms.Add( account ); }
	public static class DrnStaffSanctions
	{
		public static bool Allowed;
		public static readonly List<string> Opened = new();
		public static bool Can( DrnSanctionKind kind ) => Allowed;
		public static void Open( Panel panel, string target, string name, DrnSanctionKind kind, Action<bool, string> done ) => Opened.Add( target );
	}

	// The roster's voice sampler, compiled unchanged, over stand-in pawns.
	internal sealed partial class SpeakerProbe
	{
		internal sealed class Voice { public float LastPlayed = 10; public bool IsValid() => true; }
		internal sealed class Pawns { public readonly List<global::Player> All = new(); public IEnumerable<T> GetAll<T>() => All.OfType<T>(); }
		internal readonly Pawns Scene = new();
		internal void Sample() => SampleVoice();
		internal bool Heard( DrnRosterModel.Row row ) => Speaking( row );
	}

	public static class DrnBarOptionsValues { }
	public static class DrnBarOptions
	{
		public sealed record Values( string Mode, bool Numbers, bool Indicator, int Percent );
		public sealed record Snapshot( object Identity, long Revision, Values Saved );
	}
	public sealed class DrnWeaponBar { public bool Numbers, Indicator; }
}
