using Sandbox;

namespace DarkRPNext;

/// <summary>Scene-owned listing approvals. Never treat a displayed stock ceiling as inventory.</summary>
internal sealed partial class ShopCatalog
{
	private sealed record Snapshot( ProductCatalog Products, ShopPrices Prices, IReadOnlyDictionary<string, ShopPrice> Defaults = null )
	{
		// Built-in defaults exist only when no price file was read; the file always wins.
		internal bool TryPrice( string id, out ShopPrice price )
		{
			if ( Prices.TryGet( id, out price ) ) return true;
			return Defaults is not null && id is not null && Defaults.TryGetValue( id, out price ) && price.StockLimit > 0;
		}

		private readonly Dictionary<string, IDisposable> registrations =
			Products.Products.ToDictionary( product => product.Id, product => CompiledProducts.Find( product.Id ), StringComparer.Ordinal );

		internal bool Current( string id ) => registrations.TryGetValue( id, out var token )
			&& ReferenceEquals( token, CompiledProducts.Find( id ) );
	}
	private Snapshot active;
	private object refreshAttempt;
	private Dictionary<string, object> approvals = new( StringComparer.Ordinal );
	internal object CatalogIdentity => VendorApprovalsReady ? active : null;
	internal object ApprovalIdentity( string id ) => approvals.GetValueOrDefault( id );

	// A compiled registration can come and go between two catalog refreshes.
	// Retire only this listing's offers, even if its mounted definition returns.
	internal void ProviderChanged( string id )
	{
		if ( approvals.ContainsKey( id ) ) approvals[id] = new object();
	}
	// A rejected refresh keeps the existing shop policy but invalidates vendor displays.
	private bool VendorApprovalsReady { get; set; }

	internal IEnumerable<ProductDefinition> Listings()
	{
		var snapshot = active;
		if ( snapshot is null ) yield break;
		foreach ( var product in snapshot.Products.Products )
			if ( snapshot.Current( product.Id ) && snapshot.TryPrice( product.Id, out _ ) ) yield return product;
	}

	internal bool TryRefresh( out string error, Func<bool> canPublish = null )
	{
		// Discovery can trigger another refresh, including one that rejects its candidate.
		var attempt = refreshAttempt = new object();
		VendorApprovalsReady = false;
		var prices = new ShopPrices();
		ProductCatalog products = null;

		IEnumerable<string> Discover( IReadOnlyList<string> ids )
		{
			if ( !ProductCatalog.TryDiscover( CompiledProducts.Entries, ids, out products, out var reason ) )
				throw new InvalidOperationException( reason );
			return products.Products.Select( item => item.Id );
		}

		if ( !prices.TryReload( Discover, out error ) ) return false;
		return Publish( attempt, new Snapshot( products, prices ), canPublish, out error );
	}

	/// <summary>
	/// Built-in listings used only when no darkrp/shop-prices.json exists: Survival's food and drink (drn.apple … drn.coffee), so players
	/// can eat on a fresh server. Any price file, even <c>{}</c>, replaces all of them. Matches
	/// Docs/Configuration/shop-prices.survival.json.
	/// </summary>
	internal static readonly IReadOnlyDictionary<string, ShopPrice> BuiltInPrices =
		new System.Collections.ObjectModel.ReadOnlyDictionary<string, ShopPrice>( new Dictionary<string, ShopPrice>( StringComparer.Ordinal )
		{
			["drn.apple"] = new( 5, 20 ),
			["drn.bread"] = new( 8, 10 ),
			["drn.sandwich"] = new( 15, 10 ),
			["drn.burger"] = new( 25, 5 ),
			["drn.water"] = new( 5, 20 ),
			["drn.soda"] = new( 8, 10 ),
			["drn.coffee"] = new( 12, 10 ),
			["drn.vest_hg1"] = new( 300, 3 ),
			["drn.vest_hg2"] = new( 600, 3 ),
			["drn.vest_rf1"] = new( 1200, 2 ),
			["drn.vest_rf2"] = new( 2000, 2 ),
			["drn.vest_rf3"] = new( 3500, 1 ),
		} );

	/// <summary>List the built-in defaults that are registered products. Never used while a price file exists.</summary>
	internal bool TryUseDefaults( out string error, Func<bool> canPublish = null )
	{
		var attempt = refreshAttempt = new object();
		VendorApprovalsReady = false;
		error = "Product discovery failed. Check registered products for duplicate IDs or invalid metadata.";
		ProductCatalog products;
		try
		{
			var ids = BuiltInPrices.Keys.Where( id => CompiledProducts.Find( id ) is not null )
				.OrderBy( id => id, StringComparer.Ordinal ).ToArray();
			if ( !ProductCatalog.TryDiscover( CompiledProducts.Entries, ids, out products, out _ ) ) return false;
		}
		catch ( Exception )
		{
			return false;
		}
		return Publish( attempt, new Snapshot( products, new ShopPrices(), BuiltInPrices ), canPublish, out error );
	}

	private bool Publish( object attempt, Snapshot candidate, Func<bool> canPublish, out string error )
	{
		error = null;
		var next = new Dictionary<string, object>( StringComparer.Ordinal );
		foreach ( var product in candidate.Products.Products )
		{
			if ( !candidate.TryPrice( product.Id, out var price ) ) continue;
			var unchanged = TryGet( product.Id, out var previous, out var oldPrice )
				&& previous == product && oldPrice == price;
			next.Add( product.Id, unchanged ? approvals[product.Id] : new object() );
		}
		if ( canPublish?.Invoke() == false || !ReferenceEquals( attempt, refreshAttempt ) )
		{
			error = "Shop changed during discovery. Refresh again.";
			return false;
		}
		active = candidate;
		approvals = next;
		VendorApprovalsReady = true;
		return true;
	}

	// Supply public definitions only. Resource enumeration can change during a mount or reload.
	internal bool TryGetApprovedProducts( out ProductCatalog products )
	{
		products = null;
		var snapshot = active;
		if ( snapshot is null || !VendorApprovalsReady ) return false;
		try
		{
			var approvedIds = Listings().Select( product => product.Id );
			if ( !ProductCatalog.TryDiscover( CompiledProducts.Entries, approvedIds, out var fresh, out _ )
				|| !VendorApprovalsReady || !ReferenceEquals( snapshot, active ) ) return false;

			var unchanged = fresh.Products.Where( item => TryGet( item.Id, out var current, out var price )
				&& current == item && price.Cost > 0 && price.StockLimit > 0 );
			return ProductCatalog.TryBuild( fresh.Products, unchanged.Select( item => item.Id ), out products, out _ );
		}
		catch ( Exception )
		{
			products = null;
			return false;
		}
	}

	internal bool TryGet( string id, out ProductDefinition product, out ShopPrice price )
	{
		product = default;
		price = default;
		var snapshot = active;
		if ( snapshot is null || snapshot.Products.Resolve( id ).Definition is not { } item
			|| !snapshot.Current( id ) || !snapshot.TryPrice( id, out price ) ) return false;
		product = item;
		return true;
	}
}

internal static class CompiledProducts
{
	private static readonly Dictionary<string, Entry> active = new( StringComparer.Ordinal );
	internal static IEnumerable<ProductDefinition> Entries => active.Values.Select( entry => entry.Product );
	internal static IDisposable Find( string id ) => active.TryGetValue( id, out var entry ) ? entry : null;

	internal static bool TryRegister( ProductDefinition product, out IDisposable registration, out string error )
	{
		registration = null;
		error = "Product registration requires a dedicated server.";
		if ( !Application.IsDedicatedServer ) return false;
		try
		{
			if ( !ProductCatalog.TryDiscover( Entries.Append( product ), Array.Empty<string>(), out _, out error ) )
				return false;
		}
		catch ( Exception )
		{
			error = "Product discovery failed.";
			return false;
		}
		var entry = new Entry( product );
		if ( !active.TryAdd( product.Id, entry ) )
		{
			error = "Product already registered.";
			return false;
		}
		ShopStartup.ProviderChanged( product.Id );
		registration = entry;
		return true;
	}

	private sealed class Entry( ProductDefinition product ) : IDisposable
	{
		internal ProductDefinition Product { get; } = product;

		public void Dispose()
		{
			if ( ReferenceEquals( Find( Product.Id ), this ) ) active.Remove( Product.Id );
		}
	}
}
