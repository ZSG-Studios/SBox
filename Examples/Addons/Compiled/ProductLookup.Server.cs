#if SERVER
namespace CityExamples
{
	using DarkRPNext;
	using DarkRPNext.Api;
	using Sandbox;

	/// <summary>Inspect an already validated saved ID in a caller-supplied snapshot. No profile access.</summary>
	internal static class ProductLookup
	{
		internal static string DescribeCurrent( Scene scene, string savedId ) =>
			Rp.Server.TryGetApprovedProducts( scene, out var products )
				? Describe( products, savedId )
				: "Catalog unavailable.";

		internal static string Describe( ProductCatalog catalog, string savedId )
		{
			if ( catalog is null ) return "Catalog unavailable.";

			var reference = catalog.Resolve( savedId );
			return reference.Definition is { } product
				? $"{reference.SavedId} — {product.DisplayName}"
				: $"{reference.SavedId} — unavailable";
		}
	}
}
#endif
