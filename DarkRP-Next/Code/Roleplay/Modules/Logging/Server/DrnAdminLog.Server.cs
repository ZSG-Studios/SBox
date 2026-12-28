using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DarkRPNext.Api;
using Sandbox;

namespace DarkRPNext;

/// <summary>The log folder, <c>drn_logs/</c> in the server's data folder.</summary>
internal sealed class DrnLogDataFiles : IDrnLogFiles
{
	internal const string Root = "drn_logs";

	public IEnumerable<string> List() =>
		FileSystem.Data.DirectoryExists( Root ) ? FileSystem.Data.FindFile( Root, "*.jsonl" ).ToArray() : Array.Empty<string>();

	public long Size( string name ) => FileSystem.Data.FileSize( $"{Root}/{name}" );
	public string Read( string name ) => FileSystem.Data.ReadAllText( $"{Root}/{name}" );

	public void Append( string name, string text )
	{
		FileSystem.Data.CreateDirectory( Root );
		using var stream = FileSystem.Data.OpenWrite( $"{Root}/{name}", FileMode.Append );
		var bytes = Encoding.UTF8.GetBytes( text );
		stream.Write( bytes, 0, bytes.Length );
		stream.Flush();
	}

	public void Delete( string name ) => FileSystem.Data.DeleteFile( $"{Root}/{name}" );
}

/// <summary>
/// Admin activity logging on the host (Docs/Logging.md). Everything written goes through <see cref="Write"/>: it
/// queues in memory, and every <see cref="FlushSeconds"/> a worker thread appends the batch. Writes, pruning and
/// searches take turns on that one worker, so the store is never used twice at once. Events the city and Sandbox
/// already raise are listened to here; the rest call in from DrnAdminLog.Hooks.Server.cs.
/// </summary>
internal sealed partial class DrnAdminLog : GameObjectSystem<DrnAdminLog>, Global.IConnectionEvents, Global.IPlayerEvents,
	Global.ISpawnEvents, IToolActionEvents, Global.IUndoEvents, Global.IAdminEvents, IChatEvent
{
	internal const float FlushSeconds = 2;
	private const float NoticeDelay = 6;

	// Static: a map change replaces this system, and nothing queued may be lost with it.
	private static readonly DrnLogQueue queue = new( () => DateTimeOffset.UtcNow );
	private static readonly DrnLogStore store = new( new DrnLogDataFiles(), () => DateTimeOffset.UtcNow );
	private static readonly DrnDamageTally damage = new( () => DateTimeOffset.UtcNow );
	private static readonly Dictionary<long, string> names = new();
	private static readonly Queue<Func<Task>> searches = new();
	private static List<DrnLogEntry> unwritten = new();
	private static DrnLogPolicy policy = new();
	private static bool busy;

	private readonly Dictionary<string, double> recent = new();
	private readonly Dictionary<Guid, double> notices = new();
	private readonly HashSet<Guid> greeted = new();
	private readonly Dictionary<Guid, string> toolAims = new();
	private readonly List<IDisposable> subscriptions = new();
	private bool jobsObserved, custodyObserved;
	private RealTimeSince sinceFlush, sincePrune = 3600, sinceWatch, sinceSettings;
	private RealTimeSince sinceGrabs;

	/// <summary>True on the dedicated host, the only place anything is logged.</summary>
	internal static bool On => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu;

	public DrnAdminLog( Scene scene ) : base( scene )
	{
		if ( !Application.IsDedicatedServer ) return;
		policy = DrnLogPolicy.Load();
		// Removed first: a map change builds this system again.
		ProfileJournal.Moved -= MoneyMoved;
		ProfileJournal.Moved += MoneyMoved;
		Listen( Stage.StartUpdate, 2, Advance, "DrnAdminLog" );
		subscriptions.Add( Rp.CityOffice.ObserveMayor( ( previous, next ) =>
			Account( DrnLogCategory.Police, "mayor changed", next, previous, "" ) ) );
	}

	// ---- writing ----

	/// <summary>One entry from a connected player (or null for the server). Position defaults to the actor's pawn.</summary>
	internal static void Write( DrnLogCategory category, string action, Connection actor, string detail,
		Connection target = null, Vector3? at = null )
	{
		if ( !On ) return;
		try
		{
		at ??= actor is null ? null : Player.FindForConnection( actor )?.WorldPosition;
		queue.Add( category, action, IdOf( actor ), Remember( actor ), IdOf( target ), Remember( target ), Text( at ), detail,
			State( actor ), State( target ) );
		}
		catch ( Exception e ) { Log.Warning( $"[drn.logs] {action} not logged: {e.Message}" ); }
	}

	/// <summary>One entry naming accounts that may be offline (0 = none).</summary>
	internal static void Account( DrnLogCategory category, string action, long actor, long target, string detail, Vector3? at = null )
	{
		if ( !On ) return;
		try
		{
		var online = actor > 0 ? Online( actor ) : null;
		at ??= online is null ? null : Player.FindForConnection( online )?.WorldPosition;
		queue.Add( category, action, actor, NameOf( actor ), target, NameOf( target ), Text( at ), detail,
			State( online ), State( target > 0 ? Online( target ) : null ) );
		}
		catch ( Exception e ) { Log.Warning( $"[drn.logs] {action} not logged: {e.Message}" ); }
	}

	// Players can be picked up with the physgun (sandbox.allow.physgunplayers); the held state is what the host sees.
	private void WatchGrabbedPlayers()
	{
		foreach ( var gun in Scene.GetAllComponents<Physgun>() )
		{
			var held = gun._state;
			if ( !held.Active || !held.IsValid() || gun.Network.Owner is not { } holder ) continue;
			var player = held.GameObject.Root.GetComponent<Player>();
			if ( player?.Network.Owner is not { } victim || victim == holder ) continue;
			if ( First( $"grab:{holder.Id}:{victim.Id}", 10 ) )
				Write( DrnLogCategory.Building, "physgun pickup", holder, "player", victim, player.WorldPosition );
		}
	}

	private static void MoneyMoved( string action, long account, long other, string detail ) =>
		Account( DrnLogCategory.Money, action, account, other, detail );

	/// <summary>True once per <paramref name="seconds"/> for this key: for events that repeat while a button is held.</summary>
	internal bool First( string key, double seconds )
	{
		var now = RealTime.NowDouble;
		if ( recent.TryGetValue( key, out var at ) && now - at >= 0 && now - at < seconds ) return false;
		if ( recent.Count > 2048 ) recent.Clear();
		recent[key] = now;
		return true;
	}

	internal static long IdOf( Connection c ) => c is null ? 0 : (long)c.SteamId.Value;

	private static Connection Online( long account ) => Connection.All.FirstOrDefault( c => (long)c.SteamId.Value == account );

	private static string Remember( Connection c )
	{
		if ( c is null ) return "";
		return names[IdOf( c )] = c.DisplayName ?? "";
	}

	private static string NameOf( long account ) =>
		account <= 0 ? "" : Online( account ) is { } c ? Remember( c ) : names.GetValueOrDefault( account, "" );

	private static string Text( Vector3? at ) => at is { } p ? $"{p.x:0} {p.y:0} {p.z:0}" : "";

	// ---- the worker ----

	internal static int AllCategories => Enum.GetValues<DrnLogCategory>().Sum( c => 1 << (int)c );
	internal static int OpenCategories => policy.OpenCategories;

	/// <summary>Search on the worker, after anything already waiting to be written.</summary>
	internal static Task<DrnLogPage> Search( DrnLogQuery query, DrnLogSight sight )
	{
		var done = new TaskCompletionSource<DrnLogPage>();
		if ( searches.Count >= 16 ) { done.SetResult( null ); return done.Task; }
		searches.Enqueue( async () =>
		{
			try
			{
				var batch = Drain();
				List<DrnLogEntry> failed = null;
				DrnLogPage page = null;
				await GameTask.RunInThreadAsync( () =>
				{
					failed = Save( batch );
					page = store.Search( query, sight );
				} );
				Keep( failed );
				done.SetResult( page );
			}
			catch ( Exception e )
			{
				Log.Warning( $"[drn.logs] Search failed: {e.Message}" );
				done.SetResult( null );
			}
		} );
		return done.Task;
	}

	private static List<DrnLogEntry> Drain()
	{
		var batch = unwritten;
		unwritten = new();
		var fresh = queue.Take();
		forward.Offer( fresh, policy );
		batch.AddRange( fresh );
		return batch;
	}

	// Runs on the worker and touches nothing shared: a batch that can't be written comes back to the caller.
	private static List<DrnLogEntry> Save( List<DrnLogEntry> batch )
	{
		try
		{
			store.Append( batch );
			return null;
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.logs] Could not write {batch.Count} entries: {e.Message}" );
			return batch;
		}
	}

	// Kept for the next flush, up to the queue's capacity.
	private static void Keep( List<DrnLogEntry> failed )
	{
		if ( failed is null || failed.Count > DrnLogQueue.Capacity ) return;
		failed.AddRange( unwritten );
		unwritten = failed;
	}

	private static async Task Flush( List<DrnLogEntry> batch )
	{
		List<DrnLogEntry> failed = null;
		await GameTask.RunInThreadAsync( () => { failed = Save( batch ); } );
		Keep( failed );
	}

	private static async void Run( Func<Task> job )
	{
		busy = true;
		try
		{
			await job();
		}
		catch ( Exception e )
		{
			Log.Warning( $"[drn.logs] {e.Message}" );
		}
		finally { busy = false; }
	}

	private void Advance()
	{
		if ( !On ) return;
		if ( sinceGrabs > 0.5f )
		{
			sinceGrabs = 0;
			WatchGrabbedPlayers();
			WatchWorld();
		}
		// The owner's changes, a removed webhook above all, take effect within a minute.
		if ( sinceSettings > 60 )
		{
			sinceSettings = 0;
			policy = DrnLogPolicy.Load();
			forward.Keep( policy );
		}
		if ( sinceWatch > 2 )
		{
			sinceWatch = 0;
			ObserveCity();
			GameManager.Current?.AdminLogWatch();
			foreach ( var run in damage.Take() ) WriteDamage( run );
		}
		Greet();
		SendForwards();
		if ( busy ) return;
		if ( searches.Count > 0 ) { Run( searches.Dequeue() ); return; }
		if ( sincePrune > 3600 )
		{
			sincePrune = 0;
			policy = DrnLogPolicy.Load();
			var current = policy;
			Run( () => GameTask.RunInThreadAsync( () => { if ( !current.Broken ) store.Prune( current.RetentionDays, current.MaxMegabytes * 1024L * 1024L ); } ) );
			return;
		}
		if ( sinceFlush < FlushSeconds ) return;
		sinceFlush = 0;
		var batch = Drain();
		if ( batch.Count > 0 ) Run( () => Flush( batch ) );
	}

	public override void Dispose()
	{
		foreach ( var subscription in subscriptions ) subscription?.Dispose();
		subscriptions.Clear();
		if ( Application.IsDedicatedServer )
		{
			foreach ( var run in damage.Take( all: true ) ) WriteDamage( run );
			// Nothing may run after this, so write here. A job still out keeps the queue for the next scene.
			if ( !busy ) Keep( Save( Drain() ) );
		}
		base.Dispose();
	}

	// ---- city events ----

	private void ObserveCity()
	{
		if ( !jobsObserved && Rp.Server.TryObserveJobChanges( Scene, "drn.adminlog", 1000, change =>
			Account( DrnLogCategory.Job, "job changed", change.Account, 0, $"{change.PreviousJobId} -> {change.CurrentJobId}" ), out var jobs ) )
		{
			jobsObserved = true;
			subscriptions.Add( jobs );
		}
		if ( !custodyObserved && Rp.Server.TryObserveCustodyChanges( Scene, "drn.adminlog", 1000, change =>
			Account( DrnLogCategory.Police, $"custody {change.Outcome}".ToLowerInvariant(), change.Account, 0,
				change.DurationSeconds > 0 ? $"{change.DurationSeconds}s" : "" ), out var custody ) )
		{
			custodyObserved = true;
			subscriptions.Add( custody );
		}
	}

	// ---- sessions ----

	void Global.IConnectionEvents.OnPlayerJoined( PlayerData playerData )
	{
		if ( playerData?.Network.Owner is { } c ) Write( DrnLogCategory.Session, "joined", c, "" );
	}

	void Global.IConnectionEvents.OnPlayerLeft( PlayerData playerData )
	{
		if ( playerData?.Network.Owner is not { } c ) return;
		Write( DrnLogCategory.Session, "left", c, "" );
		greeted.Remove( c.Id );
		notices.Remove( c.Id );
		toolAims.Remove( c.Id );
	}

	void Global.IPlayerEvents.OnPlayerSpawned( Player player )
	{
		if ( On && player?.Network.Owner is { } spawned ) Write( DrnLogCategory.Combat, "spawned", spawned, "", at: player.WorldPosition );
		if ( On && policy.JoinNotice && player?.Network.Owner is { } c && greeted.Add( c.Id ) )
			notices[c.Id] = RealTime.NowDouble + NoticeDelay;
	}

	private void Greet()
	{
		if ( notices.Count == 0 ) return;
		foreach ( var (id, at) in notices.ToArray() )
		{
			if ( RealTime.NowDouble < at ) continue;
			notices.Remove( id );
			if ( Connection.Find( id ) is { } c ) DrnCommsHost.Notice( c, "policy", policy.JoinNoticeText, 0, 10 );
		}
	}

	// ---- combat ----

	private static string WeaponName( GameObject weapon ) => GameManager.KillWeaponName( weapon );

	private static Connection OwnerOf( GameObject source ) =>
		source.IsValid() ? source.Root.GetComponent<Player>()?.Network.Owner : null;

	void Global.IPlayerEvents.OnPlayerDamage( Player player, PlayerDamageParams args )
	{
		if ( !On || !policy.LogDamage || player?.Network.Owner is not { } victim ) return;
		var attacker = OwnerOf( args.Instigator );
		damage.Hit( IdOf( attacker ), Remember( attacker ), IdOf( victim ), Remember( victim ), WeaponName( args.Weapon ),
			args.DamageTaken, Text( player.WorldPosition ) );
	}

	private static void WriteDamage( DrnDamageTally.Run run ) => queue.Add( DrnLogCategory.Combat, "damage", run.Attacker, run.AttackerName,
		run.Victim, run.VictimName, run.Position, $"{run.Damage:0} damage in {run.Hits} hit(s){(run.Weapon == "" ? "" : $" with {run.Weapon}")}" );

	void Global.IPlayerEvents.OnPlayerDied( Player player, PlayerDiedParams args )
	{
		if ( !On || player?.Network.Owner is not { } victim ) return;
		foreach ( var run in damage.Take( victim: IdOf( victim ) ) ) WriteDamage( run );
		var killer = OwnerOf( args.Instigator );
		var weapon = WeaponName( args.Weapon );
		var tags = args.Tags is null ? "" : string.Join( " ", args.Tags.TryGetAll() );
		if ( killer is null || killer == victim )
			Write( DrnLogCategory.Combat, killer == victim ? "suicide" : "died", victim, $"{weapon} {tags}".Trim(), at: player.WorldPosition );
		else
			Write( DrnLogCategory.Combat, "killed", killer, $"with {(weapon == "" ? "no weapon" : weapon)} {tags}".Trim(), victim, player.WorldPosition );
	}

	// ---- building ----

	void Global.ISpawnEvents.OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
		if ( !On || e.Player is null || e.Spawner is null ) return;
		var duplication = e.Spawner.GetType().Name.Contains( "Duplicator", StringComparison.OrdinalIgnoreCase );
		Write( DrnLogCategory.Building, duplication ? "duplication" : "spawned", e.Player,
			$"{e.Spawner.DisplayName} ({e.Spawner.FullIdent ?? e.Spawner.GetType().Name}), {e.Objects?.Count ?? 0} object(s)",
			at: e.Transform.Position );
	}

	// What the tool is pointed at is read before it acts: a removed object is gone afterwards.
	void IToolActionEvents.OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( !On || e.Player is null ) return;
		toolAims[e.Player.Id] = "";
		var player = Player.FindForConnection( e.Player );
		if ( !player.IsValid() ) return;
		var eye = player.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 5000 ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
		if ( !hit.Hit || !hit.GameObject.IsValid() || hit.GameObject.Root.GetComponent<Ownable>() is not { } owned ) return;
		var owner = owned.Owner;
		toolAims[e.Player.Id] = owner is null || owner == e.Player ? $" on {hit.GameObject.Root.Name}"
			: $" on {hit.GameObject.Root.Name} owned by {Remember( owner )} ({IdOf( owner )})";
	}

	void IToolActionEvents.OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		if ( !On || e.Player is null || e.Tool is null ) return;
		var tool = e.Tool.GetType().Name;
		var aim = toolAims.GetValueOrDefault( e.Player.Id, "" );
		var made = e.CreatedObjects?.Count ?? 0;
		Write( DrnLogCategory.Building, "tool", e.Player, $"{tool} ({e.Input}){aim}{(made > 0 ? $", created {made}" : "")}" );
	}

	void Global.IUndoEvents.OnUndone( UndoEvent e )
	{
		if ( On && e.Client is not null )
			Write( DrnLogCategory.Building, "undo", e.Client, $"{e.Name}, removed {e.Objects?.Count ?? 0} object(s)" );
	}

	// ---- chat, Sandbox admin actions ----

	void IChatEvent.OnChatMessage( ChatMessageEvent message )
	{
		if ( !On || message.Sender is not { } sender || string.IsNullOrWhiteSpace( message.Message ) ) return;
		var text = message.Message.Trim();
		var (category, action) = DrnLogRules.Chat( text );
		Write( category, action, sender, text );
	}

	void Global.IAdminEvents.OnAdminActionDone( AdminActionEvent e )
	{
		if ( On )
			Account( DrnLogCategory.Staff, $"sandbox {e.Action}".ToLowerInvariant(), IdOf( e.Caller ), (long)e.SteamId.Value,
				$"{e.Setting} {e.Value}".Trim() );
	}
}
