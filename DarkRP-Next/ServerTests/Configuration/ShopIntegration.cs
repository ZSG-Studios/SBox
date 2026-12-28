using DarkRPNext;
using Sandbox;
using System.Text.Json;

internal static class ShopIntegration
{
	internal static void Run( Action<bool, string> check )
	{
		var data = FileSystem.Data;
		var catalog = new ShopCatalog();
		var writes = data.Writes;
		var settings = RpConfig.Current;
		const string path = "darkrp/shop-prices.json";
		var example = File.ReadAllText( Path.Combine( "Docs", "Configuration", "shop-prices.example.json" ) );

		ProductResource ReadProduct( string name ) => JsonSerializer.Deserialize<ProductResource>(
			File.ReadAllText( Path.Combine( "Examples", "Addons", "PaperMill", "Assets", "papermill", "products", name + ".drngood" ) ) );
		var book = ReadProduct( "notebook" );
		var card = ReadProduct( "postcard" );
		bool Denied( string id ) => !catalog.TryGet( id, out var product, out var price )
			&& product == default && price == default;
		bool Listed( ProductResource item, int cost, int limit ) =>
			catalog.TryGet( item.ProductId, out var product, out var price )
			&& product == new ProductDefinition( item.SchemaVersion, item.ProductId, item.DisplayName, item.Description )
			&& price == new ShopPrice( cost, limit );

		ResourceLibrary.Mounted = new[] { card, book };
		data.Files.Remove( path );
		check( Denied( book.ProductId ) && !catalog.TryRefresh( out _ ) && Denied( book.ProductId ), "cold catalog denies missing file" );
		data.Files[path] = example;
		int discoveries = ResourceLibrary.Discoveries;
		check( catalog.TryRefresh( out var error ) && error is null && ResourceLibrary.Discoveries == discoveries + 1,
			"real shop refresh discovers mounted products" );
		check( Listed( book, 25, 8 ) && Listed( card, 5, 50 ), "PaperMill definitions paired with example prices" );
		check( Denied( null ) && Denied( "PAPERMILL.NOTEBOOK" ) && Denied( "other.product" ), "exact shop lookup" );
		check( !new ShopCatalog().TryGet( book.ProductId, out _, out _ ), "separate scene starts empty" );

		var revised = new ProductResource {
			SchemaVersion = 1, ProductId = book.ProductId, DisplayName = "Revised notebook", Description = "New edition."
		};
		const string revisedPrices = """
			{"papermill.notebook":{"Cost":47,"StockLimit":2},"papermill.postcard":{"Cost":9,"StockLimit":12}}
			""";
		void RejectAndRetain( string reason )
		{
			check( !catalog.TryRefresh( out var rejection ) && !string.IsNullOrWhiteSpace( rejection ), reason );
			check( Listed( book, 25, 8 ) && Listed( card, 5, 50 ), $"retained metadata and price pair after {reason}" );
		}

		ResourceLibrary.Mounted = new[] { revised, card };
		data.Files[path] = """{"papermill.notebook":{"Cost":47,"StockLimit":2},"papermill.postcard":{"Cost":0,"StockLimit":12}}""";
		RejectAndRetain( "invalid second price" );
		data.Files.Remove( path );
		RejectAndRetain( "removed price file" );
		data.Files[path] = revisedPrices;
		data.FailPath = path;
		RejectAndRetain( "storage failure" );
		data.FailPath = null;

		ResourceLibrary.Mounted = new[] { revised };
		RejectAndRetain( "missing mounted definition" );
		ResourceLibrary.Mounted = new[] { revised, card, book };
		RejectAndRetain( "duplicate product" );
		ResourceLibrary.Mounted = null;
		RejectAndRetain( "unavailable discovery" );
		IEnumerable<GameResource> InterruptedMount()
		{
			yield return revised;
			throw new IOException( "Mount interrupted" );
		}
		ResourceLibrary.Mounted = InterruptedMount();
		RejectAndRetain( "mount enumeration exception" );
		ResourceLibrary.Mounted = new[] { revised, card, new ProductResource {
			SchemaVersion = 2, ProductId = "paper.invalid", DisplayName = "Paper", Description = "Unsupported."
		} };
		RejectAndRetain( "invalid unlisted resource" );
		data.Files[path] = "{}";
		RejectAndRetain( "invalid discovery while clearing listings" );

		ResourceLibrary.Mounted = new[] { revised, card };
		data.Files[path] = revisedPrices;
		check( catalog.TryRefresh( out _ ) && Listed( revised, 47, 2 ) && Listed( card, 9, 12 ),
			"corrected refresh replaces both snapshots together" );
		data.Files[path] = """{"papermill.notebook":{"Cost":47,"StockLimit":0}}""";
		check( catalog.TryRefresh( out _ ), "valid zero limit and removed listing" );
		check( Denied( revised.ProductId ), "zero stock returns neither metadata nor price" );
		check( Denied( card.ProductId ), "removed listing denied despite mounted definition" );
		data.Files[path] = example;
		ResourceLibrary.Mounted = new[] { book, card };
		check( catalog.TryRefresh( out _ ) && Listed( book, 25, 8 ) && Listed( card, 5, 50 ), "restore original pair" );
		data.Files[path] = "{}";
		check( catalog.TryRefresh( out _ ) && Denied( book.ProductId ) && Denied( card.ProductId ),
			"empty object clears active approvals" );

		ResourceLibrary.Mounted = Array.Empty<GameResource>();
		check( data.Writes == writes && RpConfig.Current == settings, "shop integration never writes operator settings" );
	}
}

internal sealed class InventoryJournalDouble : ProfileJournal
{
	protected override IEnumerable<string> Files( string directory ) =>
		FileSystem.Data.Files.Keys.Where( key => key.StartsWith( directory + "/", StringComparison.Ordinal ) )
			.Select( key => key.Substring( directory.Length + 1 ) );
	protected override string Read( string path ) => FileSystem.Data.ReadAllText( path );
	protected override void Create( string path, byte[] contents ) =>
		FileSystem.Data.Files.Add( path, System.Text.Encoding.UTF8.GetString( contents ) );
}
