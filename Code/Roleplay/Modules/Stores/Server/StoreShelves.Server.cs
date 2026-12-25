using System.Text.Json;
using System.Text.Json.Nodes;
using DarkRPNext;

/// <summary>
/// Shelves staff placed, per map: runtime data in <c>drn_store_shelves/&lt;map&gt;.json</c> (site id → shelves), kept out of
/// the server owner's <c>darkrp/stores/&lt;map&gt;.json</c>. The first load on a map without this file migrates the
/// shelves the store file still lists, once; after that this file alone decides.
/// </summary>
public static class StoreShelfBook
{
	public const string Root = "drn_store_shelves";

	public static string PathFor( string map ) => $"{Root}/{map}.json";

	/// <summary>The map's shelves by site id, or null when the file is missing (<paramref name="error"/> null) or unreadable.</summary>
	public static Dictionary<string, IReadOnlyList<StoreShelfSpec>> Load( string map, out string error )
	{
		error = null;
		var path = PathFor( map );
		try
		{
			if ( !FileSystem.Data.FileExists( path ) ) return null;
			return Parse( FileSystem.Data.ReadAllText( path ) ?? "", out error );
		}
		catch ( Exception ex )
		{
			error = ex.Message;
			return null;
		}
	}

	public static Dictionary<string, IReadOnlyList<StoreShelfSpec>> Parse( string json, out string error )
	{
		error = "the file is an object of site id to a list of { Product, Position [x, y, z], Yaw }";
		try
		{
			if ( JsonNode.Parse( json ) is not JsonObject root ) return null;
			var book = new Dictionary<string, IReadOnlyList<StoreShelfSpec>>( StringComparer.Ordinal );
			foreach ( var (site, node) in root )
			{
				if ( !AddonMetadata.ValidId( site ) || node is not JsonArray list || list.Count > StoreSites.MaxShelves ) return null;
				var shelves = new List<StoreShelfSpec>();
				foreach ( var item in list )
				{
					if ( item is not JsonObject o || o["Position"] is not JsonArray p || p.Count != 3 ) return null;
					var product = o["Product"]?.GetValue<string>();
					var at = new Vector3( p[0].GetValue<float>(), p[1].GetValue<float>(), p[2].GetValue<float>() );
					var yaw = o["Yaw"] is { } y ? y.GetValue<float>() : 0f;
					if ( !AddonMetadata.ValidId( product ) || !float.IsFinite( at.x ) || !float.IsFinite( at.y ) || !float.IsFinite( at.z )
						|| !float.IsFinite( yaw ) ) return null;
					shelves.Add( new StoreShelfSpec( product, at, yaw ) );
				}
				if ( shelves.Count > 0 ) book[site] = shelves;
			}
			error = null;
			return book;
		}
		catch ( Exception ex ) when ( ex is JsonException or InvalidOperationException or FormatException )
		{
			error = ex.Message;
			return null;
		}
	}

	public static string Write( IReadOnlyDictionary<string, IReadOnlyList<StoreShelfSpec>> book )
	{
		var root = new JsonObject();
		foreach ( var (site, shelves) in book.OrderBy( x => x.Key, StringComparer.Ordinal ) )
		{
			if ( shelves is not { Count: > 0 } ) continue;
			root[site] = new JsonArray( shelves.Select( s => (JsonNode)new JsonObject
			{
				["Product"] = s.Product,
				["Position"] = new JsonArray( MathF.Round( s.Position.x, 1 ), MathF.Round( s.Position.y, 1 ), MathF.Round( s.Position.z, 1 ) ),
				["Yaw"] = MathF.Round( s.Yaw, 1 ),
			} ).ToArray() );
		}
		return root.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );
	}

	public static bool Save( string map, IReadOnlyDictionary<string, IReadOnlyList<StoreShelfSpec>> book, out string error )
	{
		error = null;
		try
		{
			FileSystem.Data.CreateDirectory( Root );
			FileSystem.Data.WriteAllText( PathFor( map ), Write( book ) );
			return true;
		}
		catch ( Exception ex )
		{
			error = ex.Message;
			return false;
		}
	}
}

public sealed partial class GameManager
{
	/// <summary>Puts the map's shelf book onto the store file's sites, migrating the file's shelves once when no book exists.
	/// Shelves further than staff range from their counter are dropped, as in the store file.</summary>
	private StoreMapConfig WithStoreShelves( string map, StoreMapConfig config )
	{
		if ( map is null || config is null ) return config;
		var book = StoreShelfBook.Load( map, out var error );
		if ( book is null && error is not null )
		{
			Log.Warning( $"[drn.stores] {StoreShelfBook.PathFor( map )} not used: {error}. Using the store file's shelves." );
			return config;
		}
		if ( book is null )
		{
			book = config.Sites.Where( s => s.Shelves is { Count: > 0 } ).ToDictionary( s => s.Id, s => s.Shelves, StringComparer.Ordinal );
			if ( book.Count == 0 ) return config;
			if ( !StoreShelfBook.Save( map, book, out var why ) )
			{
				Log.Warning( $"[drn.stores] shelves not moved to {StoreShelfBook.PathFor( map )}: {why}. Using the store file's shelves." );
				return config;
			}
			Log.Info( $"[drn.stores] moved {book.Values.Sum( x => x.Count )} shelves from {StoreSites.PathFor( map )} to {StoreShelfBook.PathFor( map )}" );
		}
		return config with
		{
			Sites = config.Sites.Select( s => s with
			{
				Shelves = book.TryGetValue( s.Id, out var shelves )
					? shelves.Where( x => x.Position.Distance( s.Position ) <= DrnStoreRules.StaffServeDistance ).Take( StoreSites.MaxShelves ).ToArray()
					: Array.Empty<StoreShelfSpec>()
			} ).ToArray()
		};
	}

	private void SaveStoreShelves( Connection caller, string siteId, IReadOnlyList<StoreShelfSpec> shelves, string done )
	{
		var book = storeConfig.Sites.Where( s => s.Shelves is { Count: > 0 } && s.Id != siteId )
			.ToDictionary( s => s.Id, s => s.Shelves, StringComparer.Ordinal );
		if ( shelves is { Count: > 0 } ) book[siteId] = shelves;
		if ( !StoreShelfBook.Save( storeMap, book, out var error ) )
		{
			Reply( caller, $"Could not save {StoreShelfBook.PathFor( storeMap )}: {error}" );
			return;
		}
		storeConfig = storeConfig with { Sites = storeConfig.Sites.Select( s => s.Id == siteId ? s with { Shelves = shelves } : s ).ToArray() };
		storeReload = true;
		Log.Info( $"[drn.stores] {caller.SteamId.Value}: {done}" );
		Reply( caller, done );
	}
}
