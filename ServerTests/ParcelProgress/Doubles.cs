// Stand-ins for the engine, the account, the settings and the parts of Core and Services the four files read.
global using System;
global using System.Collections.Generic;
global using System.Linq;
using DarkRPNext;
using DarkRPNext.Api;

public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public bool IsActive = true;
	public static readonly List<Connection> All = new();
	public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
}
public struct Vector3 { }
static class Application { public static bool IsDedicatedServer = true; }
static class Networking { public static bool IsHost = true; }
static class Game { public static bool IsOnMenu = false; }
static class Time { public static double NowDouble = 100; }
static class Log { public static void Warning( object message ) { } }

internal sealed class Pawn
{
	public float Health = 100;
	public object PlayerData = new();
}
internal static class PawnExtensions { public static bool IsValid( this Pawn pawn ) => pawn is not null; }

namespace DarkRPNext.Api
{
	public enum JobId { Citizen, Courier }
	public readonly record struct DeliveryCompleted( long Account, Guid Receipt, int Amount );
}

namespace DarkRPNext
{
	internal sealed record Profile( long Account, JobId Job, int Balance = 0, int Cash = 0, Guid Receipt = default );
	internal interface IProfileSession
	{
		Profile Get( Guid owner );
		bool Commit( Guid owner, Profile before, Profile after );
	}
	internal static class Rewards { public static Profile Credit( Profile actor, int pay, Guid ticket ) => null; }
	public static class AddonMetadata { public static bool ValidId( string id ) => !string.IsNullOrEmpty( id ); }
	internal sealed class RpSettings { public bool Enabled( string module ) => true; }
	internal static class RpConfig { public static RpSettings Current = new(); }
	internal sealed class CourierRunConfig
	{
		public bool Enabled = true, TrackPersonalBest = true;
		public IReadOnlyList<int> MinimumDistances = [300, 300], MaximumDistances = [900, 900];
		public bool TryReload( out string error ) { error = null; return true; }
	}
	internal sealed class CourierChallengeConfig
	{
		public int TargetDeliveries = 2, DurationSeconds = 600, MinimumSecondsBetweenStarts = 0;
		public bool ShowChallengeProgress = true;
		public bool CanFitDeliveries( int seconds ) => true;
		public bool TryReload( out string error ) { error = null; return true; }
	}
}

public sealed partial class GameManager
{
	private sealed class Session
	{
		internal CourierRun Run;
		internal CourierChallenge Challenge;
		internal double? BestRunSeconds;
		internal Guid RunParcel = default;
		internal float RunDistance;
		internal double LastChallengeSample, NextChallengeStart;
		internal string CustomJob;
		internal readonly Delivery<Vector3> Route = new();
	}
	private sealed class Parcel { internal Connection Courier; }
	private sealed class Profiles : IProfileSession
	{
		public readonly Dictionary<Guid, Profile> All = new();
		public Profile Get( Guid owner ) => All.GetValueOrDefault( owner );
		public bool Commit( Guid owner, Profile before, Profile after ) { All[owner] = after; return true; }
	}
	private sealed class Jobs { public (int DeliverySeconds, int Unused) Current = (3, 0); }

	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Dictionary<Guid, Parcel> parcels = new();
	private readonly Profiles profiles = new();
	private readonly Jobs builtinJobs = new();
	private Profiles Accounts => profiles;
	private readonly PostCommitEvents<DeliveryCompleted>.Publisher deliveries = new();
	internal readonly List<string> Replies = new();

	partial void CourierRunCommand( Connection owner, string action, bool french, ref string message );
	partial void AdvanceCourierRun( Connection owner, Delivery<Vector3> route, CourierRun run, float distance, ref string message );
	partial void ReadChallengeRules( Connection owner, bool french, ref string message );
	partial void CourierChallengeCommand( Connection owner, string action, bool french, double now, ref string message );
	partial void AppendChallengeProgress( Connection owner, Delivery<Vector3> route, double now, ref string message );
	partial void CountChallengeDelivery( Connection owner, Delivery<Vector3> route, double now );
	partial void ReadCourierMoney( Connection courier, ref long money );
	partial void ParcelDelivered( Connection courier, Guid receipt, long moneyBefore, ref bool published );

	private bool ProfileReady( Connection c ) => profiles.All.ContainsKey( c.Id );
	private bool IsBuiltinJobEnabled( JobId job ) => true;
	private bool OwnsActiveScene() => true;
	private Pawn FindLivePlayer( Connection c ) => new();
	private bool IsCurrentPlayerData( object data, Connection c ) => true;
	private void Reply( Connection to, string message ) => Replies.Add( message );
}
