// Stand-ins for the engine and game types the compiled files touch. They hold test state and decide nothing the pages decide.
global using Sandbox;
global using DarkRPNext;
global using DarkRPNext.Client;

public sealed class ParameterAttribute : Attribute { }
public static class Application { public static ulong FrameCount; }
public static class Input { public static bool UsingController, Suppressed; }
public static class Log { public static int Warnings; public static void Warning( object text ) => Warnings++; }

namespace Sandbox
{
	public static class RealTime { public static double NowDouble; }
	public record struct SteamId( long Value ) { public override string ToString() => Value.ToString(); }
	public sealed class Connection
	{
		public static Connection Local;
		public static readonly List<Connection> All = new();
		public Guid Id = Guid.NewGuid();
		public string DisplayName;
		public SteamId SteamId;
		public bool Staff, Gone;
	}
	public sealed class Scene { }
	public sealed class CookieJar
	{
		public readonly Dictionary<string, string> Stored = new();
		public T Get<T>( string key, T fallback ) => Stored.TryGetValue( key, out var v ) ? (T)(object)v : fallback;
		public void Set<T>( string key, T value ) => Stored[key] = value?.ToString();
	}
	public static class Game
	{
		public static Scene ActiveScene = new();
		public static CookieJar Cookies = new();
	}
}

public sealed class Player
{
	public static Player Local;
	public float Health = 100;
	public bool IsValid() => true;
	public static Player FindLocalPlayer() => Local;
}
public static class PlayerValid { public static bool IsValid( this Player player ) => player != null; }

public sealed class GameManager
{
	public static GameManager Current = new();
	public record struct Economy( long? Wallet, long? Gross, int? IntervalSeconds );
	public static Economy LocalHudEconomy;
	public static (long? Cash, long? Bank) LocalBankBalances;
	public static string LocalJobTitle;
	public static (string Text, string Source) CurrentObjective = ("", "");

	public static event Action<Guid, DrnGovernmentStatus> GovernmentStatusReply;
	public static event Action<Guid, DrnMedicalAction, DrnMedicalRefusal, string> MedicalResultReply;
	public static event Action<Guid, string, string> ObjectiveReply;
	public static int GovernmentReads, ObjectiveReads;
	public static readonly List<Guid> EmsCalls = new();
	public static int Listeners => (GovernmentStatusReply?.GetInvocationList().Length ?? 0)
		+ (MedicalResultReply?.GetInvocationList().Length ?? 0) + (ObjectiveReply?.GetInvocationList().Length ?? 0);
	public static void RequestGovernmentStatus( Guid request ) => GovernmentReads++;
	public static void RequestObjective( Guid request ) => ObjectiveReads++;
	public static void RequestEmsCall( Guid request ) => EmsCalls.Add( request );
	public static void Government( DrnGovernmentStatus status ) => GovernmentStatusReply?.Invoke( Guid.NewGuid(), status );
	public static void Medical( Guid request, DrnMedicalRefusal refusal, string text ) => MedicalResultReply?.Invoke( request, DrnMedicalAction.Call, refusal, text );
}

public enum DrnEmergencyKind { None, Lockdown }
public record DrnAnnouncement( long UnixSeconds, string Text, string Author );
public record struct DrnGovernmentStatus( DrnEmergencyKind Emergency, string EmergencyReason, int EmergencySecondsLeft,
	int CustodySecondsLeft, string CustodyReason, DrnAnnouncement[] Announcements );
public static class DrnGovernmentText { public static string Emergency( DrnEmergencyKind kind ) => kind.ToString(); }
public enum DrnMedicalAction { Call }
public enum DrnMedicalRefusal { None, NoPatient }
public static class DrnMedicalText { public static string Reason( DrnMedicalRefusal refusal ) => "Refused: " + refusal; }

namespace DarkRPNext
{
	public static class DrnFocus { public static bool Has = true; }
}

namespace DarkRPNext.Api
{
	public static class SocialActions
	{
		private sealed class Read : IDisposable { public void Dispose() => Disposed++; }
		public static Action<string, string, int> Pending;
		public static int Reads, Disposed;
		public static bool TryRequestCharacterSnapshot( Action<string, string, int> reply, out IDisposable request )
		{
			Reads++;
			Pending = reply;
			request = new Read();
			return true;
		}
	}
}

namespace DarkRPNext.Client
{
	public class Panel { public object ScrollOffset = null; }
	public class DrnThemedPanel
	{
		public bool IsDeleting;
		public readonly Sheet StyleSheet = new();
		public sealed class Sheet { public void Load( string path ) { } }
		public bool IsValid() => true;
		public void AddClass( string name ) { }
		public void StateHasChanged() { }
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
		protected virtual int BuildHash() => 0;
	}
	public sealed class DrnPage { public enum Status { Ready, Loading, Empty, Error } }
	public static class DrnTabs { public record Tab( string Id, string Title, string Icon ); }
	public static class DrnFormat
	{
		public static string Money( long amount ) => "$" + amount;
		public static string Duration( long seconds ) => seconds + "s";
		public static string Number( long value ) => value.ToString();
	}
	public static class DrnDevPageState
	{
		public enum Forced { None, Loading, Error }
		public static int Revision;
		public static Forced Value;
		public static Forced For( string key ) => Value;
	}
	public static class DrnRosterModel
	{
		public static bool Live( Connection c ) => !c.Gone;
		public static bool IsStaff( Connection c ) => c.Staff;
	}
	public static class DrnActivitiesCard { public static bool Shown; }
	public static class DrnHudMount { public static bool InSession( Scene scene, Connection local ) => true; }
	public sealed partial class DrnPlayerHud
	{
		internal record struct Economy( long? Wallet, long? Bank, long? Gross, int? Seconds )
		{
			internal bool Empty => Wallet == null && Bank == null && Gross == null && Seconds == null;
		}
		static partial void ApplyOptions( ref Economy pay );
	}
	public sealed partial class PrivateReplies
	{
		public static int Unread, Opened;
		public static int UnreadCount( Scene scene ) => Unread;
		public static void OpenFromMenu( Scene scene ) => Opened++;
	}
	public enum DrnControlState { Ready, Off }
	public static class DrnControls
	{
		// A key is Ready and has a label exactly while it is in this table; rebinding edits the table.
		public static readonly Dictionary<DrnControl, string> Bound = new();
		public static DrnControl? Down;
		public static string Label( DrnControl c ) => Bound.GetValueOrDefault( c, "" );
		public static string Labels( params DrnControl[] all ) => string.Join( " or ", all.Select( Label ).Where( l => l.Length > 0 ) );
		public static DrnControlState State( DrnControl c ) => Bound.ContainsKey( c ) ? DrnControlState.Ready : DrnControlState.Off;
		public static bool Pressed( DrnControl c ) => Down == c && Bound.ContainsKey( c );
	}
	public static class DrnControlCatalog
	{
		public record Entry( DrnControl Id );
		public static readonly Entry[] All = Enum.GetValues<DrnControl>().Select( c => new Entry( c ) ).ToArray();
		public static readonly Entry[] Engine = [];
	}
	public static class DrnKeyCapture { public static bool HoldsKeys; }
	public static class DrnMenuPageHost
	{
		public static readonly HashSet<string> Pages = new();
		public static bool Exists( string id ) => Pages.Contains( id );
	}
	public static class DrnMenu
	{
		public static bool Open;
		public static readonly List<string> Shown = new(), Opened = new();
		public static bool IsOpen( Scene scene ) => Open;
		public static bool ShowPage( string id ) { Shown.Add( id ); return true; }
		public static bool TryOpenPage( string id ) { Opened.Add( id ); return true; }
	}
	internal sealed partial class DrnMenuKeys
	{
		internal Scene Scene = Game.ActiveScene;
		internal bool Idle = true, InScene = true;
		internal int Marked;
		private ulong? toggledFrame;
		private bool CurrentScene( Scene scene ) => InScene;
		private bool InventoryIdle( DrnControl self ) => Idle;
		private void MarkToggle() { Marked++; toggledFrame = Application.FrameCount; }
		partial void CheckPartyShortcut( ref bool opened );
	}
}
