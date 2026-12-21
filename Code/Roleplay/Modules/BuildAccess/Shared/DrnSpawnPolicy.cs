using Sandbox;

namespace DarkRPNext;

/// <summary>Shared Q catalogue. Keep decisions deterministic on both peers. Unknown kinds,
/// including weapons, workshop packages and mounted prefabs, are closed by default.</summary>
public static class DrnSpawnPolicy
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

	private static readonly string[] SetPaths =
	{
		"spawnlists/sandbox/steel_structures.spawn",
		"spawnlists/sandbox/gears.spawn",
		"spawnlists/sandbox/wheels.spawn",
		"spawnlists/sandbox/robotics.spawn",
	};

	private static readonly HashSet<string> EntityAllowlist = new( StringComparer.OrdinalIgnoreCase )
	{
		"entities/sents/chairs/car-seat.sent",
		"entities/sents/chairs/dentist-chair.sent",
		"entities/sents/chairs/kickstool.sent",
		"entities/sents/chairs/ladder.sent",
		"entities/sents/chairs/office-chair.sent",
		"entities/sents/chairs/plastic-chair.sent",
		"entities/sents/chairs/toilet.sent",
		"entities/sents/chairs/trolley.sent",
		"entities/sents/chairs/wooden-chair.sent",
		"entities/sents/lights/bulblight.sent",
		"entities/sents/lights/spotlight.sent",
		"entities/sents/tv/tv.sent",
	};

	internal static IEnumerable<SpawnlistResource> Sets() =>
		SetPaths.Select( path => ResourceLibrary.Get<SpawnlistResource>( path ) ).Where( list => list != null && !list.IsRemote );

	public static bool AllowsBuilder( string id ) => BuilderCatalog.Find( id ) != null && DrnSpawnHooks.Allows( "builder", id );

	public static bool AllowsEntity( ScriptedEntity entity ) =>
		entity != null && !entity.Developer && !entity.IsRemote && entity.IsMountAvailable &&
		!string.IsNullOrWhiteSpace( entity.ResourcePath ) && EntityAllowlist.Contains( entity.ResourcePath ) &&
		DrnSpawnHooks.Allows( "entity", entity.ResourcePath.ToLowerInvariant() );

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
				var ident = "prop:" + path;
				return Sets().Any( list => list.Items?.Any( item =>
					item?.Kind == SpawnlistItemKind.Item && item.GetIdent() == ident ) == true ) && DrnSpawnHooks.Allows( kind, path );
			case "sent":
			case "entity":
				return EntityAllowlist.Contains( path ) && AllowsEntity( ResourceLibrary.Get<ScriptedEntity>( path ) );
			case "builder":
				var parts = path.Split( '|', 2 );
				return AllowsBuilder( parts[0] ) && DrnMaterialPolicy.Allows( parts.Length == 2 ? parts[1] : BuilderCatalog.DefaultMaterial );
			default:
				return false;
		}
	}
}
