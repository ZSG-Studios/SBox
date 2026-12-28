using Sandbox;

namespace DarkRPNext;

/// <summary>Shared Q catalogue. Keep decisions deterministic on both peers. Unknown kinds,
/// including weapons, workshop packages and mounted prefabs, are closed by default.</summary>
public static partial class DrnSpawnPolicy
{
	// Sandbox sends ClassName (e.g. "builder"), hotbar bindings store CLR names.
	internal static TypeDescription ResolveTool( string name )
	{
		if ( string.IsNullOrWhiteSpace( name ) ) return null;
		var matches = Game.TypeLibrary.GetTypes<ToolMode>()
			.Where( t => !t.IsAbstract && (t.ClassName == name || t.TargetType.Name == name) )
			.Take( 2 ).ToArray();
		return matches.Length == 1 && DrnToolPolicy.Allows( matches[0].TargetType.Name ) ? matches[0] : null;
	}

	internal static bool MountsEnabled => false;

	private const string Steel = "spawnlists/sandbox/steel_structures.spawn";
	private static readonly string[] SetPaths =
	{
		Steel, "spawnlists/drn/structure.spawn", "spawnlists/drn/doors_fences.spawn", "spawnlists/drn/decor.spawn", "spawnlists/drn/kitchen_bath.spawn",
		"spawnlists/drn/shop.spawn", "spawnlists/drn/lights_tech.spawn", "spawnlists/drn/ornaments.spawn", "spawnlists/drn/signs_street.spawn", "spawnlists/drn/industrial.spawn", "spawnlists/drn/pipes.spawn", "spawnlists/drn/toys.spawn"
	};

	/// <summary>No model longer than this on any side is offered or placed from Q.</summary>
	internal const float MaxSide = 512f;

	// The Sandbox Steel list mixes building steel with vehicle frames; every frame is a type_* model.
	private static bool VehiclePart( string path ) =>
		path.StartsWith( "models/construction/steel-structures/type_", System.StringComparison.OrdinalIgnoreCase );

	internal static IEnumerable<SpawnlistResource> Sets() =>
		SetPaths.Distinct().Select( path => ResourceLibrary.Get<SpawnlistResource>( path ) ).Where( list => list != null && !list.IsRemote )
			.Select( list => { Tidy( list ); return list; } );

	// Drawn lists and searches leave out what cannot be spawned (DrnSpawnPolicy.Listing.cs).
	static partial void Tidy( SpawnlistResource list );
	static partial void LimitBuilder( string id, ref bool fits );

	private static bool OffersBuilder( string id ) => BuilderCatalog.Find( id ) != null && DrnSpawnHooks.Allows( "builder", id );

	// What Q lists. A request for an over-long piece still passes Allows, so the host can refuse it with a reason (DrnPropLength).
	public static bool AllowsBuilder( string id )
	{
		var fits = BuilderCatalog.Find( id ) != null;
		if ( fits ) LimitBuilder( id, ref fits );
		return fits && OffersBuilder( id );
	}

	/// <summary>Furniture uses ordinary prop models. The one scripted entity is the Kestrel turret; Modules/Turrets says who may place it.</summary>
	internal const string Turret = "turret/kestrel.sent";

	internal static bool IsTurret( string path ) =>
		string.Equals( path?.Replace( '\\', '/' ).TrimStart( '/' ), Turret, System.StringComparison.OrdinalIgnoreCase );

	public static bool AllowsEntity( ScriptedEntity entity ) => entity is not null && Allows( "entity", entity.ResourcePath );

	private static bool ContainsProp( SpawnlistResource list, string ident ) =>
		list.Items?.Any( item => item?.Kind == SpawnlistItemKind.Item && item.GetIdent() == ident ) == true;

	// Host rechecks the loaded model before placement: it must have real bounds, none longer than MaxSide.
	internal static bool FitsProp( string path, Vector3 size ) =>
		size.x is > 0 and <= MaxSide && size.y is > 0 and <= MaxSide && size.z is > 0 and <= MaxSide;

	public static bool Allows( string ident )
	{
		if ( string.IsNullOrWhiteSpace( ident ) || !ident.Contains( ':' ) ) return false;
		var (kind, path, source) = SpawnlistItem.ParseIdent( ident );
		return Allows( kind, path, source );
	}

	public static bool Allows( string kind, string path, string source = null )
	{
		if ( source is not (null or "local") || string.IsNullOrWhiteSpace( path ) ) return false;
		switch ( kind )
		{
			case "prop":
				if ( VehiclePart( path ) ) return false;
				var ident = "prop:" + path;
				return Sets().Any( list => ContainsProp( list, ident ) ) && DrnSpawnHooks.Allows( kind, path );
			case "builder":
				var parts = path.Split( '|', 2 );
				return OffersBuilder( parts[0] ) && DrnMaterialPolicy.Allows( parts.Length == 2 ? parts[1] : BuilderCatalog.DefaultMaterial );
			case "entity":
				return IsTurret( path ) && DrnSpawnHooks.Allows( kind, path.ToLowerInvariant() );
			default:
				return false;
		}
	}
}
