global using Sandbox;
using DarkRPNext.Api;

// The engine, as far as the copied party chat code touches it.
namespace Sandbox
{
	public struct SteamId { public long Value; }
	public sealed class Connection
	{
		public static readonly List<Connection> All = new();
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
	}
	public sealed class Scene { }
	public static class Game { public static readonly Scene ActiveScene = new(); }
	public static class Application { public static bool IsDedicatedServer => true; }
	public static class Networking { public static bool IsHost => true; }
	public static class RealTime { public static double NowDouble; }
	public static class Log
	{
		public static readonly List<string> Warnings = new();
		public static void Warning( string text ) => Warnings.Add( text );
		public static void Info( string text ) { }
	}
	public static class Rpc
	{
		public static Connection Target;
		public static IDisposable FilterInclude( Connection to ) { Target = to; return new Done(); }
		private sealed class Done : IDisposable { public void Dispose() => Target = null; }
	}
	public static class FileSystem { public static DrnStandins.TextFiles Data { get; } = new(); }
}

public class GameObjectSystem<T>
{
	public GameObjectSystem( Scene scene ) { }
}

namespace DarkRPNext.Api { }

namespace DarkRPNext
{
	internal sealed class GameManager
	{
		internal static GameManager Current { get; set; } = new();
		internal Scene Scene => Game.ActiveScene;
		internal PartyPolicy PartySettings;
		internal PartyBook LoadedPartyBook;
		internal BusinessBook LoadedBusinessBook { get; } = new();
		internal static bool CommsReady( Connection c ) => true;
	}

	// Business and job channels share the two methods; nobody has a job, and a business only where the check adds one.
	internal sealed class BusinessBook
	{
		internal IEnumerable<Business> MembershipsOf( long account ) => Businesses.All.Where( b => b.Member( account ) is not null );
	}
	internal sealed record Employee( long Account );
	internal sealed class Business
	{
		internal string Id, Name;
		internal List<Employee> Members = new();
		internal Employee Member( long account ) => Members.FirstOrDefault( m => m.Account == account );
	}
	internal static class Businesses { internal static readonly List<Business> All = new(); internal static Business Get( string id ) => All.FirstOrDefault( b => b.Id == id ); }
	internal static class Rp
	{
		internal static class Jobs
		{
			internal static bool TryGetCurrent( Connection c, out string job ) { job = null; return false; }
		}
	}

	internal static partial class ChatHost
	{
		/// <summary>Lines the chat host would go on to speak aloud nearby.</summary>
		internal static readonly List<string> Proximity = new();
	}

	public sealed partial class DrnCommsHost
	{
		internal static DrnCommsHost Current;
		public DrnCommsHost( Scene scene ) { }
		private static DrnCommsRules rules = DrnCommsRules.Defaults;
		private static bool Active => true;
		private static bool On => rules.Enabled;
		private static long Unix => 1_800_000_000;
		private static readonly List<IDisposable> chatChannels = new();
		private readonly Dictionary<Guid, Visitor> visitors = new();
		private readonly Dictionary<string, List<DrnChannelLine>> history = new( StringComparer.Ordinal );
		private readonly CommsBook book = new( new CommsStore( _ => null, ( _, _ ) => { } ) );
		private CommsBook Book => book;

		internal static readonly HashSet<Guid> Muted = new();
		internal static readonly List<(long To, string Json, bool Quiet)> Lines = new();
		internal static readonly List<(long To, string Text)> Notices = new();

		private static bool Ready( Connection c ) => true;
		private static bool StaffMuted( Connection c ) => Muted.Contains( c.Id );
		private static void ReceiveLine( Guid recipient, string json, bool quiet ) => Lines.Add( (Sent( recipient ), json, quiet) );
		private static void ReceiveNotice( Guid recipient, string icon, string text, int tone, float seconds ) => Notices.Add( (Sent( recipient ), text) );

		// An RPC must be filtered to the one player it names.
		private static long Sent( Guid recipient ) => Rpc.Target?.Id == recipient ? Rpc.Target.SteamId.Value
			: throw new InvalidOperationException( "sent without the recipient filter" );

		internal void Join( Connection c )
		{
			Connection.All.Add( c );
			visitors[c.Id] = new Visitor { Owner = c, Account = c.SteamId.Value, Name = $"P{c.SteamId.Value % 100}" };
		}
		internal void Quit( Connection c ) { Connection.All.Remove( c ); visitors.Remove( c.Id ); }
		internal List<DrnChannelChoice> ChoicesFor( Connection c ) => Choices( visitors[c.Id] );
		internal CommsBook Mail => book;
		internal static void Register() => RegisterChatChannels();
	}
}
