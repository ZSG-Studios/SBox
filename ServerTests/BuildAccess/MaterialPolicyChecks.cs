// U3-06: the real DrnMaterialPolicy (the rule both the picker and the host use) against a stand-in mounted file system.
using DarkRPNext;

static class MaterialPolicyChecks
{
	internal static void Run( Action<bool, string> check )
	{
		FileSystem.Mounted.Files.UnionWith( new[]
		{
			"materials/brick/wall.vmat_c", "materials/wood/oak.vmat", "materials/dev/reflectivity.vmat_c", "materials/ui/panel.vmat_c",
			"materials/decals/blood.vmat_c", "materials/brick/wall_helper.vmat_c", "materials/error.vmat_c", "materials/cloud/thing.vmat_c",
		} );
		Cloud.Packaged.Add( "materials/cloud/thing.vmat" );

		check( DrnMaterialPolicy.Allows( "materials/brick/wall.vmat" ) && DrnMaterialPolicy.Allows( "materials/wood/oak.vmat" ),
			"U3-06: a mounted local material is approved, compiled or not" );
		check( DrnMaterialPolicy.Allows( "  \\materials\\brick\\wall.vmat " ) && DrnMaterialPolicy.Allows( "MATERIALS/Brick/Wall.vmat" ),
			"U3-06: spacing, slashes and case do not change the verdict" );
		check( DrnMaterialPolicy.Allows( RopeLook.Presets[0] ) && DrnMaterialPolicy.Allows( BuilderCatalog.DefaultMaterial ),
			"U3-06: the rope looks and the builder default are approved" );
		foreach ( var refused in new[]
		{
			null, "", "   ", "materials/brick/missing.vmat", "materials/brick/wall.png", "facepunch.somematerial",
			"materials/dev/reflectivity.vmat", "materials/ui/panel.vmat", "materials/decals/blood.vmat", "materials/brick/wall_helper.vmat",
			"materials/error.vmat", "materials/cloud/thing.vmat", "materials/brick/../dev/reflectivity.vmat", "C:/materials/brick/wall.vmat",
			"materials/brick/wall.vmat?x", "materials/brick/" + new string( 'a', 260 ) + ".vmat",
		} )
			check( !DrnMaterialPolicy.Allows( refused ), $"U3-06: refused: {refused ?? "(null)"}" );
		check( DrnMaterialPolicy.Allows( (Material)null ) && DrnMaterialPolicy.Allows( new Material { ResourcePath = "materials/brick/wall.vmat" } )
			&& !DrnMaterialPolicy.Allows( new Material { ResourcePath = "" } )
			&& !DrnMaterialPolicy.Allows( new Material { ResourcePath = "materials/cloud/thing.vmat" } ),
			"U3-06: a reset passes; a material with no path or from a package does not" );
	}
}

public sealed class Material { public string ResourcePath { get; set; } }

public static class FileSystem
{
	public static MountedFiles Mounted { get; } = new();
	public sealed class MountedFiles
	{
		public HashSet<string> Files { get; } = new( StringComparer.OrdinalIgnoreCase );
		public bool FileExists( string path ) => Files.Contains( path );
		public IEnumerable<string> FindFile( string folder, string pattern, bool recursive ) => [];
	}
}

public static class Cloud
{
	public static HashSet<string> Packaged { get; } = new( StringComparer.OrdinalIgnoreCase );
	public static object ResolvePrimaryAsset( string path ) => Packaged.Contains( path ) ? new object() : null;
}

public static class RopeLook { public static string[] Presets { get; } = ["materials/default/rope.vmat"]; }
public static class BuilderCatalog { public const string DefaultMaterial = "materials/default/builder.vmat"; }
public static class Log { public static void Warning( string message ) { } }
