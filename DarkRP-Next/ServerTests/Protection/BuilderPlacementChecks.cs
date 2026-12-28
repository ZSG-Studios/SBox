global using BuilderShapeKey = Sandbox.BuilderShapeKey;
using DarkRPNext;

internal static class BuilderMaterials
{
	internal static Material LoadLocal( string material ) => null;
}
#if !ENGINE
internal sealed class Surface { }
#endif

// Only the parameterless box definition is needed for production key round trips.
public static class BuilderCatalog
{
	public const float Unit = 1;
	public enum Shape { Box }
	public sealed record Piece( string Id, Shape Kind = Shape.Box, float Angle = 0 )
	{
		public Vector3 Size => Vector3.One;
	}
	internal static readonly Piece Block = new( "qa.block" );
	internal static Piece Find( string id ) => id == Block.Id ? Block : null;
	internal static string TitleOf( Shape shape ) => shape.ToString();
}
internal static class BuilderGeometry
{
	internal static Vector3 GetSize( BuilderShapeKey key ) => key.Size;
}
internal sealed class BuilderShapes
{
	internal const int MaxParameters = 8;
	internal static BuilderShapes Get( BuilderCatalog.Shape shape ) => shape == BuilderCatalog.Shape.Box ? new() : null;
	internal int IndexOf( string name ) => -1;
	internal BuilderShapes[] Parameters => [];
	internal Func<BuilderShapeKey,BuilderShapeKey?> Validate => null;
	internal bool TryNormalize( float input, out float value ) => throw new NotSupportedException();
	internal static string Format( BuilderShapeKey key ) => null;
	internal static bool TryParse( BuilderShapes definition, string text, Span<float> values ) => text == null;
}
internal static class BuilderPolicy
{
	internal static bool Allowed = true;
	internal static bool CanBuild( Connection actor ) => Allowed;
}
internal static class BuilderModelCache
{
	internal static Model Resolved { get; set; }
	internal static bool TryGet( BuilderShapeKey key, out Model model ) => (model = Resolved) != null;
}
public partial class BuilderProp
{
	internal string PieceId { get; set; }
	internal BuilderShapeKey? BuiltKey { get; set; }
	internal BuilderShapeKey? Recipe { get; set; }
	internal bool TryGetKey( out BuilderShapeKey key ) { key = Recipe.GetValueOrDefault(); return Recipe.HasValue; }
	internal ModelRenderer Renderer { get; set; }
	internal ModelCollider Collider { get; set; }
}
#if !ENGINE
internal sealed class Material { internal bool IsError { get; set; } }

// BuildingModels.TryPrepareProcedural (BuildingModels.Procedural.Server.cs): the preflight and staged-root validation
// for a player's procedural block. Block placement itself (SpawnBuilder, SpawnProcedural, CreateProcedural,
// ConfigureBlock) went with the Sandbox restore; those checks are retired (Docs/QA/CityHelpRetirement.md).
internal static class BuilderPlacementChecks
{
	internal static void Run( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new();
		var owner = new Connection( 1470 );
		var admin = new Connection( 1471 ) { IsHost = true };
		Connection.All.Add( owner );
		var player = new Player { Owner = owner, GameObject = new() { Scene = scene } };
		Application.IsDedicatedServer = true;
		_ = new BuildLedger( scene );
		_ = new LimitsSystem( scene );
		var policy = new BuildingModels( scene );
		var path = BuildingModelConfig.Path;
		Sandbox.FileSystem.Data[path] = "{}";
		((ISceneStartup)policy).OnHostInitialize();
		BuilderModelCache.Resolved = Model.Load( "models/chair.vmdl" );
		Player.Current = player;

		var pose = new Transform( default, Rotation.Identity );
		var key = new BuilderShapeKey( BuilderCatalog.Shape.Box, 16, 32, 48, true );
		bool Prepare( BuilderShapeKey shape, Transform transform, string id = null ) =>
			BuildingModels.TryPrepareProcedural( player, owner, shape, id, transform, out _ );
		check( Prepare( BuilderShapeKey.For( BuilderCatalog.Block ), pose, BuilderCatalog.Block.Id )
			&& !Prepare( key, pose, BuilderCatalog.Block.Id ), "catalog recipe must match exactly" );
		check( !Prepare( key with { Fit = false }, pose ) && !Prepare( key with { X = 15 }, pose )
			&& !Prepare( key with { Y = 131073 }, pose ) && !Prepare( key with { P7 = 1 }, pose )
			&& !Prepare( key with { Shape = (BuilderCatalog.Shape)99 }, pose ), "only canonical custom keys round trip" );
		check( !Prepare( key, pose with { Position = new(float.NaN,0,0) } )
			&& !Prepare( key, pose with { Rotation = default } )
			&& !Prepare( key, pose with { Scale = new(1,0,1) } ), "invalid procedural transforms denied" );
		check( !BuildingModels.TryPrepareProcedural( player, admin, key, null, pose, out _ ), "preflight requires the player's own connection" );
		check( BuildingModels.TryPrepareProcedural( player, owner, key, null, pose, out var valid ),
			"valid custom shape preflight" );

		// A staged block as Sandbox's BuilderProp leaves it: one root, the recipe it was built from, owned by the placer.
		var root = new GameObject { Scene = scene };
		var block = new BuilderProp { GameObject = root, BuiltKey = key, Recipe = key,
			Renderer = new ModelRenderer { GameObject = root, Model = BuilderModelCache.Resolved },
			Collider = new ModelCollider { GameObject = root, Model = BuilderModelCache.Resolved } };
		root.WorldTransform = pose;
		root.Components.Add( block );
		Ownable.Set( root, owner );
		check( valid([root]) && !valid([]) && !valid([root,root]), "exactly one staged procedural root" );
		block.Recipe = key with { Z = 32 };
		check( !valid([root]), "changed serialized recipe denied despite same built key" );
		block.Recipe = key;
		block.Collider.Model = null;
		check( !valid([root]), "changed collider model denied" );
		block.Collider.Model = BuilderModelCache.Resolved;
		root.Children.Add( new() { Scene = scene, Parent = root } );
		check( !valid([root]), "extra procedural hierarchy denied" );
		root.Children.Clear();
		Player.Current = null;
		check( !valid([root]), "lost player binding cancels validation" );
		Player.Current = player;
		check( valid([root]), "restored recipe and player still current" );
		BuildingModels.ReloadCommand( admin );
		check( !valid([root]), "reload invalidates earlier procedural preflight" );
		root.Destroy();

		Player.Current = null;
		Sandbox.FileSystem.Data.Remove( path );
		policy.Dispose();
		Connection.All.Remove( owner );
		Application.IsDedicatedServer = false;
	}
}
#endif
