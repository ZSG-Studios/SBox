namespace Sandbox
{
	public class GameResource { }
	public static class FileSystem
	{
		public static class Data
		{
			public static bool FileExists( string path ) => false;
			public static string ReadAllText( string path ) => throw new System.IO.FileNotFoundException( path );
		}
	}
	public enum AssetTypeFlags { NoEmbedding }
	public class AssetTypeAttribute : System.Attribute { public string Name, Extension; public AssetTypeFlags Flags; }
	public static class ResourceLibrary
	{
		public static object Mounted;
		public static System.Collections.Generic.IEnumerable<T> GetAll<T>() => (System.Collections.Generic.IEnumerable<T>)Mounted;
	}
}
namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using Sandbox;

	public static class VendorChecks
	{
		public static void Run( string[] goods, string json )
		{
			const string id = "papermillvendor.canal";
			var options = new System.Text.Json.JsonSerializerOptions {
				UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
			};
			var sample = System.Text.Json.JsonSerializer.Deserialize<VendorResource>( json, options );
			var assets = goods.Select( text => System.Text.Json.JsonSerializer.Deserialize<ProductResource>( text, options ) ).ToArray();
			ProductCatalog Approved( params string[] ids )
			{
				ResourceLibrary.Mounted = assets;
				if ( !ProductCatalog.TryDiscover( Array.Empty<ProductDefinition>(), ids, out var products, out var error ) )
					throw new Exception( error );
				return products;
			}
			var ids = new[] { "papermill.postcard", "papermill.notebook" };
			var all = Approved( ids );
			var withdrawn = Approved( ids[1] );
			ResourceLibrary.Mounted = new[] { sample };
			if ( !VendorCatalog.TryGet( all, id, out var row ) || row.Id != id || row.DisplayName != "Canal Stationery Stall"
				|| !row.ProductIds.SequenceEqual( ids ) ) throw new Exception( "vendor display order" );
			var saved = row;
			void Miss( ProductCatalog products, string key, params VendorResource[] mounts )
			{
				row = saved;
				ResourceLibrary.Mounted = mounts;
				if ( VendorCatalog.TryGet( products, key, out row ) || row != default )
					throw new Exception( "stale or invalid vendor " + key );
			}
			Miss( null, id, sample );
			Miss( withdrawn, id, sample );
			Miss( all, id, sample, sample );
			Miss( all, id.ToUpperInvariant(), sample );
			Miss( all, "papermillvendor.unknown", sample );
			Miss( all, id, sample, new VendorResource { VendorId = "pack.other", DisplayName = "Other", ProductIds = [ids[0],ids[0]] } );
			Miss( all, id );
			sample.ProductIds[0] = "pack.changed";
			if ( !saved.ProductIds.SequenceEqual( ids ) ) throw new Exception( "vendor snapshot aliases resource" );
			try { ((IList<string>)saved.ProductIds).Clear(); throw new Exception( "writable vendor" ); }
			catch ( NotSupportedException ) { }
			ResourceLibrary.Mounted = new[] { new VendorResource { VendorId = id, DisplayName = "New stall", ProductIds = [ids[1]] } };
			if ( !VendorCatalog.TryGet( withdrawn, id, out row ) || row.DisplayName != "New stall" || row.ProductIds.Single() != ids[1] )
				throw new Exception( "same-ID vendor replacement" );
			ResourceLibrary.Mounted = Array.Empty<VendorResource>();
		}
	}
}
