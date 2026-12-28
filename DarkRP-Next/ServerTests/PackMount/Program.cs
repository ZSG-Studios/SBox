using DarkRPNext;
using Sandbox;

var checks = 0;
return GuardedRunner.Run( () =>
{
	void Check( bool pass, string label ) { checks++; if ( !pass ) throw new Exception( label ); }

	// What every catalogue does with its mounted resources.
	(bool Loaded, string Error) Load()
	{
		var items = AddonReplacements.Apply( "job", new[] { "city.baker" }, x => x, _ => null, out var error );
		return (items is not null, error);
	}
	void Mount( params (string Id, string[] Needs)[] packs )
	{
		ResourceLibrary.Packs.Clear();
		foreach ( var (id, needs) in packs ) ResourceLibrary.Packs.Add( new PackResource { PackId = id, Dependencies = needs } );
	}
	void Refused( string words, string label )
	{
		var (loaded, error) = Load();
		Check( !loaded && error is not null && error.StartsWith( "Addon packs: " ) && error.Contains( words ), $"{label}: {error}" );
	}

	Mount();
	Check( Load() is (true, null), "no declarations changes nothing" );
	Mount( ("city.signs", null), ("city.vendor", new[] { "city.goods" }), ("city.goods", Array.Empty<string>()) );
	Check( Load() is (true, null), "a satisfied set loads, and a missing list means no needs" );
	Mount( ("city.a", new[] { "city.b" }), ("city.b", new[] { "city.c" }), ("city.c", new[] { "city.a" }) );
	Refused( "Dependency cycle", "a three-pack cycle is refused" );
	Mount( ("city.a", new[] { "city.a" }) );
	Refused( "depends on itself", "a self dependency is refused" );
	Mount( ("city.vendor", new[] { "city.goods" }) );
	Refused( "Missing dependency city.goods", "an unmounted prerequisite is refused" );
	Mount( ("city.a", null), ("city.a", null) );
	Refused( "Duplicate pack ID", "two packs with one ID are refused" );
	Mount( ("Bad", null) );
	Refused( "Invalid pack ID", "a malformed ID is refused" );
	ResourceLibrary.Packs.Clear();
	ResourceLibrary.Packs.Add( new PackResource { PackId = "city.a", SchemaVersion = 2 } );
	Refused( "Unsupported schema", "an unknown version is refused" );
	Mount( ("city.a", null) );
	Check( Load() is (true, null), "removing the fault loads again" );

	Console.WriteLine( $"Mounted pack checks passed: {checks} checks." );
} );

namespace Sandbox
{
	[Flags] public enum AssetTypeFlags { None, NoEmbedding }
	[AttributeUsage( AttributeTargets.Class )]
	public sealed class AssetTypeAttribute : Attribute
	{
		public string Name { get; set; }
		public string Extension { get; set; }
		public AssetTypeFlags Flags { get; set; }
	}
	public class GameResource { }
	public static class ResourceLibrary
	{
		public static readonly List<DarkRPNext.PackResource> Packs = new();
		public static IEnumerable<T> GetAll<T>() => Packs.OfType<T>();
	}
}

namespace DarkRPNext
{
	// The owner's approval file is not part of this suite.
	public static partial class AddonReplacements
	{
		internal static HashSet<string> LoadApprovals( out string error ) { error = null; return new(); }
	}
}
