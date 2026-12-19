#if SERVER
namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using Sandbox;

	/// <summary>Detached public labels and product IDs in the author's display order.</summary>
	public readonly record struct VendorDefinition( string Id, string DisplayName, IReadOnlyList<string> ProductIds );

	public static class VendorCatalog
	{
		/// <summary>Read one exact ID from current mounts against freshly approved products. Failure clears the row.</summary>
		public static bool TryGet( ProductCatalog products, string vendorId, out VendorDefinition vendor )
		{
			vendor = default;
			if ( products is null || !AddonMetadata.ValidId( vendorId ) || !TryDiscover( products, out var vendors, out _ ) )
				return false;

			foreach ( var row in vendors )
			{
				if ( !string.Equals( row.Id, vendorId, StringComparison.Ordinal ) ) continue;
				vendor = row;
				return true;
			}

			return false;
		}

		/// <summary>Rebuild after product discovery on each mount change. Clear prior listings on failure.</summary>
		public static bool TryDiscover( ProductCatalog products, out IReadOnlyList<VendorDefinition> vendors, out string error )
		{
			if ( !TryBuild( ResourceLibrary.GetAll<VendorResource>(), products, out vendors, out error ) ) return false;
			if ( products.CheckVendorApprovals?.Invoke( products ) != false ) return true;

			vendors = Array.Empty<VendorDefinition>();
			error = "Vendor approvals changed during discovery.";
			return false;
		}

		/// <summary>Require every reference to resolve in the host's current approved product snapshot.</summary>
		public static bool TryBuild( IEnumerable<VendorResource> resources, ProductCatalog products,
			out IReadOnlyList<VendorDefinition> vendors, out string error )
		{
			vendors = Array.Empty<VendorDefinition>();
			error = "Missing vendor resources or product catalog.";
			if ( resources is null || products is null ) return false;

			var result = new List<VendorDefinition>();
			var ids = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var resource in resources )
			{
				error = "Invalid or duplicate vendor ID.";
				if ( resource is null || !AddonMetadata.ValidId( resource.VendorId ) || !ids.Add( resource.VendorId ) )
					return false;

				error = $"Invalid display name or product count for {resource.VendorId}.";
				if ( !AddonMetadata.Plain( resource.DisplayName, 64 ) || resource.ProductIds is not { Length: >= 1 and <= 16 } )
					return false;

				var seen = new HashSet<string>( StringComparer.Ordinal );
				var items = new List<string>();
				error = $"Invalid, repeated or unavailable product for {resource.VendorId}.";
				foreach ( var id in resource.ProductIds )
				{
					if ( !AddonMetadata.ValidId( id ) || !seen.Add( id ) || products.Resolve( id ).Definition is null )
						return false;
					items.Add( id );
				}

				result.Add( new( resource.VendorId, resource.DisplayName, items.AsReadOnly() ) );
			}

			vendors = result.OrderBy( x => x.Id, StringComparer.Ordinal ).ToList().AsReadOnly();
			error = null;
			return true;
		}
	}
}
#endif
