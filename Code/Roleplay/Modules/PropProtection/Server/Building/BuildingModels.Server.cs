using System.Text.Json.Nodes;

namespace DarkRPNext;

/// <summary>Dedicated scene policy. An invalid cold load pauses affected spawns.</summary>
internal sealed partial class BuildingModels : GameObjectSystem<BuildingModels>, ISceneStartup
{
	private readonly BuildingModelConfig config = new();
	private readonly BuildingBurstConfig burstConfig = new();
	private readonly BuildingBurstBudget budget;
	private bool burstReady;
	private bool initialized;
	private bool ready;
	private bool disposed;

	public BuildingModels( Scene scene ) : base( scene ) => budget = new( burstConfig );

	private static bool Host => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu;

	void ISceneStartup.OnHostInitialize()
	{
		if ( disposed || !Host ) return;
		initialized = true;
		Reload();
		ReloadBurst();
	}

	[ConCmd( "rp_building_models_reload", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Reload direct prop, mount and paste model restrictions on the dedicated host." )]
	public static void ReloadCommand( Connection caller )
	{
		if ( !Host || caller?.IsHost != true || !Game.ActiveScene.IsValid() || Game.ActiveScene.IsDestroyed ) return;
		var policy = Get( Game.ActiveScene );
		if ( policy is { initialized: true, disposed: false } ) policy.Reload();
	}

	[ConCmd( "rp_building_burst_reload", ConVarFlags.Server | ConVarFlags.Admin,
		Help = "Reload dedicated prop, mount and paste burst limits without clearing recent charges." )]
	public static void ReloadBurstCommand( Connection caller )
	{
		if ( !Host || caller?.IsHost != true || !Game.ActiveScene.IsValid() || Game.ActiveScene.IsDestroyed ) return;
		if ( Get( Game.ActiveScene ) is { initialized: true, disposed: false } policy ) policy.ReloadBurst();
	}

	private void ReloadBurst()
	{
		if ( !burstConfig.TryReload( out var error ) )
		{
			var status = burstReady ? "Keeping previous building burst limits." : "Direct prop, mount, paste and entity prefab creation paused.";
			Log.Warning( $"{error} {status}" );
			return;
		}

		burstReady = true;
		Log.Info( $"Building burst limit loaded. {burstConfig.Current.MaxRoots} roots per {burstConfig.Current.WindowSeconds} seconds." );
	}

	private void Reload()
	{
		if ( !config.TryReload( out var error ) )
		{
			var status = ready ? "Keeping the previous building model policy." : "Direct prop, mount, paste and entity prefab creation paused.";
			Log.Warning( $"{error} {status}" );
			return;
		}

		ready = true;
		Log.Info( config.Current.HasRestrictions ? "Building model restrictions loaded." : "Building model filter unrestricted." );
	}

	private static BuildingModelPolicy Snapshot( Player player )
	{
		var scene = Game.ActiveScene;
		if ( !Host || !scene.IsValid() || scene.IsDestroyed || !player.IsValid() || player.Scene != scene
			|| player.GameObject.IsDestroyed || !PropProtection.Active( player.Network.Owner )
			|| !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Building" )
			|| Get( scene ) is not { ready: true, burstReady: true, disposed: false } policy ) return null;

		return policy.config.Current;
	}

	// countRoots false: a re-settlement after the roots are already tracked (and counted live) by the ledger.
	internal static Burst Reserve( Player player, int roots, bool countRoots = true )
	{
		var policy = Snapshot( player );
		if ( policy is null ) return null;
		var system = Get( player.Scene );
		var actor = player.Network.Owner;
		// The per-account prop count (MaxProps) is reserved first; it holds nothing when refused.
		PropProtection.RootClaim count = null;
		if ( countRoots && PropProtection.Get( player.Scene ) is { } protection )
		{
			count = protection.ReserveRoots( actor, roots );
			if ( count is null )
			{
				Refused( actor, Refusal.PropLimit );
				return null;
			}
		}
		var claim = system.budget.Reserve( (long)actor.SteamId, roots, RealTime.NowDouble );
		if ( claim is null )
		{
			count?.Dispose();
			Refused( actor, Refusal.BurstLimit );
			return null;
		}
		return new Burst( system, player, actor, policy, claim, count );
	}

	/// <summary>Why a placement or paste was refused, as far as this policy can tell. Mapped to the player's
	/// reason code in BuildAccess; kept local so the isolated Protection checks compile without it.</summary>
	internal enum Refusal { None, ProhibitedPart, PrefabLink, ModelPolicy, BurstLimit, SettingInvalid, PropLimit }

	/// <summary>Placement code in this module reports a refusal for its validated actor.</summary>
	internal static void Report( Connection actor, Refusal reason ) => Refused( actor, reason );

	// Set by BuildAccess (DrnBuildRules.Install) to send the player a DrnBuildRefusal code. A hook so PropProtection never
	// depends on BuildAccess; without it (the isolated Protection checks) refusals are silent.
	internal static Action<Connection, Refusal> RefusalSink { get; set; }

	private static void Refused( Connection actor, Refusal reason ) => RefusalSink?.Invoke( actor, reason );

	internal sealed class Burst( BuildingModels system, Player player, Connection actor,
		BuildingModelPolicy policy, IBuildingBurstReservation claim, PropProtection.RootClaim count = null ) : IDisposable
	{
		private readonly BuildingBurstPolicy limits = system.burstConfig.Current;

		internal bool Current => Snapshot( player ) == policy && Get( player.Scene ) == system
			&& system.burstConfig.Current == limits
			&& player.Network.Owner == actor;

		internal bool ModelsAllowed( List<GameObject> roots ) => !policy.HasRestrictions || LiveModelsAllowed( policy, roots );

		// Only after Current and quota validation. No callbacks between tracking and settlement. The roots are tracked by
		// now, so the ledger counts them live and the count reservation is released either way.
		internal bool Settle( Connection caller, int roots )
		{
			count?.Release();
			return caller == actor && !system.disposed && claim.Commit( (long)actor.SteamId, roots, RealTime.NowDouble );
		}

		public void Dispose()
		{
			count?.Dispose();
			claim.Dispose();
		}
	}

	private static bool Approved( BuildingModelPolicy policy, Model model ) =>
		model.IsValid() && !model.IsError && policy.IsAllowed( model.ResourcePath );

	internal static bool Allows( Player player, Model model ) =>
		Snapshot( player ) is { } policy && (!policy.HasRestrictions || Approved( policy, model ));

	internal static bool TryPreparePaste( Player player, JsonArray objects, out Func<List<GameObject>, bool> validate )
	{
		validate = null;
		var policy = Snapshot( player );
		if ( policy is null || objects is not { Count: > 0 } ) return false;
		try
		{
			// Inspect every serialized component even when model filtering is unrestricted. Old saves,
			// disabled components and mixed graphs must not bypass the current building-tool policy.
			var reason = Refusal.None;
			if ( !Inspect( policy, objects, 0, ref reason ) )
			{
				// Malformed content gets no reason: there is nothing useful to tell the player.
				Refused( player.Network.Owner, reason );
				return false;
			}
		}
		catch ( Exception )
		{
			// Invalid JSON keys, type metadata or failed model resolution cannot establish approval.
			return false;
		}

		var actor = player.Network.Owner;
		validate = roots =>
		{
			if ( Snapshot( player ) != policy ) return false;
			// The live graph after deserialization: a component or prefab instance the serialized inspection
			// could not see. Both refuse the whole paste; report the part.
			if ( !BuildingTools.LiveAllowed( roots ) )
			{
				Refused( actor, Refusal.ProhibitedPart );
				return false;
			}
			if ( policy.HasRestrictions && !LiveModelsAllowed( policy, roots ) )
			{
				Refused( actor, Refusal.ModelPolicy );
				return false;
			}
			return true;
		};
		return Snapshot( player ) == policy;
	}

	private static bool LiveModelsAllowed( BuildingModelPolicy policy, List<GameObject> roots )
	{
		foreach ( var root in roots )
		{
			if ( !root.IsValid() || root.IsDestroyed || root.Scene != Game.ActiveScene ) return false;
			foreach ( var go in root.GetAllObjects( false ) )
			{
				if ( !go.IsValid() || go.IsDestroyed || go.Scene != Game.ActiveScene ) return false;
				foreach ( var component in go.Components.GetAll() )
				{
					if ( !component.IsValid() ) return false;
					if ( component is Prop prop && !Approved( policy, prop.Model ) ) return false;
				}
			}
		}
		return true;
	}

	private static string Text( JsonNode node ) =>
		node is JsonValue value && value.TryGetValue<string>( out var text ) ? text : null;

	private static bool Ambiguous( string key, string expected ) =>
		key != expected && string.Equals( key, expected, StringComparison.OrdinalIgnoreCase );

	private static bool Inspect( BuildingModelPolicy policy, JsonArray objects, int depth, ref Refusal reason )
	{
		if ( depth > 64 ) return false;
		foreach ( var node in objects )
		{
			if ( node is not JsonObject obj ) return false;
			// Instance patches can introduce components absent from the serialized tree.
			// Engine control keys: an ordinary copy writes only __guid and __version. Every other "__" key
			// (prefab sources, patches, the engine's "__NetworkedPrefaInstance" spelling, editor keys, or
			// any added later) can attach the object to a prefab the inspection never sees. Refuse it.
			static bool PrefabKey( string key ) => key.Contains( "Prefab", StringComparison.OrdinalIgnoreCase )
				|| (key.StartsWith( "__", StringComparison.Ordinal ) && key is not ("__guid" or "__version"));
			if ( obj.Any( p => PrefabKey( p.Key ) || Ambiguous( p.Key, "Components" ) || Ambiguous( p.Key, "Children" ) ) )
			{
				// Ambiguous key spellings alone are malformed, not a prefab link: no reason.
				if ( obj.Any( p => PrefabKey( p.Key ) ) ) reason = Refusal.PrefabLink;
				return false;
			}
			if ( obj.TryGetPropertyValue( "Components", out var list ) )
			{
				if ( list is not JsonArray components ) return false;
				foreach ( var item in components )
				{
					if ( item is not JsonObject component || Text( component["__type"] ) is not { Length: > 0 } name )
						return false;
					if ( component.Any( p => Ambiguous( p.Key, "__type" ) || Ambiguous( p.Key, "Model" ) ) ) return false;
					var type = TypeLibrary.GetType<Component>( name, true );
					if ( type is null || type.IsAbstract || type.IsGenericType
						|| !BuildingTools.Allows( type.TargetType ) )
					{
						if ( type is not null ) reason = Refusal.ProhibitedPart;
						return false;
					}
					if ( policy.HasRestrictions && type.TargetType.IsAssignableTo( typeof( Prop ) )
						&& !InspectModel( policy, component["Model"] ) )
					{
						reason = Refusal.ModelPolicy;
						return false;
					}
				}
			}
			if ( obj.TryGetPropertyValue( "Children", out var children )
				&& (children is not JsonArray nested || !Inspect( policy, nested, depth + 1, ref reason )) ) return false;
		}
		return true;
	}

	private static bool InspectModel( BuildingModelPolicy policy, JsonNode reference )
	{
		if ( Text( reference ) is { } path )
			return !string.IsNullOrWhiteSpace( path ) && Approved( policy, Model.Load( path ) );

		if ( reference is not JsonObject resource || resource.Any( p => p.Key is not ("Path" or "Id") )
			|| string.IsNullOrWhiteSpace( Text( resource["Path"] ) ) ) return false;

		// The engine gives an asset GUID precedence over its stored path. Require agreement.
		var byPath = Model.Load( Text( resource["Path"] ) );
		if ( !Approved( policy, byPath ) ) return false;
		if ( !resource.TryGetPropertyValue( "Id", out var id ) ) return true;
		if ( !Guid.TryParse( Text( id ), out var guid ) || guid == Guid.Empty ) return false;
		var resolved = Json.Deserialize<Model>( resource.ToJsonString() );
		return Approved( policy, resolved ) && resolved.ResourcePath == byPath.ResourcePath && ResourceId.Get( resolved ).Guid == guid;
	}

	public override void Dispose()
	{
		disposed = true;
		ready = false;
		base.Dispose();
	}
}
