global using Sandbox;
global using DarkRPNext;
using System.Collections.Generic;

// Stand-ins for what the copied hooks and ReturnToCitizen touch. Nothing here decides a rule under test.
namespace Sandbox
{
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class ValidExtensions { public static bool IsValid( this GameObject o ) => o is { Destroyed: false }; }
	public class Scene { }
	public class GameObject { public bool Destroyed; }
	public struct SteamId { public long Value; }
	public class Connection { public Guid Id = Guid.NewGuid(); public SteamId SteamId; public bool IsActive = true; }
	public class NetworkRef { public Connection Owner; }
	public class Player : GameObject
	{
		public Scene Scene;
		public float Health = 100;
		public NetworkRef Network = new();
		public T GetComponent<T>() where T : class => this as T;
	}
	public class DamageInfo { public HashSet<string> Tags = new(); }
	public class Component
	{
		public static class IDamageable
		{
			public class DamageEvent { public bool Cancelled; public float AcceptedDamage; public Player Victim; public DamageInfo DamageInfo = new(); }
		}
	}
}

namespace DarkRPNext
{
	public static class DrnItems
	{
		public static readonly Dictionary<string, DrnItemDefinition> All = new();
		public static int Generation = 1;
		public static DrnItemDefinition Resolve( string id, bool meal ) => All.TryGetValue( id, out var item ) ? item : new DrnItemDefinition { Id = id };
		public static DrnEquipmentSlotDefinition GetSlot( string slot ) => DrnEquipmentSlotDefinition.BuiltIn.FirstOrDefault( s => s.Id == slot );
	}
}

namespace DarkRPNext.Api
{
	public static class Rp
	{
		public static class Server { public static bool HasStaffCapability( Connection owner, string capability ) => false; }
	}
}

public enum JobId { Citizen, Police }
public sealed record Profile( long Account, JobId Job, long Sequence, Dictionary<string, int> Inventory );

public sealed class Route { public int Cancelled; public void Cancel() => Cancelled++; }

public sealed partial class GameManager
{
	internal sealed class Session
	{
		public DrnEquipmentState Equipment;
		public long ReconciledSequence = -1;
		public int ReconciledGeneration = -1;
		public string ReconciledJob;
		public Player EquipmentPawn;
		public Guid SuspendedArmor = default;
		public string CustomJob;
		public Route Route = new();
		public void ClearCustomJob() => CustomJob = null;
	}

	public sealed class Book
	{
		public readonly Dictionary<Guid, Profile> Profiles = new();
		public bool FailCommit;
		public System.Delegate ReservedUnits;
		public Profile Get( Guid id ) => Profiles.GetValueOrDefault( id );
		public bool Commit( Guid id, Profile before, Profile after )
		{
			if ( FailCommit ) return false;
			Profiles[id] = after with { Sequence = before.Sequence + 1 };
			return true;
		}
	}

	public Scene Scene = new();
	public Book Accounts = new();
	public Book profiles => Accounts;
	internal readonly Dictionary<Guid, Session> sessions = new();
	public bool admitting, Ready = true, Enabled = true;
	internal DrnEquipmentState Stored = DrnEquipmentState.Empty;
	public Player Live;
	public readonly List<string> Events = new();

	private bool OwnsActiveScene() => true;
	private static int ReservedFor( Connection owner ) => 0;
	private bool ProfileReady( Connection owner ) => Ready;
	private bool EquipmentEnabled() => Enabled;
	private bool LoadEquipment( Connection owner, Session session ) { session.Equipment ??= Stored; return true; }
	private bool CommitEquipment( Connection owner, Session session, DrnEquipmentState next ) { session.Equipment = next; Stored = next; Events.Add( "saved" ); return true; }
	private DrnItemDefinition ItemFor( Session session, Profile profile, string product ) => DrnItems.Resolve( product, false );
	private static int FullCondition( string product ) => DrnItems.Resolve( product, false ).ArmorPoints;
	private static string SessionJobId( Profile profile, Session session ) => session.CustomJob ?? (profile.Job == JobId.Police ? "drn.police" : "drn.citizen");
	private void SampleWear( Session session, Player pawn, bool flush ) { }
	private void SyncWeapons( Session session, Player pawn ) => Events.Add( "weapons" );
	private void ApplyArmor( Session session, Player pawn ) => Events.Add( "armor:" + (session.Equipment.InSlot( "armor" )?.Product ?? "none") );
	private void SendEquipmentUpdate( Connection owner, Session session, Guid request, string status ) => Events.Add( "update:" + status );
	private void PushShortcutAvailability( Connection owner, Session session ) { }
	private Player LivePawn( Connection owner ) => Live;
	private void AttachPawn( Session session, Player pawn ) { session.EquipmentPawn = pawn; Events.Add( "attached" ); }
	private void CommittedJobSwitch( long account, string previous, string next ) => Events.Add( $"switch:{previous}>{next}" );
	partial void JobReturnedToCitizen( Connection owner, string previousJobId, string reason ) => Events.Add( "returned:" + previousJobId );
	private void Reply( Connection owner, string text ) => Events.Add( "reply:" + text );

	public void Spawned( Player player ) => EquipmentSpawned( player );
	internal void Reconciles( Connection owner, Session session ) => ReconcileEquipment( owner, session, false );
	public void Damaging( Component.IDamageable.DamageEvent e ) => EquipmentDamaging( e );
	public bool Return( Connection owner, string reason ) => ReturnToCitizen( owner, reason );
}
