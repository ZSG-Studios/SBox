using Sandbox.UI;

internal sealed class HudLayer { internal HudCanvas Canvas = null; internal Scene Scene = Game.ActiveScene; }
internal sealed class HudCanvas : Panel
{
	internal HudLayer Layer = new();
	internal InventorySection InventoryLane { get; set; }
	internal T Section<T>( bool create ) where T : class => InventoryLane as T;
}
internal sealed class InventorySection { internal float MenuRight { get; set; } internal float MenuBottom { get; set; } }
internal static class GamePreferences { internal static bool DrawHud { get; set; } = true; }

internal static class Inventory { internal static bool IsOpen { get; set; } }
internal enum HudElement { InteractionHints, Notices, KillFeed, Pickups, Scoreboard }
internal static class Screen
{
	internal static int Width { get; set; } = 1280;
	internal static int Height { get; set; } = 720;
}
internal sealed class Notices
{
	internal static Notices Current { get; set; }
	internal static float Height { get; set; }
	internal static NoticePanel AddNotice( string icon, string text, float duration )
	{
		if ( Current == null ) return null;
		var panel = new NoticePanel( icon, Color.White, text, duration );
		Current.Panel.AddChild( panel );
		return panel;
	}
	internal bool Active { get; set; } = true;
	internal Panel Panel { get; } = new();
}
namespace Sandbox
{
	internal sealed class Feed
	{
		internal bool Active { get; set; } = true;
		internal Panel Panel { get; } = new();
	}
}
namespace Sandbox.UI
{
	public partial class Panel { public bool IsRich { get; set; } }
	internal sealed class PanelBuilder( Panel owner )
	{
		internal Panel Panel( string css )
		{
			var child = owner.AddChild<Panel>();
			child.AddClass( css );
			return child;
		}
	}
	public readonly record struct RealTimeUntil( double Deadline )
	{
		public double Relative => Deadline - RealTime.NowDouble;
		public static implicit operator RealTimeUntil( float seconds ) => new( RealTime.NowDouble + seconds );
		public static implicit operator float( RealTimeUntil timer ) => (float)timer.Relative;
	}
	internal static class MathX
	{
		internal static float Clamp( float value, float min, float max ) => Math.Clamp( value, min, max );
	}
}

internal static class Hud
{
	internal static float Scale => Screen.Height / 1080.0f;
	internal static float Margin => Screen.Width * 2f / 100f;
	internal static Length MarginLength => Length.Pixels( Margin );
	internal static bool ShowScoreboard { get; set; } = true;
	internal static bool ShowNotices { get; set; } = true;
	internal static bool ShowFeed { get; set; } = true;
	internal static bool InteractionHints { get; set; } = true;
	internal static bool IsVisible( HudElement element ) => element switch
	{
		HudElement.InteractionHints => InteractionHints,
		HudElement.Notices => ShowNotices,
		HudElement.KillFeed => ShowFeed,
		HudElement.Pickups => true,
		HudElement.Scoreboard => ShowScoreboard,
		_ => false
	};
}

public sealed partial class Player
{
	internal static Player Local;
	internal static Player FindLocalPlayer() => Local;
	internal bool IsLocalPlayer => Owner == Connection.Local;
	internal int Health { get; set; } = 100;
	internal Vector3 WorldPosition { get; set; }
}

public abstract class GameObjectSystem<T>( Scene scene ) : GameObjectSystem( scene )
{
	protected enum Stage { StartUpdate, FinishUpdate }
	private Action startUpdate, finishUpdate;
	protected void Listen( Stage stage, int priority, Action callback, string name )
	{
		if ( stage == Stage.StartUpdate ) startUpdate = callback;
		if ( stage == Stage.FinishUpdate ) finishUpdate = callback;
	}
	internal void StepHints() => startUpdate();
	internal void StepFinishUpdate() => finishUpdate();
}

namespace Sandbox.UI
{
	internal sealed class TitleAttribute : Attribute { public TitleAttribute( string title ) { } }
	internal enum ConVarFlags { Saved }
	internal sealed class ConVarAttribute : Attribute
	{
		public ConVarAttribute( string name, ConVarFlags flags ) { }
		public string Help { get; set; }
	}
	internal readonly record struct Length( float Value )
	{
		internal static Length Pixels( float value ) => new( value );
		internal static Length Percent( float value ) => new( value );
	}
	public partial class Panel
	{
		internal Length? Width;
		internal Length? MaxHeight { get; set; }
		internal Length Right { get; set; }
		public string Classes { get; set; }
		public virtual void Tick() { }
		internal PanelBuilder Add => new( this );
		internal void AddChild( Panel child ) { child.Parent = this; Descendants = [.. Descendants, child]; }
		internal void RemoveClass( string name ) { if ( RowClass == name ) RowClass = ""; SetClass( name, false ); }
		internal void Delete() => Delete( true );
		internal bool HasChildren => Children.Any();
		internal float ScaleFromScreen { get; set; } = 1f;
		internal float Opacity { get; set; } = 1f;
		internal Length Top { get; set; }
		public void Delete( bool immediate )
		{
			if ( IsDeleting ) return;
			IsDeleting = true;
			OnDeleted();
			Descendants = [];
			if ( Parent != null ) Parent.Descendants = Parent.Descendants.Where( p => p != this ).ToArray();
		}
	}
}

namespace DarkRPNext.Client
{
	public partial class DrnMenuShell
	{
		// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): SwitchDistance drove the old Courier
		// topic distance button (ToggleCourierDistance) and pinned its legend (ShowCourierLegend). The distance always shows now.
	}
}

public partial class Scene
{
	internal HudLayer ShortcutLayer = null;
	internal Sandbox.Feed ActivityFeed { get; set; }
	internal T Get<T>() where T : class => SpawnHost as T ?? ShortcutLayer as T ?? ActivityFeed as T;
}

namespace DarkRPNext.Client
{
	internal sealed partial class DrnMenuKeys
	{
		// Read by DrnMenuKeys.Inventory.cs, which this suite does not compile.
		internal bool PointerHeld => waitForUiPointerRelease;
		private enum Stage { StartUpdate }
		private Action update;
		private void Listen( Stage stage, int priority, Action callback, string name ) => update += callback;

		internal static void CheckShortcut( Action<bool,string> check )
		{
			var scene = Game.ActiveScene;
			var local = Connection.Local;
			var before = GameManager.Requests.Count;
			var system = new DrnMenuKeys( scene );
			check( system.update?.GetInvocationList().Length == 1, "one global guide listener" );
			// 96e9ccc: PressableHud is upstream again and unmounted; DrnUsePrompt is the Use prompt (CityHelpRetirement.md).
			var usePrompt = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnUsePrompt.razor" ) );
			check( usePrompt.Contains( "Hud.IsVisible( HudElement.InteractionHints ) && !OtherUiOwnsHint( scene )" ) && !usePrompt.Contains( "@onclick" )
				&& !System.Text.RegularExpressions.Regex.IsMatch( usePrompt, @"\b(?:Input|InputFocus|Mouse)\.\w+\s*(?:[+|&?]?=(?!=)|\.(?:Clear|Focus)\()|\bInput\.(?:Suppress|Clear|SetButton)\(" ),
				"the Use prompt only reads input and yields to other UI" );
			// HUD b37ed92: only a visible service Use prompt (class "near") hides the Use prompt; the far "City guide · N m"
			// pointer showed almost everywhere and hid it across the city.
			var competing = System.Text.RegularExpressions.Regex.Match( usePrompt, @"(?s)private bool CompetingServicePrompt\(\)\s*\{.*?\n\t\}" ).Value;
			check( competing.Contains( "child.IsVisible && child.HasClass( \"drn-downtown-service\" ) && child.HasClass( \"near\" )" )
				&& !System.Text.RegularExpressions.Regex.IsMatch( competing, @"\|\|\s*child\.HasClass" ),
				"the Use prompt yields only to a visible near service prompt, not to the far guide pointer" );
			var hintInputs = (Input.ControllerAction, Input.EscapePressed, Input.Suppressed, SpawnMenuHost.IsOpen, Inventory.IsOpen, Input.Keyboard.Keys);
			try
			{
				Input.Suppressed = Input.EscapePressed = SpawnMenuHost.IsOpen = Inventory.IsOpen = false;
				Input.Keyboard.Keys = [];
				foreach ( var heldMenu in new[] { "Chat", "Score", "ToolMenu", "SpawnMenu", "InspectMenu" } )
				{
					Input.ControllerAction = heldMenu;
					check( system.OtherUiOwnsHint() && Input.ControllerAction == heldMenu && !Input.Suppressed,
						"Use yields without consuming " + heldMenu );
				}
				Input.ControllerAction = null;
				Input.Keyboard.Keys = ["P"];
				system.OtherUiOwnsHint(); // DrnUsePrompt yields once the reader opens, not on the key itself.
				check( Input.Keyboard.Pressed( "P" ), "Use leaves the reader shortcut intact" );
				Input.Keyboard.Keys = [];
				Inventory.IsOpen = true;
				check( system.OtherUiOwnsHint(), "inventory covers Use" );
				Inventory.IsOpen = false;
				SpawnMenuHost.IsOpen = true;
				check( system.OtherUiOwnsHint(), "an open spawn menu covers Use after key release" );
				SpawnMenuHost.IsOpen = false;
				Input.EscapePressed = true;
				check( system.OtherUiOwnsHint() && Input.EscapePressed, "Use preserves Escape" );
				Input.EscapePressed = false;
				Input.Suppressed = true;
				check( system.OtherUiOwnsHint() && Input.Suppressed, "Use preserves suppression" );
			}
			finally { (Input.ControllerAction, Input.EscapePressed, Input.Suppressed, SpawnMenuHost.IsOpen, Inventory.IsOpen, Input.Keyboard.Keys) = hintInputs; }
			// Simulate an edge delivered to gameplay. Native key routing is a separate acceptance check.
			void Frame( params string[] keys )
			{
				Application.FrameCount++;
				Input.Suppressed = false;
				Input.Keyboard.Keys = keys;
				system.update();
			}
			void Blocked( string reason )
			{
				foreach ( var blockedKey in new[] { "M", "F4" } )
				{
					Frame( blockedKey );
					check( scene.Guide == null && !Input.Suppressed, blockedKey + " blocked by " + reason );
				}
				Frame();
			}
			Frame();
			Input.Keyboard.BoundKey = "M";
			// A real action on M, and a second for DrnControls to reread the game's bindings.
			Input.Keyboard.Bindings = ["existing action"];
			RealTime.NowDouble += 1;
			Frame( "M" );
			check( scene.Guide == null && !Input.Suppressed, "a game action on M keeps the menu key off" );
			Input.Keyboard.BoundKey = null;
			Input.Keyboard.Bindings = [];
			RealTime.NowDouble += 1;
			Frame();
			Networking.IsActive = false;
			Blocked( "offline local still in roster" );
			Networking.IsActive = true;
			local.IsActive = false;
			Blocked( "inactive recipient" );
			local.IsActive = true;
			Networking.IsHost = true;
			Blocked( "host" );
			Networking.IsHost = false;
			Connection.All = [new Connection( local.SteamId.Value ) { Id = local.Id }];
			Blocked( "same-ID roster replacement" );
			Connection.All = [local];
			var priorRoster = scene.RosterSystem;
			var roster = new RosterShortcut( scene ) { Mounted = true };
			try
			{
				scene.RosterSystem = roster;
				Frame( "O", "M" );
				check( scene.Guide == null && !Input.Suppressed,
					"M yields when the roster has already mounted in the same frame before taking focus" );
				Frame();
				DrnMenu.Toggle(); // Model the rp_help call used by a console bind, without asserting physical F4 routing.
				check( scene.Guide == null && !Input.Suppressed, "rp_help also yields to the mounted roster" );

				roster.Mounted = false;
				Frame( "M" );
				check( scene.Guide?.AtMenu == true && Input.Suppressed, "a fresh M press opens Home after the roster releases input" );
				DrnMenu.Toggle();
				Frame();
				DrnMenu.Toggle();
				check( scene.Guide?.AtMenu == true, "rp_help also opens Home after the roster unmounts" );
			}
			finally
			{
				if ( scene.Guide != null ) DrnMenu.Toggle();
				scene.RosterSystem = priorRoster;
			}
			Frame();
			Game.IsMainMenuVisible = true;
			Blocked( "main menu" );
			Game.IsMainMenuVisible = false;
			Application.IsFocused = false;
			Blocked( "unfocused application" );
			Application.IsFocused = true;
			Input.ControllerAction = "Chat";
			Blocked( "chat opening" );
			Input.ControllerAction = null;
			Input.Keyboard.Bindings = ["another action"];
			Blocked( "existing action binding" );
			Input.Keyboard.Bindings = [];
			Input.Keyboard.Held = ["ALT"];
			Blocked( "Alt modifier" );
			Input.Keyboard.Held = [];
			var draft = new TextEntry { Text = "private draft" };
			InputFocus.Current = new Button();
			Blocked( "external focus" );
			InputFocus.Current = draft;
			Blocked( "typing" );
			InputFocus.Current = null;
			InputFocus.Next = draft;
			Blocked( "queued editor" );
			check( system.OtherUiOwnsHint(), "pending typing also covers the passive Use hint" );
			check( InputFocus.Next == draft && draft.Text == "private draft", "F4 leaves pending input untouched" );
			InputFocus.Next = null;
			OtherOverlay.Toggle(); // 284e293: a plain overlay stands in for the retired CityNotices
			var notices = scene.Other;
			Mouse.Active = true;
			Blocked( "another city overlay" );
			check( system.OtherUiOwnsHint(), "the active city overlay covers Use" );
			check( notices != null && scene.Other == notices, "F4 preserves the active overlay" );
			OtherOverlay.Toggle();
			Mouse.Active = false;
			Frame( "M", "P" );
			check( scene.Guide == null && !Input.Suppressed, "private reply input wins over the menu key" );
			Frame();
			var privateReader = PrivateReplies.Deliver( null, GameManager.Current, local.Id, "private shortcut check", false );
			Frame();
			check( !system.OtherUiOwnsHint(), "a waiting reply leaves Use available" );
			privateReader.ForceDestroy();
			Frame();

			// No default shortcut depends on an F-key: F4 opens the menu only after `bind f4 rp_help`.
			Frame( "F4" );
			check( scene.Guide == null && !Input.Suppressed, "F4 alone doesn't open home or consume the key" );
			Frame();
			foreach ( var key in new[] { "M" } )
			{
				Frame( key );
				var opened = scene.Guide;
				check( opened?.AtMenu == true && Input.Suppressed, key + " opens home" );
				Input.Suppressed = false;
				((Component.ISceneStage)opened).Start();
				check( scene.Guide == opened, "opening edge cannot also dismiss " + key );
				Input.ControllerAction = "Chat";
				try
				{
					Frame( key );
					((Component.ISceneStage)opened).Start();
					check( scene.Guide == opened && !Input.Suppressed, "opening Chat wins before its text field appears " + key );
				}
				finally { Input.ControllerAction = null; }
				Input.Keyboard.Held = [key];
				Frame();
				((Component.ISceneStage)opened).Start();
				check( scene.Guide == opened, "held key does not repeat " + key );
				Input.Keyboard.Held = [];
				draft.Parent = opened.Panel;
				InputFocus.Current = draft;
				Frame( key );
				((Component.ISceneStage)opened).Start();
				check( scene.Guide == opened && InputFocus.Current == draft && draft.Text == "private draft",
					"guide typing blocks keyboard dismissal " + key );
				InputFocus.Current = null;
				Frame( key );
				((Component.ISceneStage)opened).Start();
				check( scene.Guide == null && Input.Suppressed, "fresh press dismisses " + key );
				Input.Suppressed = false;
				system.update();
				check( scene.Guide == null, "dismissal edge cannot reopen globally " + key );
				Frame();
				check( !Input.Suppressed && opened.Panel.Style.Display == DisplayMode.None,
					"the closed menu leaves the next gameplay frame unclaimed " + key );
			}

			Frame( "M" );
			var departingMenu = scene.Guide;
			check( departingMenu?.AtMenu == true, "the original connection opens the menu before turnover" );
			new Button { Parent = departingMenu.Panel }.Focus();
			InputFocus.Next = new Button { Parent = departingMenu.Panel };
			var originalRoster = Connection.All;
			var replacementOwner = new Connection( local.SteamId.Value ) { Id = local.Id };
			try
			{
				Connection.Local = replacementOwner;
				Connection.All = [replacementOwner];
				Frame();
				((Component.ISceneStage)departingMenu).Start();
				check( scene.Guide == null && departingMenu.Panel.Style.Display == DisplayMode.None
					&& InputFocus.Current == null && InputFocus.Next == null && !Input.Suppressed,
					"same-account, same-ID connection replacement retires the open menu and releases its input without another key" );

				Frame( "M" );
				check( scene.Guide?.AtMenu == true && !ReferenceEquals( scene.Guide, departingMenu ) && Input.Suppressed,
					"the replacement connection can open its own menu" );
				DrnMenuShell.Toggle();
			}
			finally
			{
				Connection.Local = local;
				Connection.All = originalRoster;
			}
			Frame();
			Frame( "M" );
			var closing = scene.Guide;
			check( closing?.AtMenu == true && Input.Suppressed, "M opens home" );
			Frame();
			var menuFocus = new Button { Parent = closing.Panel };
			menuFocus.Focus();
			InputFocus.Next = new Button { Parent = closing.Panel };
			DrnMenuShell.Toggle();
			check( closing.Panel.Style.Display == DisplayMode.None && InputFocus.Current == null && InputFocus.Next == null,
				"close hides the menu immediately and releases both owned focus targets" );
			Frame();
			Frame( "M" );
			check( scene.Guide?.AtMenu == true && Input.Suppressed, "M opens home again" );
			Frame();
			DrnMenuShell.CheckHomeRoutes( check );
			Frame();

			DrnMenuShell.Toggle();
			check( scene.Guide != null && typeof( DrnMenuShell ).GetMethod( nameof( DrnMenuShell.Toggle ) ).CustomAttributes
				.Any( a => a.AttributeType == typeof( ConCmdAttribute ) && (string)a.ConstructorArguments[0].Value == "rp_help" ),
				"rp_help remains registered and opens the same guide" );
			new Button { Parent = scene.Guide.Panel }.Focus();
			var queuedChat = new TextEntry { Text = "private draft" };
			InputFocus.Next = queuedChat;
			DrnMenuShell.Toggle();
			check( InputFocus.Next == queuedChat && queuedChat.Text == "private draft", "closing the guide preserves queued text input" );
			InputFocus.Clear();
			Frame();
			DrnControls.Overrides[DrnControl.CityAlternate] = new DrnChord( "K", false );
			Frame( "M", "K" );
			DrnControls.Overrides.Clear();
			var both = scene.Guide;
			check( both?.AtMenu == true, "simultaneous menu keys (M and a second key) open one home" );
			Input.Suppressed = false;
			((Component.ISceneStage)both).Start();
			check( scene.Guide == both, "simultaneous keys cannot dismiss twice" );
			DrnMenuShell.Toggle();
			Frame();
			DrnMenuShell.CheckIdleRoutes( check );
			check( scene.Guide == null && GameManager.Requests.Count == before, "guide shortcuts stay local" );
		}
	}
}
internal static class Mouse { internal static bool Active { get; set; } }
namespace Sandbox.UI
{
	public enum PointerEvents { None, All }
	public partial class Panel { public PointerEvents PointerEvents { get; set; } }
}

namespace DarkRPNext.Client
{
	public partial class DrnMenuShell
	{
		internal bool AtMenu => atHome;
		internal string ShellPageForChecks => ShellPage;
		// Topic checks start in the old topic browser. Home no longer opens it (a80a20d: All topics became Help);
		// it is still reached by bookmarks and older callers, and only for topics that are not rail destinations.
		internal static void ToggleTopics()
		{
			Toggle();
			if ( Game.ActiveScene?.Guide is { atHome: true } home ) home.OpenTopicBrowser();
		}

		internal void OpenTopicBrowser()
		{
			if ( !atHome || !CanNavigate( visit ) ) return;
			RetireColors();
			shell = null;
			atHome = false;
			Show( Courier );
		}

		// The shell's Payments placeholder: open the menu, go to Payments, run its "Send a payment" action.
		internal static void OpenPaymentFallback()
		{
			Toggle();
			if ( Game.ActiveScene?.Guide is not { atHome: true } home ) return;
			home.Navigate( home.visit, "payments" );
			home.ShellFallback( home.visit, "payments" ).Actions.Single().Run();
		}

		internal static void CheckIdleRoutes( Action<bool,string> check )
		{
			var scene = Game.ActiveScene;
			var routes = new Func<bool>[] { TryOpenShop }; // R-11 step 3: TryOpenHome and TryOpenJobs are deleted; TryOpenGarage after step 7 (no game caller)
			var before = GameManager.Requests.Count;
			for ( int i = 0; i < routes.Length; ++i )
			{
				var open = routes[i];
				InputFocus.Current = new TextEntry();
				check( !open() && ActiveOverlay( scene ) == null, "typing prevents idle route " + i );
				InputFocus.Current = null;
				Networking.IsActive = false;
				check( !open() && ActiveOverlay( scene ) == null, "offline prevents idle route " + i );
				Networking.IsActive = true;
				check( open(), "explicit idle route " + i );
				var panel = ActiveOverlay( scene );
				// R-11 (Client UI): TryOpenShop opens the M menu on the rail's Shop page, like TryOpenGarage; the Shop topic view is gone.
				check( panel is DrnMenuShell { atHome: true } rail && RailAfterRoute( rail ) == "shop",
					"idle route reaches its own destination " + i );
				check( routes.All( other => !other() ) && ActiveOverlay( scene ) == panel, "idle route never replaces another screen" );
				Input.EscapePressed = true;
				Input.Suppressed = false;
				((Component.ISceneStage)panel).Start();
				check( !Input.EscapePressed && ActiveOverlay( scene ) == null && GameManager.Requests.Count == before,
					"explicit idle route exits without server commands " + i );
				Input.Suppressed = false;
			}
		}
		// f6ebcb4: Jobs and Garage open the M menu on their rail page (TryOpenPage); the next update routes it.
		internal static string RailAfterRoute( DrnMenuShell menu )
		{
			menu.RouteRailTopic();
			return menu.ShellPage;
		}
		private Action Tile( int index )
		{
			var source = visit;
			var code = Game.Language?.SelectedCode;
			homeTiles[index] = new Button { Parent = Panel };
			return () => HomeAction( source, index, code );
		}

		internal static void CheckHomeRoutes( Action<bool,string> check )
		{
			var scene = Game.ActiveScene;
			var previous = Player.Local;
			var language = Game.Language;
			var priorData = PlayerData.RosterEntry;
			var data = PlayerData.RosterEntry = new PlayerData { GameObject = new( true, "Data" ) };
			data.Network.Owner = Connection.Local;
			Player.Local = new() { Owner = Connection.Local, PlayerData = data, GameObject = new( true, "Pawn" ) };
			var orders = (GameManager.Requests.Count, GameManager.Quotes.Count, GameManager.PaymentReviews.Count);
			try
			{
				var menu = scene.Guide;
				foreach ( var code in new[] { "en", "fr" } )
				{
					var localizedHome = LocaleChecks.Read( code );
					Game.Language = new( localizedHome ) { SelectedCode = code };
					var labels = Enumerable.Range( 0, 10 ).Select( menu.HomeLabel ).ToArray();
					check( labels.Distinct().Count() == 10 && labels.All( label =>
						!string.IsNullOrWhiteSpace( label ) && !label.Contains( "drn." ) ),
						"all home destinations have distinct readable labels " + code );
					const string allKey = "drn.cityguide.home.all";
					var longTitle = string.Join( " · ", Enumerable.Repeat( localizedHome[allKey], 6 ) );
					localizedHome[allKey] = longTitle;
					var allTopics = menu.Tile( 9 );
					var lastTile = (Button)menu.homeTiles[9];
					lastTile.Click = allTopics;
					lastTile.Focus();
					InputFocus.Next = new TextEntry();
					lastTile.Press( "Enter" );
					check( menu.atHome && menu.HomeLabel( 9 ) == longTitle && InputFocus.Next is TextEntry,
						"localized long title stays intact and queued typing takes precedence " + code );
					InputFocus.Clear();
					localizedHome[allKey] = labels[9];
				}
				var oldHealth = Player.Local.Health;
				var roster = Connection.All;
				try
				{
					Connection.All = [Connection.Local, new( 9012 ), new( 9013 ) { IsHost = true }, new( 9014 ) { IsActive = false }];
					var stats = menu.HomeStats();
					check( stats.Name == Connection.Local.DisplayName && stats.Health == Player.Local.Health && stats.Online == 2,
						"dashboard counts only active players and uses the local pawn" );
					Player.Local.Health = 63;
					check( menu.HomeStats().Health == 63 && orders == (GameManager.Requests.Count, GameManager.Quotes.Count,
						GameManager.PaymentReviews.Count), "health refresh is local and requests nothing" );
				}
				finally { Connection.All = roster; Player.Local.Health = oldHealth; }
				var pawn = Player.Local;
				Player.Local = null;
				check( menu.HomeStats().Health == null, "an absent pawn cannot display the last health value" );
				// Character's appearance action cannot replace Home during a pawn gap or after owner turnover.
				var homeVisit = menu.visit;
				var characterRequests = GameManager.Requests.Count;
				menu.ShellPersonal( homeVisit, false );
				check( ActiveOverlay( scene ) == menu && scene.Guide == menu && menu.visit == homeVisit &&
					menu.atHome && menu.ShellPage == null && GameManager.Requests.Count == characterRequests,
					"missing pawn keeps the active Home visit and sends no Character request" );
				Player.Local = pawn;
				data.Network.Owner = new Connection( Connection.Local.SteamId.Value ) { Id = Connection.Local.Id };
				menu.ShellPersonal( homeVisit, false );
				check( ActiveOverlay( scene ) == menu && scene.Guide == menu && menu.visit == homeVisit &&
					menu.atHome && menu.ShellPage == null && GameManager.Requests.Count == characterRequests,
					"replacement owner keeps the active Home visit and sends no Character request" );
				data.Network.Owner = Connection.Local;
				string[] destinations = ["jobs", "inventory", "shop", "property", "garage", "character", "city", "reports", "payments", "help"];
				for ( var index = 0; index < 10; index++ )
				{
					var home = scene.Guide;
					var tileVisit = home.visit;
					var redraws = home.Redraws;
					var open = home.Tile( index );
					var name = home.HomeLabel( index );
					InputFocus.Next = new TextEntry();
					open();
					check( ActiveOverlay( scene ) == home && home.visit == tileVisit && home.atHome && home.ShellPage == null && home.Redraws == redraws,
						"queued typing blocks tile " + name );
					InputFocus.Next = null;
					if ( index == 9 )
					{
						var allButton = (Button)home.homeTiles[index];
						allButton.Click = open;
						allButton.Focus();
						allButton.Press( "Enter" );
						InputFocus.Clear();
					}
					else open();
					var shellId = destinations[index];
					check( ActiveOverlay( scene ) == home && scene.Guide == home && home.visit == tileVisit &&
						home.atHome && home.ShellPage == shellId && home.ShellActive( shellId ) && home.homeTrail == null && home.Redraws > redraws,
						"city menu opens and highlights " + name + " in the same visit without an old Home highlight" );
					check( GameManager.Requests.Count == orders.Item1, "opening a shell page sends nothing " + name );
					redraws = home.Redraws;
					home.Navigate( tileVisit, "home" );
					check( ActiveOverlay( scene ) == home && scene.Guide == home && home.visit == tileVisit &&
						home.atHome && home.ShellPage == null && !home.ShellActive( shellId ) && home.homeTrail == null && home.Redraws > redraws,
						"Home clears and redraws the shell selection for " + name );
					Input.Suppressed = false;
				}
				{
					// Requests from a mounted page are gated on it still being this visit's open destination.
					var home = scene.Guide;
					home.Navigate( home.visit, "shop" );
					var gate = home.ShellGate( home.visit, "shop" );
					check( home.ShellGate( home.visit, "shop" ) == gate, "the page gate is reused while its page stays open" );
					check( !home.ShellGate( home.visit, "jobs" )(), "the gate refuses a page that is not open" );
					gate = home.ShellGate( home.visit, "shop" );
					home.Navigate( home.visit, "nowhere" );
					check( home.ShellPage == "shop", "an unknown rail id is ignored" );
					InputFocus.Next = new TextEntry();
					home.Navigate( home.visit, "jobs" );
					InputFocus.Clear();
					check( home.ShellPage == "shop", "queued typing blocks shell navigation" );
					home.Navigate( new TopicVisit(), "jobs" );
					check( home.ShellPage == "shop", "a stale visit cannot navigate" );
					home.Navigate( home.visit, "home" );
					check( home.ShellPage == null && !gate(), "Home retires the open page's gate" );
				}
				var final = scene.Guide;
				var retiredVisit = final.visit;
				var delayedReports = final.Tile( 7 );
				final.CloseButton = new Button { Parent = final.Panel };
				final.HeaderClick( final.visit, final.CloseButton, final.Dismiss );
				check( ActiveOverlay( scene ) == null && orders == (GameManager.Requests.Count, GameManager.Quotes.Count,
					GameManager.PaymentReviews.Count), "home navigation and Close send no roleplay command or payment" );
				Input.Suppressed = false;
				Toggle();
				var reopened = scene.Guide;
				delayedReports();
				check( reopened is { atHome: true } && reopened.visit != retiredVisit &&
					ActiveOverlay( scene ) == reopened && reopened.ShellPage == null && GameManager.Requests.Count == orders.Item1,
					"a delayed Reports tile cannot navigate a newly opened Home visit" );
				reopened?.Dismiss();
			}
			finally
			{
				Game.Language = language;
				Player.Local = previous;
				PlayerData.RosterEntry = priorData;
			}
		}
	}

}
