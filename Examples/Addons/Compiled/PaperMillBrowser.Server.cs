#if SERVER
namespace CityExamples
{
	using System.Collections.Generic;
	using DarkRPNext;
	using DarkRPNext.Api;
	using Sandbox;

	/// <summary>Replace the complete plain-text listing on every read, including empty results.</summary>
	internal static class PaperMillBrowser
	{
		internal static string RenderCurrent( Scene scene ) =>
			Rp.Server.TryGetApprovedProducts( scene, out var products ) ? Render( products ) : string.Empty;

		internal static string Render( ProductCatalog products )
		{
			if ( !VendorCatalog.TryGet( products, "papermillvendor.canal", out var vendor ) )
				return string.Empty;

			var lines = new List<string> { vendor.DisplayName };
			foreach ( var id in vendor.ProductIds )
			{
				if ( products.Resolve( id ).Definition is not { } product ) return string.Empty;
				lines.Add( $"{product.DisplayName} ({id})" );
			}

			return string.Join( "\n", lines );
		}
	}
}
#endif
