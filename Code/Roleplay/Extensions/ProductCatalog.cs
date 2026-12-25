namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using Sandbox;

	/// <summary>One immutable shop snapshot. No price, entitlement or purchase decisions.</summary>
	public sealed class ProductCatalog
	{
		private readonly Dictionary<string, ProductDefinition> _byId;

#if SERVER
		// Only host-approved snapshots need a final check after vendor discovery.
		internal Func<ProductCatalog, bool> CheckVendorApprovals { get; set; }
#endif

		/// <summary>Available definitions in ordinal ID order.</summary>
		public IReadOnlyList<ProductDefinition> Products { get; }

		private ProductCatalog( List<ProductDefinition> products )
		{
			Products = products.AsReadOnly();
			_byId = products.ToDictionary( product => product.Id, StringComparer.Ordinal );
		}

		/// <summary>Resolve an exact saved ID without dropping or substituting an orphan.</summary>
		public ProductReference Resolve( string savedId ) =>
			new( savedId, savedId != null && _byId.TryGetValue( savedId, out var item ) ? item : null );

		/// <summary>Combine mounted resources and compiled contributions using the host's approved IDs.</summary>
		public static bool TryDiscover( IEnumerable<ProductDefinition> registrations, IEnumerable<string> approvedIds,
			out ProductCatalog catalog, out string error )
		{
			IEnumerable<ProductResource> mounted;
			try
			{
				mounted = ResourceLibrary.GetAll<ProductResource>();
				if ( mounted is not null )
				{
					mounted = AddonReplacements.Apply( "product", mounted, x => x?.ProductId, x => x?.Replaces, out var replaceError );
					if ( mounted is null ) { catalog = null; error = replaceError; return false; }
				}
			}
			catch ( Exception )
			{
				catalog = null;
				error = "Product discovery failed.";
				return false;
			}
			var assets = mounted?.Select( x => x is null ? default :
				new ProductDefinition( x.SchemaVersion, x.ProductId, x.DisplayName, x.Description ) );
			return TryBuild( assets is null || registrations is null ? null : assets.Concat( registrations ),
				approvedIds, out catalog, out error );
		}

		/// <summary>Validate every definition before filtering. Failure returns no candidate.</summary>
		public static bool TryBuild( IEnumerable<ProductDefinition> definitions, IEnumerable<string> approvedIds,
			out ProductCatalog catalog, out string error )
		{
			catalog = null;
			error = "Missing product definitions or shop approvals.";
			if ( definitions is null || approvedIds is null ) return false;

			var approved = new HashSet<string>( StringComparer.Ordinal );
			List<ProductDefinition> sorted;
			try
			{
				error = "Invalid or repeated shop approval ID.";
				foreach ( var id in approvedIds )
					if ( !AddonMetadata.ValidId( id ) || !approved.Add( id ) ) return false;

				sorted = definitions.OrderBy( x => x.Id, StringComparer.Ordinal ).ToList();
			}
			catch ( Exception )
			{
				error = "Product discovery failed.";
				return false;
			}
			for ( int i = 0; i < sorted.Count; i++ )
			{
				var item = sorted[i];
				error = "Expected a product ID of the form pack.product.";
				if ( !AddonMetadata.ValidId( item.Id ) ) return false;
				error = $"Duplicate product ID {item.Id}.";
				if ( i + 1 < sorted.Count && sorted[i + 1].Id == item.Id ) return false;
				error = $"Unsupported schema for {item.Id}. Expected version 1.";
				if ( item.SchemaVersion != 1 ) return false;
				error = $"Invalid name or description for {item.Id}.";
				if ( !Plain( item.DisplayName, 64 ) || !Plain( item.Description, 256 ) ) return false;
			}

			catalog = new ProductCatalog( sorted.Where( x => approved.Contains( x.Id ) ).ToList() );
			error = null;
			return true;
		}

		private static bool Plain( string text, int limit ) =>
			!string.IsNullOrWhiteSpace( text ) && text.Length <= limit && text == text.Trim()
			&& !text.Any( c => char.IsControl( c ) || c is '<' or '>' or '\u2028' or '\u2029' );

	}
}
