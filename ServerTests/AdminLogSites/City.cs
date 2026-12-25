// The GameManager side of the stand-ins.
global using Player = global::Pawn;
using DarkRPNext;

public sealed class Session
{
	public double NextRequest;
	public PetitionSnapshot PetitionRead, PendingPetitionRead, PetitionSigned;
	public RouteState Route = new();
	public string ActiveCustomJob;
	public object Builder;
	public Guid BuilderIdentity = Guid.NewGuid();
	public HashSet<Guid> RecentGarageRequests = new();
}
public sealed class RouteState { public int Ticket; }
public sealed record PetitionSnapshot( string Id, string Question, IReadOnlyList<string> Labels, Settings Settings );
public sealed record Proposal( string Id, string Question, IReadOnlyList<string> Labels );
public sealed class Approvals { public bool IsAllowed( string id, string question, IReadOnlyList<string> labels ) => true; }
public sealed class Ballot { public Guid Id = Guid.NewGuid(); public bool IsOpenAt( double now ) => true; }
public sealed class Polls { public VoteStatus Cast( Guid id, long account, int choice, double now ) => VoteStatus.Accepted; }
public sealed record Candidacy( int MaxCandidates );
public sealed class Box<T>( T value ) { public T Current => value; }

public sealed class Claim { public object Admission; }
public sealed class Report
{
	public Guid Id = Guid.NewGuid();
	public Connection Reporter;
	public Claim Claim;
	public bool HelpNeeded;
	public Claim ClaimAt( double now ) => Claim;
}
public sealed class ReportDesk
{
	public Report Open;
	public bool AllowHelpUpdates = true;
	public int Count => Open is null ? 0 : 1;
	public Report AtPage( int page ) => Open;
	public Report FindOpen( Guid id, out int index ) { index = 0; return Open?.Id == id ? Open : null; }
	public bool Resolve( Guid id ) => true;
	public bool TryStartClaim( Report report, Guid who, object session, double now, out LimitRefusal? refusal ) { refusal = null; report.Claim = new() { Admission = session }; return true; }
	public ReportStatus Submit( Guid actor, Guid other, string reason, double now, Func<Guid, long> participant, out Guid id, out int interval )
	{ id = Guid.NewGuid(); interval = 1; return ReportStatus.Accepted; }
}
public enum LimitRefusal { Limit }
public sealed record OldestResult( Guid Id, LimitRefusal? Refusal, bool HelpOnly );
public sealed record Alert( Connection Owner, bool French );

public sealed class StaffPolicy
{
	public bool Enabled = true;
	public int MaxMessageLength = 100, MessageCooldownMilliseconds = 100;
	public bool CanSend( string text, double elapsed ) => true;
}

public sealed class BankLedgerDouble { public long Cash( Guid id ) => 10; }
public sealed class Profile { public int Balance = 20; }
public sealed class Profiles { private readonly Profile one = new(); public Profile Get( Guid id ) => one; }
public sealed class Titles
{
	public static Titles Get( Scene s ) => new();
	public bool SetCoOwner( Connection a, GameObject t, object observation, long recipient, object right, bool allow ) => true;
}
public static class PropertyTitleLookup { public static Titles Get( Scene s ) => new(); }
public sealed record AccessChange( Guid Code, Session Owner, double Created, bool Allow, long Recipient, object Observation, string Right );
public static class DrnSafeguardBridge
{
	public static bool Change( Connection actor, object a, Connection peer, string what, bool allow ) => true;
	public static bool Ready( Scene s ) => true;
}
public enum PropAction { Edit, AxisLocks, Collisions, Delete, Duplicate, Keypad }
public sealed record BuilderOffer( Guid Code, Connection Recipient, Guid Identity, long Account, PropAction Right, Settings Settings, double Now );

public sealed class Tuning { public bool Enabled = true; public int RequestIntervalMs = 1000; }
public sealed class Medical { public Tuning Tuning = new(); public bool PlayerReady( Connection c ) => true; }

public sealed record ServicePostSpec( string Id, DrnServicePostKind Kind, string Business, string Title, string Address, Vector3 Position, float Yaw );
public static class ServicePosts
{
	public const int MaxPosts = 8;
	public static string PathFor( string map ) => map;
	public static string KindText( DrnServicePostKind k ) => k.ToString();
	public static bool TryKind( string s, out DrnServicePostKind k ) { k = default; return true; }
	public static bool ValidId( string s ) => true;
	public static string DefaultBusiness( DrnServicePostKind k ) => "x";
}
public static class ServicesConfig { public const string Path = "services.json"; }

public sealed record StoreSiteSpec( string Id, DrnStoreKind Kind = default, string Title = "", Vector3 Position = default, float Yaw = 0, string Group = "", string[] Shelves = null );
public sealed record BusinessRecord( string Id, string Name, string Type, long Owner, string Premises, bool Founded );
public static class Businesses { public static BusinessRecord Get( string id ) => null; }
public sealed class BusinessBookDouble
{
	public List<BusinessRecord> All = new();
	public BusinessRecord Get( string id ) => All.FirstOrDefault( b => b.Id == id );
	public bool MoveIn( string id, long owner, string premises ) => false;
}
public static class StoreBusiness { public static string TypeId( DrnStoreKind k ) => k.ToString(); }
public sealed record StoreConfig( IReadOnlyList<StoreSiteSpec> Sites )
{
	public StoreConfig WithoutShelves() => this;
}
public static class StoreShelfBook { public static string PathFor( string map ) => map; }
public static class StoreSites
{
	public const int MaxSites = 4;
	public static string PathFor( string map ) => map;
	public static bool Save( string map, StoreConfig c, out string error ) { error = null; return true; }
}

public sealed class Controller { public bool Active = true; public bool IsValid() => true; }
public sealed class Pawn
{
	public bool Active = true;
	public float Health = 100;
	public Controller Controller = new();
	public NetworkOwner Network = new();
	public object PlayerData;
	public Transform EyeTransform;
	public Vector3 WorldPosition;
	public GameObject GameObject = new();
	public Scene Scene => Scene.Current;
	public bool IsValid() => true;
}
public sealed class NetworkOwner { public Connection Owner; }
namespace DarkRPNext
{
	public sealed class PropertyDoorInteraction
	{
		public GameObject GameObject = new();
		public bool Active = true;
		public Mapping.Door Door = new();
		private readonly object marker = new();
		public bool IsValid() => true;
		public bool TryResolveHostLockDoor( out Mapping.Door door, out object found ) { door = Door; found = marker; return true; }
	}
	public static class Rp { public static class Property { public static bool CanLock( Connection c, GameObject go ) => true; } }
}

// Just enough of the cash drop and the ledger for one pickup to go through.
public sealed class CashClaim { public int Amount = 40; public bool TryClaim() => true; public void Release() { } }
public sealed class DrnCashDrop
{
	public Guid DropId = Guid.NewGuid();
	public long Source = 76561190000000002;
	public Vector3 WorldPosition;
	public GameObject GameObject = new();
	public CashClaim Claim = new();
	public static DrnCashDrop Find( Scene scene, Guid id ) => new();
}
public static class BankRules { public const float PickupDistance = 100; public static bool InRange( Vector3 a, Vector3 b, float reach ) => true; }
public enum CashMoveKind { Pickup }
public sealed record CashMove( CashMoveKind Kind, int Amount, int Fee, Guid Receipt, Guid Drop ) { public bool Fits( int cash, int bank ) => true; }
public enum BankPostResult { Applied, Repeated, Refused, Unavailable }
public sealed record PendingCash( long Account, CashMove Move, DrnCashDrop Drop, Vector3 At );
public sealed class CashLedger { public int? Cash( Guid id ) => 10; public BankPostResult PostCash( Guid id, Profile profile, CashMove move ) => BankPostResult.Applied; }
public static class DrnBanking { public static string Money( int amount ) => "$" + amount; }

public sealed partial class GameManager
{
	private DrnBankRefusal BankActor( Connection c, out Pawn pawn, out Profile profile, out Session session, out CashLedger ledger )
	{
		pawn = Body; profile = new(); session = null; ledger = new();
		return DrnBankRefusal.None;
	}
	private void KeepPending( PendingCash pending ) { }
	private void ProfileUnavailable( Connection c ) { }
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public Scene Scene => Scene.Current;
	public readonly Dictionary<Guid, Session> sessions = new();
	public readonly List<string> Replies = new();
	private void Reply( Connection c, string s ) => Replies.Add( s );
	private void ReportReply( Connection c, string s, Guid id = default ) => Replies.Add( s );
	private bool ProfileReady( Connection c ) { if ( c is null ) return false; sessions.TryAdd( c.Id, new() ); return true; }
	public Pawn Body = new();
	private Pawn FindLivePlayer( Connection c ) { Body.Network.Owner = c; return Body; }
	private static bool IsCurrentPlayerData( object data, Connection c ) => true;
	private bool OwnsActiveScene() => true;

	// item drops, services, business, commerce, bank
	private void ReceiveItemDropResult( Guid a, Guid b, int c, string d, int e ) { }
	private void ReceiveServiceResult( Guid a, Guid b, byte c, byte d, string e ) { }
	private void ReceiveBusinessResult( Guid a, Guid b, byte c, byte d, string e ) { }
	private void PushMyBusinesses( Connection c, long unix ) { }
	private long BusinessUnix => 1;
	private void ReceivePurchaseResult( Guid a, Guid b, bool c, string d ) { }
	private void ReceivePaymentResult( Guid a, Guid b, bool c, string d ) { }
	private readonly BankLedgerDouble BankLedger = new();
	private readonly Profiles profiles = new();
	private void ReceiveBankResult( Guid a, Guid b, byte c, byte d, long e, long f ) { }
	private void PushBankBalances( Connection c ) { }

	// services editor
	private string servicesMap = "map";
	private bool servicesReload;
	private readonly List<ServicePostSpec> servicePosts = new();
	private const string MechanicType = "mechanic", TaxiType = "taxi", CourierType = "courier";
	private bool IsType( string business, string type ) => true;
	private Pawn ServicePawn( Connection c ) => Body;
	private void SaveServicePosts( Connection c, object posts, string done ) { }

	// voting and elections
	public Ballot poll;
	public Proposal proposal = new( "p", "Raise tax?", ["yes", "no"] );
	private readonly Polls polls = new();
	private bool reviewingProposals;
	private int proposalReviewRevision;
	private bool VotingEnabled() => true;
	private void AdvancePollState() { }
	private void AdvancePoll() { }
	private bool CurrentProposalRequest( Connection c, Session s, Settings settings ) => true;
	private bool CurrentProposalCaller( Connection c ) => true;
	private void ReplyIfCurrent( Connection c, string s, Func<bool> current ) => Replies.Add( s );
	private void CancelReminder( Session s ) { }
	private bool BeginProposalRequest( Connection c, out Session s ) { ProfileReady( c ); s = sessions[c.Id]; return true; }
	private bool TryReviewProposals( out List<Proposal> items, out Approvals approvals ) { items = [proposal]; approvals = new(); return true; }
	private int PetitionCount( string id ) => 1;
	public bool electionReserved = true;
	public double nominationsEnd = double.MaxValue;
	public Guid nominationId = Guid.NewGuid();
	public readonly List<(long Account, string Name)> candidates = new();
	private readonly Box<Candidacy> electionConfig = new( new Candidacy( 8 ) );
	private Func<bool> CaptureNominationReader( Connection c, Session s ) => () => true;
	private void ReplyNomination( Connection c, Func<bool> reader, double now, string s, bool? nominated = null ) => Replies.Add( s );
	private void ReceiveNominationWindow( Guid id ) { }

	// reports
	public readonly ReportDesk reports = new();
	private readonly Dictionary<Guid, double> reportBusyReplied = new();
	private const string ReportBusyReply = "busy";
	private bool reportPolicyAttempted = true;
	private const int OldestReceiptLimit = 8;
	private readonly Dictionary<Guid, (Session Admission, Dictionary<Guid, OldestResult> Results)> oldestReceipts = new();
	private bool ActiveReporter( Connection c ) => true;
	private bool TryParseReportAccount( string s, out long account ) => long.TryParse( s, out account );
	private Connection UniqueReportTarget( long account ) => Connection.All.FirstOrDefault( c => c.SteamId.Value == account );
	private bool BeginReportRequest( Connection c ) => true;
	private bool BeginReportRead( Connection c, bool french, bool requireResolve ) { ProfileReady( c ); return true; }
	private bool CurrentReportAuthor( Connection c, Session s, long account ) => true;
	private void LoadReportPolicy() { }
	private string ExistingReportRefusal( long a, long b, bool french ) => "";
	private void RefreshQueueAlerts( Guid id ) { }
	private void PruneReportClaims() { }
	private bool ValidateReportReader( Connection c, Session s, bool french, bool requireResolve ) => true;
	private object CurrentReportClaim( Report r ) => r.Claim?.Admission;
	private string ClaimLimitMessage( LimitRefusal refusal, bool french ) => "";
	private void RecordReportAction( ReportChange change, Guid id, object tag = null, ReportOutcome outcome = default ) { }
	private bool OwnsLiveClaim( Report r, Guid who, Session s ) => true;
	private Alert CurrentResolutionAlert( Connection reporter ) => null;
	private object ResolutionTag( Guid id, Connection reporter ) => null;
	private string ResolutionMessage( Guid id, ReportOutcome outcome, bool french ) => "";

	// read pace
	public const int ReadBurst = 2;
	private const double ReadRefillSeconds = 10;
	private readonly Dictionary<Guid, (double Tokens, double At)> readBudgets = new();

	// property access and builders
	public readonly Dictionary<Guid, AccessChange> accessChanges = new();
	public GameObject AimedProperty = new() { Name = "Shop door" };
	private bool TryAimAtProperty( Connection c, out GameObject target, out object a, out object b ) { target = AimedProperty; a = b = null; return true; }
	private bool BeginBuilderRequest( Connection c, out bool admitted ) { ProfileReady( c ); admitted = true; return true; }
	private bool WithdrawalAllowed( Connection c ) => true;
	private static bool BuilderGrantsEnabled( Settings s ) => true;
	private static bool BuilderReady( Connection c ) => c is not null;
	private void ReceiveBuilderOffer( Guid a, Guid b, long c, string d, int e, int f ) { }

	// parties
	private readonly HashSet<Guid> partyPushed = new();
	private bool EnsureParties() => true;
	private void PushPartyState( Connection c ) { }
	private DrnPartyRefusal PartyActor( Connection c, out long account ) { account = c.SteamId.Value; return DrnPartyRefusal.None; }
	private DrnPartyRefusal PartyApply( Connection c, long account, DrnPartyAction action, long player, int value, string text ) => DrnPartyRefusal.None;
	private void ReceivePartyResult( Guid a, Guid b, byte c, byte d ) { }

	// jobs
	private bool admitting;
	private readonly Profiles Accounts = new();
	private void ShowAddonJobPage( Connection c, int page, bool french ) { }
	private bool CurrentApplicant( Connection c, Session s ) => true;
	private string ApplyJob( Connection c, Session s, string id, bool french ) => "That job is full.";

	// staff messages
	private readonly Box<StaffPolicy> staffMessages = new( new StaffPolicy() );
	private bool BeginStaffMessageRequest( Connection c, bool french ) => true;
	private double StaffElapsedMilliseconds( long account, double now ) => 1000;
	private bool StaffDelivery( Connection to, string message, Func<bool> current ) => true;
	private bool StaffParticipant( Connection c ) => true;
	private void RecordStaffSend( long account, double now ) { }

	// government
	private const char GovernmentNameSeparator = '\u001f';
	private readonly Box<Settings2> governmentConfig = new( new Settings2() );
	private bool GovernmentHostReady() => true;
	private void EnsureGovernment() { }
	private object BuildGovernmentStatus( Connection c ) => null;
	private string[] GovernmentStatusLines( object status ) => [];
	private Connection FindCitizen( string name ) => null;
	private DrnGovernmentRefusal RunGovernmentAction( Connection caller, DrnGovernmentAction action, Connection target, string text,
		int number, int amount, Guid targetId, out string message ) { message = null; return DrnGovernmentRefusal.None; }
	private void ReceiveGovernmentResult( Guid a, Guid b, byte c, byte d, string e ) { }

	// medical
	private readonly Medical MedicalHost = new();
	private double MedicalNow => Clock.Now;
	private readonly Dictionary<Guid, double> medicalRequestAt = new();
	private void MedicalReply( Connection c, Guid request, DrnMedicalAction action, DrnMedicalRefusal refusal, string detail = "" ) { }
	private void MedicalPushAll( Medical m, bool force ) { }
	private (DrnMedicalRefusal, string) Done => (DrnMedicalRefusal.None, "done");
	private (DrnMedicalRefusal, string) MedicalOpen( Medical m, Connection c, Guid s ) => Done;
	private (DrnMedicalRefusal, string) MedicalNpcTreat( Medical m, Connection c, Guid s, DrnMedicalService? service, Guid r ) => Done;
	private (DrnMedicalRefusal, string) MedicalOfferCare( Medical m, Connection c, long t, DrnMedicalService? service, Guid r ) => Done;
	private (DrnMedicalRefusal, string) MedicalAnswer( Medical m, Connection c, Guid s, bool yes ) => Done;
	private (DrnMedicalRefusal, string) MedicalCallEms( Medical m, Connection c, long t ) => Done;
	private (DrnMedicalRefusal, string) MedicalCancelCall( Connection c ) => Done;
	private (DrnMedicalRefusal, string) MedicalGiveUp( Connection c ) => Done;
	private (DrnMedicalRefusal, string) MedicalCallList( Medical m, Connection c ) => Done;
	private (DrnMedicalRefusal, string) MedicalAcceptCall( Medical m, Connection c, Guid s ) => Done;
	private (DrnMedicalRefusal, string) MedicalReviveCall( Medical m, Connection c, Guid s ) => Done;

	// stores
	private string storeMap = "map";
	private bool storeReload;
	private StoreConfig storeConfig = new( [] );
	private const float StoreCounterReach = 600f;
	internal static void SendDoorRefusal( params object[] a ) { }
	private bool StoreStaff( Connection c, out Pawn pawn ) { pawn = Body; return true; }
	private DrnStoreRefusal StoreActor( Connection c, out Pawn pawn, out object a, out object b ) { pawn = Body; a = b = null; return DrnStoreRefusal.None; }
	private void StoreSayReason( Connection c, DrnStoreRefusal r ) { }
	private void StoreSay( Connection c, string key ) => Replies.Add( key );
	private bool EnsureBusinesses() => true;
	private bool TryOwnedBusinessPremises( GameObject door, long account, out string premises ) { premises = "shop"; return true; }
	public readonly BusinessBookDouble businessBook = new();

	// vehicles
	internal readonly GarageBindings Garage = new();
	private bool changingGarage, editingGarageGuest;
	public Session GarageSession( Connection c ) { ProfileReady( c ); return sessions[c.Id]; }
	private bool TryRememberGarageRequest( HashSet<Guid> seen, Guid request ) => seen.Add( request );
	private Guid GuestRootId( string id ) => Guid.TryParse( id, out var key ) ? key : Guid.Empty;
	private readonly Dictionary<Guid, object> parkedVehicles = new();
	private bool SameActiveGuestCar( Scene s, Connection c, Session session, Guid key, FourWheelVehicle car ) => true;
	private bool SameParkedGuestCar( Scene s, Connection c, Session session, Guid key, object saved, FourWheelVehicle car ) => true;
	private void ReceiveGarageGuest( Guid a, Guid b, string status ) { }
	public void NotifyGarageGuestGrant( Connection g, object s, int minutes, Guid reference ) { }
	public void NotifyGarageGuestRevoked( Connection g, object s ) { }

	// ---- the hooks ----
	private void LogItemDrop( params object[] a ) => Seen.Hit( "LogItemDrop", a );
	private void LogServiceResult( params object[] a ) => Seen.Hit( "LogServiceResult", a );
	private void LogServicesEdit( params object[] a ) => Seen.Hit( "LogServicesEdit", a );
	private void LogBallot( params object[] a ) => Seen.Hit( "LogBallot", a );
	private void LogPetition( params object[] a ) => Seen.Hit( "LogPetition", a );
	private void LogCandidacy( params object[] a ) => Seen.Hit( "LogCandidacy", a );
	private void LogElectionPace( Connection c ) => Seen.Hit( "LogElectionPace", c );
	private void LogBusinessResult( params object[] a ) => Seen.Hit( "LogBusinessResult", a );
	private void LogCommerceResult( params object[] a ) => Seen.Hit( "LogCommerceResult", a );
	private void LogBankResult( params object[] a ) => Seen.Hit( "LogBankResult", a );
	private void LogReportBusy( Connection c ) => Seen.Hit( "LogReportBusy", c );
	private void LogReportFiled( params object[] a ) => Seen.Hit( "LogReportFiled", a );
	private void LogReportAction( params object[] a ) => Seen.Hit( "LogReportAction", a );
	private void LogRateLimit( Connection c ) => Seen.Hit( "LogRateLimit", c );
	private void LogAccessChange( params object[] a ) => Seen.Hit( "LogAccessChange", a );
	private void LogBuilder( params object[] a ) => Seen.Hit( "LogBuilder", a );
	private void LogParty( params object[] a ) => Seen.Hit( "LogParty", a );
	private void LogJobRefused( params object[] a ) => Seen.Hit( "LogJobRefused", a );
	private void LogStaffMessage( params object[] a ) => Seen.Hit( "LogStaffMessage", a );
	private void LogGovernmentResult( params object[] a ) => Seen.Hit( "LogGovernmentResult", a );
	private void LogMedical( params object[] a ) => Seen.Hit( "LogMedical", a );
	private void LogDoorLock( params object[] a ) => Seen.Hit( "LogDoorLock", a );
	private void LogStoreEdit( params object[] a ) => Seen.Hit( "LogStoreEdit", a );
	private void LogVehiclePassEnd( params object[] a ) => Seen.Hit( "LogVehiclePassEnd", a );
	private void LogCashPickup( params object[] a ) => Seen.Hit( "LogCashPickup", a );

	// ---- one path to each call ----
	public void Drive( Connection a, Connection b )
	{
		Current = this;
		ProfileReady( a ); ProfileReady( b );
		void Ready() { foreach ( var s in sessions.Values ) s.NextRequest = 0; Clock.Now += 5; }
		var code = Guid.NewGuid();
		var n = code.ToString( "N" );

		SendItemDropResult( a, code, DrnItemDropRefusal.None, "crate", 1 );
		SendServiceResult( a, code, DrnServiceAction.Request, DrnServiceRefusal.None, "ride" );
		ServicesEditOnHost( a, "reload", "", "", "", "", "" );
		SendBusinessResult( a, code, DrnBusinessAction.Hire, DrnBusinessRefusal.None, "cafe" );
		SendCommerceResult( a, n, true, false, "no" );
		SendBankResult( a, code, DrnBankAction.Deposit, DrnBankRefusal.TooFar );
		PickupOnHost( a, code );

		Ready(); poll = new(); HandleVote( a, poll.Id.ToString( "N" ), 2 );
		Ready(); sessions[a.Id].PetitionRead = new( "p", "Raise tax?", ["yes", "no"], RpConfig.Current );
		HandlePetition( a, PetitionAction.Support, "p", false );
		HandlePetition( a, PetitionAction.Withdraw, "p", false );
		Ready(); poll = null; StandForOffice( a, nominationId );
		Ready(); BeginElectionRequest( a, out _ ); BeginElectionRequest( a, out _ );
		Ready(); WithdrawNomination( a );

		ReportBusy( a, 7 );
		Ready(); TrySubmitReport( a, b.SteamId.Value.ToString(), "griefing", false );
		reports.Open = new() { Reporter = b };
		Ready(); TakeOldestAvailableReport( a, Guid.NewGuid().ToString( "N" ), false, false );
		reports.Open = new() { Reporter = b };
		TryChangeReportClaim( a, reports.Open.Id.ToString( "N" ), false, false );
		CloseOpenReport( a, reports.Open.Id.ToString( "N" ), false, ReportOutcome.Unspecified, null );

		for ( var i = 0; i < 3; i++ ) TakeReadBudget( a );

		accessChanges[a.Id] = new( code, sessions[a.Id], Clock.Now, false, b.SteamId.Value, null, "use" );
		ApplyAccess( a, n );
		Ready(); ManageBuilderAccess( a, "clear", "", "" );
		Ready(); ManageBuilderAccess( a, b.SteamId.Value.ToString(), "axis", "revoke" );
		Ready(); ClearAllShares( a );
		DriveTenancy( a );
		PartyActOnHost( a, (byte)DrnPartyAction.Invite, b.SteamId.Value, 0, "", code );
		Ready(); HandleAddonJob( a, "police" );
		Ready(); TrySendStaffMessage( a, "watch spawn", false );
		Ready(); HandleGovernmentAction( a, (byte)DrnGovernmentAction.EnactLaw, Guid.Empty, "no-weapons", 0, 0, code );
		Ready(); MedicalHandle( a, DrnMedicalAction.Treat, Guid.Empty, code, 0, 0 );
		MedicalHandle( a, DrnMedicalAction.Treat, Guid.Empty, code, 0, 0 );

		var door = new PropertyDoorInteraction();
		Scene.Trace.Aimed = door.GameObject;
		TrySetPropertyDoorLockState( a, door, true );

		businessBook.All.Add( new( "my-shop", "My shop", nameof( DrnStoreKind.General ), a.SteamId.Value, "shop", true ) );
		Scene.Markers.Add( new() );
		StoreCounterOnHost( a );
		StoreReloadOnHost( a );
		SaveStoreSites( a, [new( "s" )], "Added." );

		GarageBindings.Current = Garage;
		Ready(); Garage.Grant( this, a, GarageSession( a ), b );
		Ready(); HandleGarageGuest( a, null, null, true, Guid.NewGuid(), revokeAll: true );
		Garage.Answer = "returned";
		Ready(); HandleGarageGuest( a, Guid.NewGuid().ToString(), null, false, Guid.NewGuid(), returnOne: true );
	}
}
public sealed class Settings2 { public bool Enabled = true; }

namespace DarkRPNext.Client
{
	public enum DrnNotifyKind { Info }

	public static class DrnNotify
	{
		public static void Send( Sandbox.Connection to, DrnNotifyKind kind, string title, string detail = null, string key = null,
			string icon = null, float seconds = 0, bool chatter = false ) { }
	}
}

// Room rentals: the host's request handler and rent tick, over the real rules.
namespace DarkRPNext { public enum DrnTenancyAction : byte { List = 0, CreateRoom = 1, DeleteRoom = 2, Offer = 3, Accept = 4, EndLease = 5, Grant = 6 } }

public sealed partial class GameManager
{
	private const double TenancyTickSeconds = 30;
	private double tenancyNext;
	private readonly Dictionary<Guid, double> tenancyPace = new();
	private readonly Dictionary<long, double> offerPace = new();
	private DrnTenancy rooms;
	private DrnCharge rent = DrnCharge.Paid;
	private DrnTenancy OpenTenancy() => rooms;
	private bool SaveTenancy() => true;
	private bool PropertyAccessActor( Connection c ) => true;
	private object TenancyView( DrnTenancy view, long actor ) => new();
	private void ReceiveTenancy( Guid to, Guid request, byte result, string json ) { }
	private void LogRoom( params object[] a ) => Seen.Hit( "LogRoom", a );

	// A room is made (the request's line), then its tenant cannot pay (the tick's line).
	private void DriveTenancy( Connection owner )
	{
		rooms = new DrnTenancy( new(), b => (long)owner.SteamId, b => new[] { "d1" }, ( from, to, amount, key ) => rent );
		Clock.Now += 60;
		TenancyRequestOnHost( owner, Guid.NewGuid(), (byte)DrnTenancyAction.CreateRoom, "hall", 0, 0, 0, "Attic|d1" );
		var room = rooms.State.Rooms.Single().Id;
		rooms.State.Leases.Add( new() { Id = "lease", RoomId = room, TenantId = 2, Rent = 100, IntervalSeconds = 3600, PaidUntil = 1 } );
		rent = DrnCharge.Insufficient;
		Clock.Now += 60;
		TickTenancy();
	}
}
