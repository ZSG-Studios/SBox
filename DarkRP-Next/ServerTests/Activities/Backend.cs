namespace DarkRPNext
{
	// A scripted backend for DrnActivitiesHost's partial hooks, standing in for DrnActivitiesHost.Server.cs (dedicated)
	// and .Dev.cs (editor), which are checked as source in Program.cs instead.
	public sealed partial class DrnActivitiesHost
	{
		static partial void BackendReady( Connection owner, ref bool ready ) => ready = TestBackend.Ready.Contains( owner );

		static partial void BackendJob( Connection owner, ref string job )
		{
			if ( TestBackend.Jobs.TryGetValue( owner, out var value ) ) job = value;
		}

		static partial void BackendPay( Connection owner, long account, int amount, Guid receipt, bool city, ref DrnRewardResult result )
		{
			TestBackend.Payments.Add( (account, amount, receipt, city) );
			result = TestBackend.PayResults.Count > 0 ? TestBackend.PayResults.Dequeue() : TestBackend.DefaultPay;
		}

		static partial void BackendLoad( ref string json ) => json = TestBackend.Saved;
		static partial void BackendSave( string json ) => TestBackend.Saved = json;

		static partial void BackendReturnToCitizen( Connection owner, string reason, ref bool done, ref string refusal )
		{
			TestBackend.Releases.Add( (owner, reason) );
			if ( TestBackend.ReleaseRefusal is { } refused )
			{
				refusal = refused;
				return;
			}
			TestBackend.Jobs[owner] = "drn.citizen";
			done = true;
		}
	}

	internal static class TestBackend
	{
		internal static readonly HashSet<Connection> Ready = new();
		internal static readonly Dictionary<Connection, string> Jobs = new();
		internal static readonly List<(long Account, int Amount, Guid Receipt, bool City)> Payments = new();
		internal static readonly Queue<DrnRewardResult> PayResults = new();
		internal static DrnRewardResult DefaultPay = DrnRewardResult.Paid;
		internal static string Saved;
		internal static readonly List<(Connection Owner, string Reason)> Releases = new();
		internal static string ReleaseRefusal;

		internal static void Reset()
		{
			Ready.Clear();
			Jobs.Clear();
			Payments.Clear();
			PayResults.Clear();
			DefaultPay = DrnRewardResult.Paid;
			Saved = null;
			Releases.Clear();
			ReleaseRefusal = null;
		}
	}

	// Other modules the host calls, as stand-ins.
	public static class DrnDevSession { public static bool Active { get; set; } }

	public sealed class PlayerData
	{
		public string PublicJobId { get; set; }
		public static PlayerData For( Connection connection ) => null;
	}

	public static class Permissions
	{
		public const string Admin = "admin";
		public static readonly HashSet<Connection> Admins = new();
		public static bool Has( Connection connection, string permission ) => permission == Admin && Admins.Contains( connection );
	}

	public static class DrnCommsHost
	{
		public static readonly List<(string Icon, string Title, string Body)> Posts = new();
		/// <summary>How many players a post reaches; 0 makes Activities fall back to a toast.</summary>
		public static int Reach { get; set; } = 3;
		public static int PostEvent( string icon, string title, string body, IEnumerable<Connection> audience = null )
		{
			Posts.Add( (icon, title, body) );
			return Reach;
		}
	}
}
