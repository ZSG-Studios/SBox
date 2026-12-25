namespace DarkRPNext { }

public static class Time { public static double NowDouble = 1; }
public static class Rpc
{
	public static IDisposable FilterInclude( Connection c ) => new Filter();
	private sealed class Filter : IDisposable { public void Dispose() { } }
}

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public (long Value, int Unused) SteamId;
}

public sealed class Player { }

public static class Valid
{
	// Sandbox's check answers false for null.
	public static bool IsValid( this Player player ) => player is not null;
}

public static class Log
{
	public static int Warnings;
	public static void Warning( string text ) => Warnings++;
}

public static class DrnSurvival
{
	public static int Resets;
	public static void Reset() => Resets++;
}

public static class DrnStatusEffects
{
	public static void ResetSession() { }
}

public sealed class DrnCommsHost
{
	public static DrnCommsHost Current = new();
	public readonly List<Guid> Forgotten = new();
	public void Forget( Guid id ) => Forgotten.Add( id );
}

public sealed class DrnActivitiesHost
{
	public static DrnActivitiesHost Current = new();
	public readonly List<Guid> Introduced = new();
	public void Reintroduce( Guid id ) => Introduced.Add( id );
}

public sealed partial class GameManager
{
	internal sealed class SurvivalSession { internal bool RulesSent = true; }
	internal sealed class Session
	{
		internal SurvivalSession Survival = new();
		internal string PushedAvailability = "told";
		internal long PushedLayoutRevision = 3;
		internal Guid ShownRoute = Guid.NewGuid();
		internal object Needs = new();
		internal object Equipment = new();
	}
	internal sealed class Profiles { internal object Get( Guid id ) => id; }

	internal readonly Profiles profiles = new();
	internal readonly Dictionary<Guid, Session> sessions = new();
	internal readonly Dictionary<Guid, int> bankPushed = new(), payClockSent = new(), businessPushed = new(),
		servicesPushed = new(), partyPushed = new();
	internal readonly Dictionary<long, int> medicalPushed = new();
	internal readonly Dictionary<Connection, Player> pawns = new();
	internal readonly List<Connection> known = new();
	internal readonly List<string> Sent = new();
	internal bool Ready = true;
	internal double medicalNextPush = 5;
	private long BusinessUnix => 1;

	private void PushBankBalances( Connection owner )
	{
		if ( bankPushed.TryAdd( owner.Id, 1 ) ) Sent.Add( "cash and bank" );
	}
	private void PushPayClocks() => Sent.Add( "pay timer" );
	private void PushSurvivalState( Connection owner, object needs, SurvivalSession state, double now, bool starving, bool alive, bool force ) =>
		Sent.Add( "survival" );
	private void SendEquipmentUpdate( Connection owner, Session session, Guid request, string status ) => Sent.Add( "armour" );
	private void PushMyBusinesses( Connection owner, long unix ) => Sent.Add( "business" );
	private void PushServices( Connection owner, bool force ) => Sent.Add( "services" );
	private void ReceiveJoinState( Guid recipient ) => Sent.Add( "marker" );

	partial void ResendPrivateState( Connection owner );
	partial void AdvanceResend();
	internal void JoinEvent( Connection owner ) => ResendPrivateState( owner );
	internal void Frame() => AdvanceResend();
	internal void Ask( Connection caller ) => JoinStateOnHost( caller );
	internal void Rejoin( Connection owner ) { JoinEvent( owner ); Frame(); }

	// As the host's ticks do: a value is sent only while there is no record that it was.
	internal void Tick( Connection owner )
	{
		if ( bankPushed.TryAdd( owner.Id, 1 ) ) Sent.Add( "cash and bank" );
		if ( partyPushed.TryAdd( owner.Id, 1 ) ) Sent.Add( "party" );
	}

	private bool ProfileReady( Connection owner ) => Ready;
	private static long MedicalAccount( Connection owner ) => owner.SteamId.Value;
	private bool CurrentApplicant( Connection owner, Session session ) => true;
	private Connection UniqueJobMember( long account ) => known.FirstOrDefault( c => c.SteamId.Value == account );
	private Player FindLivePlayer( Connection owner ) => pawns.GetValueOrDefault( owner );
	private static string SessionJobId( object profile, Session session ) => "drn.citizen";
	private bool TrySendJobTitle( Connection owner, Session session, string destination, Player pawn, bool changed )
	{
		Sent.Add( "job " + destination );
		return true;
	}
	private void PublishHudEconomy( Connection owner ) => Sent.Add( "wage" );
	private void PushPartyState( Connection owner )
	{
		if ( partyPushed.TryAdd( owner.Id, 1 ) ) Sent.Add( "party" );
	}
	private void PushShortcutAvailability( Connection owner, Session session ) => Sent.Add( "hotbar" );
	private void PublishCourierGuide( Connection owner ) => Sent.Add( "courier" );
}
