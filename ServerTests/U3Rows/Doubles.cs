global using Tab = Sandbox.TabPanel.Tab;
// Stand-ins for the engine and the game types the copied menu code names. They hold state and record calls; no rules.
global using Sandbox;
global using DarkRPNext.Client;

namespace Sandbox.UI
{
	public enum DisplayMode { Flex, None }
	public class PanelStyle { public DisplayMode? Display; public float? ColumnGap; }
	public class Panel
	{
		public PanelStyle Style = new();
		public HashSet<string> Classes = new();
		public int ChildrenCount;
		public int SiblingIndex;
		public object UserData;
		public void SetClass( string name, bool on ) { if ( on ) Classes.Add( name ); else Classes.Remove( name ); }
		public bool HasClass( string name ) => Classes.Contains( name );
	}
	public class PanelEvent { public Panel Target; }
	public class TextEntry : Panel { }
	public static class InputFocus { public static void Clear() { } }
	public static class Popup { public static void CloseAll() { } }
}

namespace Sandbox
{
	using Sandbox.UI;

	public class TypeDescription
	{
		public Type TargetType;
		public bool IsAbstract => TargetType.IsAbstract;
		public int Order;
		public string Title => TargetType.Name;
		public string Group => "group";
		public string Icon => "";
		public string Name => TargetType.Name;
		public string FullName => TargetType.FullName;
		public T Create<T>() => (T)Activator.CreateInstance( TargetType );
	}
	public class TypeLibrary
	{
		public List<TypeDescription> Types = new();
		public IEnumerable<TypeDescription> GetTypes<T>() => Types.Where( t => typeof( T ).IsAssignableFrom( t.TargetType ) );
	}
	public static class Game
	{
		public static TypeLibrary TypeLibrary = new();
	}
	public static class Log { public static void Warning( Exception e, string message ) { } }
	public static class LocalizedText { public static string Resolve( string text ) => text; }
	public static class Extensions { public static bool IsValid( this object o ) => o is not null; }

	public class TabPanel : Panel
	{
		public class Tab : Panel { public string Text, Tooltip; }
		public class Bar : Panel { public bool AutoHideText; public List<Tab> Held = new(); public List<Tab> Tabs => Held.ToList(); public List<Panel> Children = new(); public Tab SelectedTab; public void RemoveTab( Tab tab ) => Held.Remove( tab ); public void SelectTab( Tab tab ) => SelectedTab = tab; public void SetChildIndex( Panel child, int index ) { } }
		public Bar TabBar = new();
		public Panel Body = new();
		public List<object> Added = new();
		public Tab AddTab( string title, Panel page, string icon ) { Added.Add( page ); var tab = new Tab(); TabBar.Held.Add( tab ); return tab; }
	}
	public interface ISpawnMenuTab { }
	public class BaseSpawnMenu : Panel { public TabPanel.Tab MenuTab; }
	public class PropsPage : BaseSpawnMenu, ISpawnMenuTab { }
	public class ToolsTab : Panel, ISpawnMenuTab { }
	public class UtilityTab : Panel, ISpawnMenuTab { }
	public class DupesPage : BaseSpawnMenu, ISpawnMenuTab { }
	public class EntityPage : BaseSpawnMenu, ISpawnMenuTab { }
	public class NpcsPage : BaseSpawnMenu, ISpawnMenuTab { }
	public class SavesPage : BaseSpawnMenu, ISpawnMenuTab { }
	public class WeaponsPage : BaseSpawnMenu, ISpawnMenuTab { }
	public class SpawnlistsPage : BaseSpawnMenu, ISpawnMenuTab { }

	public class UtilityPage
	{
		public virtual bool IsPageVisible() => true;
		public void Delete() { }
	}
	public class CleanupPage : UtilityPage { }
	public class UndoHistoryPage : UtilityPage { }
	public class UsersPage : UtilityPage { }
	public class ServerSettingsPage : UtilityPage { public string Group; }
	// An admin who may edit: the rule, not the permission, is what keeps these out of Q.
	public static class ServerSettings
	{
		public static bool CanEdit = true;
		public static readonly string[] Groups = ["Game"];
		public static string GroupTitle( string group ) => group;
	}
	public class AiSettingsPage : UtilityPage { }
	public class LimitsPage : UtilityPage { }
	public class PhysgunSettingsPage : UtilityPage { }
	public class HudSettingsPage : UtilityPage { }
	public class UtilitiesPage : UtilityPage { }
	public static class Input
	{
		public static HashSet<string> Held = new(), Edges = new();
		public static bool Pressed( string action ) => Edges.Contains( action );
		public static bool Down( string action ) => Held.Contains( action );
		public static void ReleaseAction( string action ) { }
	}
	public static class GamePreferences { public static bool ToggleMenus; }
	public class ContextMenuHost : Panel { }
	public class SpawnMenu : Panel { }
	public class PanelSwitcher { public Panel ActivePanel; }
	public class Toolgun { }
	public static class InspectCursor { public static object ActiveWeapon; }
	public class Hint { public void Cancel( string name ) { } }
	public static class Hints { public static Hint Current = new(); }
	public class ToolsMenuStub { public bool Pinned; public void SetPinned( bool pinned ) => Pinned = pinned; }
	namespace Services { public static class Stats { public static void Increment( string name, int by ) { } } }

	internal partial class MenuHost
	{
		bool stickOpen, lastState;
		string toggledKey;
		string _lastMode = "SpawnMenu";
		public static bool IsOpen { get; private set; }
		bool InspectingSelection { get; set; }
		public Panel Panel = new();
		public ToolsMenuStub ToolsMenu = new();
		PanelSwitcher PanelSwitcher = new();
		public string Mode = "";
		void SwitchMode( string name, bool animate ) => Mode = name;
		bool IsHeldOpenByPopup() => false;
		bool IsHeldOpenByKeeper() => false;
		void SetClass( string name, bool on ) => Panel.SetClass( name, on );

		/// <summary>One frame: what is held now, and what went down this frame.</summary>
		public bool Frame( string held = null, string pressed = null )
		{
			Input.Held = held is null ? new() : new() { held };
			Input.Edges = pressed is null ? new() : new() { pressed };
			if ( pressed is not null ) Input.Held.Add( pressed );
			UpdateSpawnMenuState();
			return IsOpen;
		}
		public void FocusText() => OnMenuFocus( new PanelEvent { Target = new TextEntry() } );
	}
}

namespace DarkRPNext.Client
{
	public class DrnBuildingUtility : UtilityPage { }
	public class DrnAddonSettingsPage : UtilityPage { }
	public class DrnCleanupPanel : Sandbox.UI.Panel { }

	public struct RealTimeSince
	{
		public float Value;
		public static implicit operator RealTimeSince( float seconds ) => new() { Value = seconds };
		public static implicit operator float( RealTimeSince since ) => since.Value;
	}
	public static class DrnStaffCapability { public const string Spectate = "spectate", FreeCam = "freecam", Diagnostics = "diagnostics"; }
	public sealed record DrnStaffAccess( bool Open, int Rank, string Group, string[] Capabilities )
	{
		public static readonly DrnStaffAccess None = new( false, 0, "", [] );
		public bool Has( string capability ) => Open && Array.IndexOf( Capabilities ?? [], capability ) >= 0;
	}
	public enum DrnStaffOp { Access }
	public class Reply { public bool Ok; public DrnStaffAccess Access; public T Read<T>() => (T)(object)Access; }
	public static class DrnStaffAdminLink
	{
		public static Action<Reply> Waiting;
		public static Guid Send( DrnStaffOp op, Action<Reply> done ) { Waiting = done; return Guid.NewGuid(); }
	}
	public static class DrnStaffAdmin
	{
		public static event Action AccessChanged;
		public static void Changed() => AccessChanged?.Invoke();
	}
	public static class DrnStaffCamera { public static int Ended; public static void End() => Ended++; }
	public static class DrnStaffOverlay { public static int Stopped; public static void Stop() => Stopped++; }
	public static class DrnDevSession { public static bool Active; }
}

namespace Sandbox
{
	public class Connection { public static Connection Local; public Guid Id = Guid.NewGuid(); }
}
