// Stand-ins for what the spawn policy and the flat Props sidebar touch. The Steel list is read from the real file.
global using Sandbox;
using System.Text.Json;

namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z )
	{
		public static Vector3 operator *( Vector3 v, float s ) => new( v.x * s, v.y * s, v.z * s );
	}
	public sealed record ScriptedEntity( string ResourcePath );
	internal static class ResourceLibrary
	{
		internal const string Decor = "models/sbox/home/wooden_chair/wooden_chair.vmdl";
		internal static T Get<T>( string path ) where T : class =>
			path == "spawnlists/sandbox/steel_structures.spawn" ? new SpawnlistResource( path, false, SteelList.Read( "copy.spawn" ).ToArray() ) as T :
			path == "spawnlists/drn/decor.spawn" ? new SpawnlistResource( path, false, [new SpawnlistItem( SpawnlistItemKind.Item, "prop:" + Decor, null )] ) as T : null;
	}
	internal static class SteelList
	{
		internal static IEnumerable<SpawnlistItem> Read( string file )
		{
			using var json = JsonDocument.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, file ) ) );
			return json.RootElement.GetProperty( "Items" ).EnumerateArray().Select( e => new SpawnlistItem(
				e.GetProperty( "Kind" ).GetString() == "Item" ? SpawnlistItemKind.Item : SpawnlistItemKind.Title,
				e.GetProperty( "Ident" ).GetString(), e.GetProperty( "Title" ).GetString() ) ).ToList();
		}
	}
	internal sealed record SpawnlistResource( string ResourcePath, bool IsRemote, SpawnlistItem[] Items );
	internal enum SpawnlistItemKind { Item, Title }
	internal sealed record SpawnlistItem( SpawnlistItemKind Kind, string Ident, string Title )
	{
		internal string GetIdent() => Ident;
		internal static (string, string, string) ParseIdent( string ident ) =>
			(ident[..ident.IndexOf( ':' )], ident[(ident.IndexOf( ':' ) + 1)..], null);
	}
	internal sealed record TypeDescription( bool IsAbstract, string ClassName, Type TargetType );
	internal sealed class ToolMode { }
	internal static class Game
	{
		internal static class TypeLibrary
		{
			internal static IEnumerable<TypeDescription> GetTypes<T>() => [];
		}
	}
	public static class BuilderCatalog
	{
		public static readonly string[] Categories = ["Cubes", "Plates", "Triangles", "Tubes", "Misc"];
		public const string DefaultMaterial = "";
		// Cubes of the real catalogue, in its units of 96.
		public const float Unit = 96;
		public sealed record Piece( string Id, Vector3 Size );
		public static Piece Find( string id ) => id switch
		{
			"1x1x1" => new( id, new Vector3( 1, 1, 1 ) ), "4x4x4" => new( id, new Vector3( 4, 4, 4 ) ),
			"8x8x8" => new( id, new Vector3( 8, 8, 8 ) ), "plate1x8a" => new( id, new Vector3( 1, 8, 0.0625f ) ), _ => null
		};
	}
	public class SpawnMenuOption
	{
		public string Key, Name;
		public SpawnMenuOption Parent;
		public readonly List<SpawnMenuOption> Children = new();
	}
}

namespace Sandbox.UI
{
	public class TreeView<T>
	{
		public List<T> Roots = new();
		public int Refreshes;
		public void Refresh() => Refreshes++;
	}
}

namespace DarkRPNext
{
	internal static class DrnMaterialPolicy { internal static bool Allows( string path ) => true; }
	internal static class DrnSpawnHooks { internal static bool Allows( string kind, string path ) => true; }
	internal static class DrnToolPolicy { internal static bool Allows( string tool ) => false; }
}

// Sandbox's Props page, as far as the reshaping sees it.
public partial class PropsPage : PropsPageBase
{
	internal void Built( bool firstTime = true ) => OnAfterTreeRender( firstTime );
}
public class PropsPageBase
{
	internal List<object> Descendants = new();
	protected virtual void OnAfterTreeRender( bool firstTime ) { }
}
