global using System;
global using System.Collections.Generic;
global using System.Linq;
global using DarkRPNext;
global using DarkRPNext.Client;
global using Sandbox;
global using Sandbox.UI;

namespace Sandbox
{
	public static class Valid { public static bool IsValid( this object o ) => o is not null; }
}
namespace Sandbox.UI
{
	public enum PointerEvents { None }
	public sealed class Styles { public PointerEvents PointerEvents; public float? Opacity; public Color? FontColor; }
	public sealed class Sheets { public void Load( string path ) { } }
	public sealed class Rect { public float Height = 1080; }
	public sealed class Box { public Rect Rect = new(); }
	public class Panel
	{
		public Styles Style = new();
		public Sheets StyleSheet = new();
		public Panel Parent;
		public List<Panel> Children = new();
		public HashSet<string> Classes = new();
		public bool IsVisible = true, IsDeleting;
		public float ScaleFromScreen = 1;
		public Box Box = new();
		public int Redraws;
		public bool HasClass( string name ) => Classes.Contains( name );
		public void SetClass( string name, bool on ) { if ( on ) Classes.Add( name ); else Classes.Remove( name ); }
		public IEnumerable<Panel> Descendants => Children.SelectMany( c => c.Descendants.Prepend( c ) );
		public virtual void Tick() { }
		public void StateHasChanged() => Redraws++;
		protected virtual int BuildHash() => 0;
	}
	public sealed class Label : Panel { public string Text; }
	public sealed class NoticePanel : Panel
	{
		public bool IsDead, Manual;
		public float Duration = 4;
		public void Delete( bool immediate ) => IsDeleting = true;
		public (float Relative, int Unused) TimeUntilDie = (2, 0);
	}
	public static class InputFocus { public static Panel Current, Next; }
}

public record struct Color( float r, float g, float b );
public static class Application { public static ulong FrameCount; }
public static class Networking { public static bool IsActive = true; }
public static class GamePreferences { public static bool DrawHud = true; }
public enum HudElement { Notices, ToolInfo }
public static class Hud { public static HashSet<HudElement> Off = new(); public static bool IsVisible( HudElement e ) => !Off.Contains( e ); }
public static class Game { public static Scene ActiveScene; public static bool IsOnMenu, IsMainMenuVisible; public static Language Language = new(); }
public sealed class Language { public string SelectedCode = "en"; }
public static class Input
{
	public static bool Suppressed, EscapePressed, UsingController;
	public static HashSet<string> Held = new();
	public static bool Pressed( string a ) => Held.Contains( a );
	public static bool Down( string a ) => Held.Contains( a );
}
public sealed class Notices { public static Notices Current = new(); public Panel Panel = new(); }
public sealed class HudLayer { public Panel Canvas = new(); }
public sealed class Scene
{
	public HudLayer Layer = new();
	public bool IsDestroyed, IsLoading;
	public List<PrivateReplies> Replies = new();
	public T Get<T>() where T : class => Layer as T;
	public IEnumerable<T> GetAllComponents<T>() => Replies.Cast<T>();
}
public sealed class Connection { public static Connection Local; public bool IsActive = true; public Guid Id = Guid.NewGuid(); }
public sealed class Network { public Connection Owner; public bool IsOwner = true; }
public readonly record struct ToolHint( string Label, string[] Actions );
public readonly record struct ToolStatus( string Primary, string Secondary = null, string Hint = null );
public interface IToolInfo { bool IsValid => true; string Name { get; } string Description { get; } IEnumerable<ToolHint> Hints { get; } }
public sealed class Drive : IToolInfo
{
	public bool IsValid => true;
	public string Name { get; set; } = "Vehicle";
	public string Description => "";
	public IEnumerable<ToolHint> Hints { get; set; } = [new( "Handbrake", ["Jump"] )];
}
public sealed class ToolMode : IToolInfo
{
	public bool Active = true, IsValidState = true;
	public bool IsValid => true;
	public Scene Scene;
	public Toolgun Toolgun;
	public Player Player;
	public ToolStatus? Status;
	public string Name { get; set; } = "Weld";
	public string Description => "";
	public List<ToolHint> All = [new( "Weld", ["attack1"] )];
	public IEnumerable<ToolHint> Hints => All;
}
public class BaseCombatWeapon
{
	public bool Active = true;
	public Scene Scene;
	public T GetComponentInChildren<T>() where T : class => null;
}
public sealed class Toolgun : BaseCombatWeapon { public ToolMode Mode; public ToolMode GetCurrentMode() => Mode; }
public sealed class PlayerInventory { public bool Active = true; public Network Network = new(); public BaseCombatWeapon ActiveWeapon; }
public sealed class Player
{
	public static Player Local;
	public static Player FindLocalPlayer() => Local;
	public bool Active = true, IsLocalPlayer = true, IsDriving;
	public float Health = 100;
	public Scene Scene;
	public Network Network = new();
	public Drive DriveInfo;
	public PlayerInventory Inventory = new();
	public T GetComponent<T>() where T : class => Inventory as T;
}
public sealed class SpawnMenuHost { public static bool IsOpen; }
public sealed class Inventory { public static bool IsOpen; }
public sealed class PrivateReplies { public bool HandlesInput, CoversEditor; }
public static class CityOverlay
{
	public static object Open;
	public static object ActiveOverlay( Scene s ) => Open;
}

namespace DarkRPNext.Client
{
	public static class DrnFocus { public static bool Has = true; }
	public static class DrnToolPolicy { public static bool Allowed = true; public static bool Allows( string name ) => Allowed; }
	public static class DrnControls { public static bool Any; public static bool AnyPressed() => Any; }
	public static class DrnTheme { public static int Revision; }
	public static class DrnThemeSheet { public static bool HighContrast = false, ReducedMotion = false; }
	public static class DrnMenu { public static bool Open; public static bool IsOpen( Scene scene ) => Open; }
	// The notification service over the real queue (DrnNotify.cs also sends between host and client).
	public static class DrnNotify
	{
		internal static readonly DrnNotifyQueue Queue = new();
		public static bool Show( DrnNotifyKind kind, string title, string detail = null, string key = null, string icon = null, float seconds = 0 ) =>
			Queue.Add( kind, title, detail, key, icon, seconds, RealTime.NowDouble );
		public static void Dismiss( string key ) => Queue.Dismiss( key );
	}
	public partial class DrnNotices { internal System.Collections.Generic.IReadOnlyList<DrnNotifyCard> Cards => rows; }
	public partial class DrnToolGuide
	{
		public string Title => presentation?.Name;
		public string[] Keys => presentation?.Hints.Select( h => h.Label ).ToArray() ?? [];
		public ToolStatus? Readout => presentation?.Status;
		public bool Driving => presentation?.Driving == true;
		public string Place => placement;
	}
}
public static class RealTime { public static double NowDouble; }
