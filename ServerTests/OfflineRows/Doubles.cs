// Small stand-ins for the engine and client types the copied members use. Time is settable; requests are recorded.
global using Sandbox;

namespace Sandbox
{
	public static class RealTime { public static double NowDouble; }
	public static class Game { public static bool IsMainMenuVisible = false; public static object ActiveScene = null; }
	public static class GamePreferences { public static bool DrawHud = true; }
	public enum PointerEvents { None, All }
	public sealed class Styles { public PointerEvents PointerEvents; }
	public sealed class Sheets { public void Load( string path ) { } }
	public class Panel
	{
		public Styles Style { get; } = new();
		public Sheets StyleSheet { get; } = new();
		public virtual void Tick() { }
		public virtual void OnDeleted() { }
		protected virtual int BuildHash() => 0;
	}
	public readonly record struct SteamId( long Value );
	public sealed class Connection
	{
		public static readonly List<Connection> All = new();
		public static Connection Local;
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	}
	public readonly record struct Vector3( float X, float Y, float Z )
	{
		public float Distance( Vector3 o ) => MathF.Sqrt( (X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y) + (Z - o.Z) * (Z - o.Z) );
	}
}

namespace DarkRPNext.Client
{
	public static class DrnTheme { public static int Revision; }
	public static class DrnThemeSheet { public static bool HighContrast; }
	public class DrnThemedPanel : Panel { }
	public static class DrnUsePrompt { public static bool OtherUiOwnsHint( object scene ) => false; }
	public enum DrnControl { MedicalAccept, MedicalDecline }
	public static class DrnControls
	{
		public static readonly Dictionary<DrnControl, string> Labels = new();
		public static readonly HashSet<DrnControl> Down = new();
		public static string Label( DrnControl c ) => Labels.GetValueOrDefault( c, "" );
		public static bool Pressed( DrnControl c ) => Down.Contains( c );
	}
}

namespace DarkRPNext
{
	// The client half of GameManager: replies are raised by the test, requests are only recorded.
	public static class GameManager
	{
		public static event Action<Guid, DrnGovernmentStatus> GovernmentStatusReply;
		public static event Action<Guid, DrnMedicalAction, DrnMedicalRefusal, string> MedicalResultReply;
		public static readonly List<(string What, Guid Request, Guid Target, bool Accept)> Sent = new();
		public static DrnDownedState? LocalDowned;
		public static DrnMedicalOffer? LocalMedicalOffer;
		public static void Status( DrnGovernmentStatus s ) => GovernmentStatusReply?.Invoke( Guid.NewGuid(), s );
		public static void Result( Guid request, DrnMedicalRefusal refusal, string text = null ) => MedicalResultReply?.Invoke( request, default, refusal, text );
		public static void RequestGovernmentStatus( Guid request ) => Sent.Add( ("status", request, default, false) );
		public static void RequestEmsCall( Guid request ) => Sent.Add( ("call", request, default, false) );
		public static void RequestEmsCancel( Guid request ) => Sent.Add( ("cancel", request, default, false) );
		public static void RequestMedicalGiveUp( Guid request ) => Sent.Add( ("giveup", request, default, false) );
		public static void RequestMedicalOfferAnswer( Guid offer, bool accept, Guid request ) => Sent.Add( ("answer", request, offer, accept) );
	}
}

public sealed class Player
{
	public Vector3 WorldPosition;
	public Net Network = new();
	public bool IsValid() => true;
	public sealed class Net { public Connection Owner; }
}

public sealed class Scene
{
	public readonly List<Player> Players = new();
	public IEnumerable<T> GetAllComponents<T>() => Players.OfType<T>();
}

public static class Application { public static bool IsDedicatedServer; }

public static class Rpc
{
	public static Connection[] Last;
	public static int Sends;
	public static IDisposable FilterInclude( Connection[] to ) { Last = to; Sends++; return new Nothing(); }
	private sealed class Nothing : IDisposable { public void Dispose() { } }
}

public sealed class CommsRules { public int SpeechPulseSeconds = 4; }
public sealed class ChatPolicy { public float ProximityRange = 600, WhisperRange = 150, YellRange = 1500; }

public sealed partial class DrnCommsHost
{
	public static DrnCommsHost Current;
	public static bool Active = true;
	public static CommsRules rules = new();
	public Scene Scene = new();
	private Player Pawn( Connection owner ) => Scene.Players.FirstOrDefault( p => p.Network.Owner == owner );
}
