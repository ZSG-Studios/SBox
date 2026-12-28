using Sandbox;

namespace DarkRPNext;

internal sealed partial class ShopCatalog
{
	private const string VendorUnavailable = "Vendor unavailable.";

	private delegate bool ResolveVendor( ProductCatalog products, out VendorDefinition vendor );

	internal string BrowseVendor( string vendorId, int page ) =>
		AddonMetadata.ValidId( vendorId )
			? VendorPage( page, ( ProductCatalog products, out VendorDefinition vendor ) =>
				VendorCatalog.TryGet( products, vendorId, out vendor ) )
			: VendorUnavailable;

	private string VendorPage( int page, ResolveVendor resolve )
	{
		const int size = 2;
		const int maxProducts = 16; // VendorCatalog authoring limit.
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !VendorApprovalsReady || page < 1 || page > maxProducts / size
			|| !RpConfig.EnsureLoaded() ) return VendorUnavailable;

		var settings = RpConfig.Current;
		if ( settings is null || !settings.Enabled( "Characters" ) || !settings.Enabled( "Economy" )
			|| !settings.Enabled( "Commerce" ) || !settings.Enabled( "Inventory" ) ) return VendorUnavailable;

		try
		{
			// Discover against the current host approvals without reloading or publishing shop policy.
			var snapshot = active;
			var approved = Listings().Select( item => item.Id );
			if ( !ProductCatalog.TryDiscover( CompiledProducts.Entries, approved, out var products, out _ )
				|| !resolve( products, out var vendor ) ) return VendorUnavailable;

			int pages = (vendor.ProductIds.Count + size - 1) / size;
			if ( page > pages ) return VendorUnavailable;
			var lines = new List<string> { $"{vendor.DisplayName} ({page}/{pages})" };
			int first = (page - 1) * size;
			for ( int i = 0; i < vendor.ProductIds.Count; i++ )
			{
				string id = vendor.ProductIds[i];
				if ( !TryGet( id, out var product, out var price )
					|| products.Resolve( id ).Definition != product || price.Cost <= 0 || price.StockLimit <= 0 )
					return VendorUnavailable;
				if ( i >= first && i < first + size )
					lines.Add( $"{product.DisplayName} ({id}) — {DrnMoney.Text( price.Cost )} each, limit {price.StockLimit}" );
			}
			return VendorApprovalsReady && ReferenceEquals( snapshot, active ) && ReferenceEquals( settings, RpConfig.Current )
				? string.Join( "\n", lines ) : VendorUnavailable;
		}
		catch ( Exception )
		{
			// Resource enumeration can fail during mount changes. Never return stale or partial rows.
			return VendorUnavailable;
		}
	}
}
