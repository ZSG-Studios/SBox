// R-15: a cash drop wears the cash bundle model, sized by it, and falls back to a box only if the model fails to load.
// How it looks in the world is not covered (run-qa already loads the model in the editor).
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}
	static string Repo( [System.Runtime.CompilerServices.CallerFilePath] string here = "" ) => Path.GetFullPath( Path.Combine( Path.GetDirectoryName( here ), "..", ".." ) );
	var assets = Path.Combine( Repo(), "Assets" );

	var drop = DrnCashDrop.Create( new Scene(), default, 50, 1 );
	var model = drop.GameObject.Get<ModelRenderer>().Model;
	Check( model.Path == "models/drn/cash/cash_bundle.vmdl", "the dropped cash wears the cash bundle" );
	Check( drop.GameObject.Get<BoxCollider>().Scale.X == 9, "its collision is the model's own size" );
	Check( drop.Amount == 50, "and it carries the amount" );

	Model.Broken = true;
	drop = DrnCashDrop.Create( new Scene(), default, 50, 1 );
	Check( drop.GameObject.Get<ModelRenderer>().Model.Path == "models/dev/box.vmdl", "a model that fails to load falls back to a box" );

	var source = File.ReadAllText( Path.Combine( assets, "models/drn/cash/cash_bundle.vmdl" ) );
	Check( source.Contains( "models/drn/cash/cash_bundle.obj" ) && File.Exists( Path.Combine( assets, "models/drn/cash/cash_bundle.obj" ) ), "the model's mesh exists" );
	Check( new FileInfo( Path.Combine( assets, "models/drn/cash/cash_bundle.vmdl_c" ) ) is { Exists: true, Length: > 0 }, "and it is compiled" );
	Check( File.ReadAllText( Path.Combine( Repo(), "Code/Roleplay/Modules/Banking/Server/GameManager.Banking.Server.cs" ) )
		.Contains( "DrnCashDrop.Create( Scene, player.WorldPosition, share," ), "the death drop is made this way (read from source)" );

	Console.WriteLine( $"CashModel: {passed} checks passed" );
} );

public sealed partial class DrnCashDrop
{
	public GameObject GameObject;
	public CashDropClaim Claim;
	public int Amount;
	public long Source;
}
public sealed class CashDropClaim( int amount ) { public int Amount = amount; }
public static class Networking { public static bool IsHost => true; }
public static class DrnWorldPickups { public const string PickupTag = "pickup"; }
public record struct Vector3( float X, float Y, float Z )
{
	public static Vector3 Up => new( 0, 0, 1 );
	public static Vector3 Down => new( 0, 0, -1 );
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.X + b.X, a.Y + b.Y, a.Z + b.Z );
	public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.X - b.X, a.Y - b.Y, a.Z - b.Z );
	public static Vector3 operator *( Vector3 a, float s ) => new( a.X * s, a.Y * s, a.Z * s );
}
public struct Rotation { public static Rotation FromYaw( float yaw ) => default; }
public struct Color { public Color( float r, float g, float b ) { } }
public static class Game { public static class Random { public static float Float( float a, float b ) => a; } }
public record struct BBox( Vector3 Size, Vector3 Center );
public sealed class Model
{
	public static bool Broken;
	public string Path;
	public bool IsError;
	public BBox Bounds => new( new( 9, 10, 3.4f ), default );
	public static Model Load( string path ) => new() { Path = path, IsError = Broken && path.Contains( "cash" ) };
}
public sealed class ModelRenderer { public Model Model; public Color Tint; }
public sealed class BoxCollider { public Vector3 Scale, Center; }
[Flags] public enum GameObjectFlags { NotSaved = 1 }
public sealed class Components( GameObject owner )
{
	public T Create<T>() where T : new()
	{
		var made = new T();
		owner.Made.Add( made );
		if ( made is DrnCashDrop drop ) drop.GameObject = owner;
		return made;
	}
}
public sealed class GameObject
{
	public List<object> Made = new();
	public string Name;
	public GameObjectFlags Flags;
	public Vector3 WorldPosition, LocalScale;
	public Rotation WorldRotation;
	public Components Components => new( this );
	public T Get<T>() => Made.OfType<T>().First();
}
public sealed class Scene
{
	public Trace Trace = new();
	public GameObject CreateObject( bool enabled ) => new();
}
public sealed class Trace
{
	public Trace Ray( Vector3 from, Vector3 to ) => this;
	public Trace WithoutTags( params string[] tags ) => this;
	public (bool Hit, Vector3 HitPosition) Run() => (false, default);
}
