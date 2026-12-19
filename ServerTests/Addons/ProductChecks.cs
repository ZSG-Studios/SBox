namespace DarkRPNext
{
	public static class ProductChecks
	{
		private static void CheckIndependentPacks( ProductResource[] originals )
		{
			var harbor = new JobResource { SchemaVersion = 1, JobId = "harbor.dock_clerk", DisplayName = "Dock Clerk" };
			var seaport = new JobResource { SchemaVersion = 1, JobId = "seaport.dock_clerk", DisplayName = "Dock Clerk" };
			var leafpress = originals.Select( row => new ProductResource {
				SchemaVersion = row.SchemaVersion, ProductId = row.ProductId.Replace( "papermill.", "leafpress." ),
				DisplayName = row.DisplayName, Description = row.Description
			} ).ToArray();
			string[] goods = ["leafpress.notebook", "leafpress.postcard"];
			void Verify( bool jobs, bool shop, bool alongside = false )
			{
				// Supply each public discovery call its typed view of the same mounted set.
				var packs = new List<GameResource>();
				if ( jobs ) packs.Add( seaport );
				if ( shop ) packs.AddRange( leafpress );
				if ( alongside ) { packs.Add( harbor ); packs.AddRange( originals ); }
				ResourceLibrary.Mounted = packs.OfType<JobResource>();
				string[] expectedJobs = alongside ? [harbor.JobId, seaport.JobId] : jobs ? [seaport.JobId] : [];
				if ( !AddonJobCatalog.TryDiscover( [], out var found, out _ )
					|| !found.Select( job => job.Id ).SequenceEqual( expectedJobs ) )
					throw new Exception( "Independent Seaport job discovery" );

				ResourceLibrary.Mounted = packs.OfType<ProductResource>();
				string[] approved = alongside ? [.. goods, "papermill.notebook", "papermill.postcard"] : shop ? goods : [];
				if ( !ProductCatalog.TryDiscover( [], approved, out var catalog, out _ )
					|| !catalog.Products.Select( p => p.Id ).SequenceEqual( approved )
					|| !ProductCatalog.TryDiscover( [], [], out var closed, out _ ) || closed.Products.Count != 0 )
					throw new Exception( "Independent Leafpress product discovery" );
			}
			Verify( true, true, alongside: true );
			foreach ( var jobsFirst in new[] { true, false } )
			{
				Verify( true, true );
				Verify( !jobsFirst, jobsFirst );
				Verify( false, false );
			}
		}

		public static void Generated( string json, string id, string name, string description )
		{
			var sample = System.Text.Json.JsonSerializer.Deserialize<ProductResource>( json,
				new System.Text.Json.JsonSerializerOptions {
					UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
				} );
			ResourceLibrary.Mounted = new[] { sample };
			if ( !ProductCatalog.TryDiscover( [], [], out var unlisted, out _ ) || unlisted.Products.Count != 0
				|| !ProductCatalog.TryDiscover( [], [id], out var approved, out _ )
				|| approved.Products.Single() != new ProductDefinition( 1, id, name, description ) )
				throw new Exception( "Generated product needs separate approval and exact metadata" );
		}

		public static void Run( string[] json )
		{
			var options = new System.Text.Json.JsonSerializerOptions {
				UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
			};
			var assets = json.Select( text => System.Text.Json.JsonSerializer.Deserialize<ProductResource>( text, options ) ).ToArray();
			CheckIndependentPacks( assets );
			var ids = new[] { "papermill.notebook", "papermill.postcard" };
			ResourceLibrary.Mounted = assets.Reverse();
			if ( !ProductCatalog.TryDiscover( Array.Empty<ProductDefinition>(), ids, out var catalog, out var error )
				|| error != null || !catalog.Products.Select( x => x.Id ).SequenceEqual( ids ) )
				throw new Exception( "Paper Mill sample discovery" );

			var compiled = new List<ProductDefinition>();
			CityExamples.BinderyProducts.Register( compiled );
			var bookmark = compiled.Single();
			var notebook = catalog.Products[0];
			var approved = new[] { notebook.Id, "bindery.bookmark" };
			if ( !ProductCatalog.TryDiscover( compiled, approved, out var shop, out error )
				|| !shop.Products.SequenceEqual( new[] { bookmark, notebook } )
				|| shop.Resolve( ids[1] ).Definition != null )
				throw new Exception( "Shop approval filtering" );
			void DiscoveryFault( IEnumerable<ProductDefinition> products, IEnumerable<string> approvals )
			{
				if ( ProductCatalog.TryDiscover( products, approvals, out var partial, out var reason )
					|| partial != null || reason != "Product discovery failed." )
					throw new Exception( "Product discovery published partial data or leaked the failure" );
			}
			ResourceLibrary.Mounted = new InvalidOperationException( "SDK228_SENTINEL" );
			DiscoveryFault( compiled, approved );
			ResourceLibrary.Mounted = ResourceLibrary.Interrupted( assets[0] );
			DiscoveryFault( compiled, approved );
			ResourceLibrary.Mounted = assets;
			DiscoveryFault( ResourceLibrary.Interrupted( bookmark ), approved );
			DiscoveryFault( compiled, ResourceLibrary.Interrupted( notebook.Id ) );
			if ( !ProductCatalog.TryDiscover( compiled, approved, out var retry, out error )
				|| error != null || !retry.Products.SequenceEqual( shop.Products ) )
				throw new Exception( "Product retry after interrupted discovery" );
			compiled.Clear();
			approved[0] = ids[1];
			if ( shop.Resolve( notebook.Id ).Definition != notebook || shop.Products.Count != 2 )
				throw new Exception( "Input alias" );
			try
			{
				((IList<ProductDefinition>)shop.Products).Clear();
				throw new Exception( "Writable snapshot" );
			}
			catch ( NotSupportedException ) {}

			void Reject( IEnumerable<ProductDefinition> entries, IEnumerable<string> approvals )
			{
				if ( ProductCatalog.TryBuild( entries, approvals, out var result, out var reason )
					|| result != null || string.IsNullOrWhiteSpace( reason ) )
					throw new Exception( "Invalid candidate accepted" );
			}
			Reject( null, ids );
			Reject( compiled, null );
			Reject( compiled, new[] { ids[0], ids[0] } );
			Reject( compiled, new[] { "Not approved" } );
			foreach ( var bad in new[] {
				default, bookmark with { SchemaVersion = 2 }, bookmark with { Id = "pack" },
				bookmark with { Id = "a.b.c" }, bookmark with { Id = "A.b" }, bookmark with { Id = "a.0" },
				bookmark with { Id = "a." + new string( 'x', 33 ) }, bookmark with { DisplayName = " " },
				bookmark with { DisplayName = new string( 'x', 65 ) }, bookmark with { Description = null },
				bookmark with { Description = "<b>" }, bookmark with { Description = "a\nb" },
				bookmark with { Description = new string( 'y', 257 ) }
			} )
				Reject( new[] { notebook, bad }, ids );

			// Collisions must reject even unapproved definitions, in either source order.
			foreach ( var mounts in new[] { assets, assets.Reverse().ToArray() } )
			{
				ResourceLibrary.Mounted = mounts;
				if ( ProductCatalog.TryDiscover( catalog.Products.Reverse(), Array.Empty<string>(), out var rejected, out error )
					|| rejected != null || error != "Duplicate product ID papermill.notebook." )
					throw new Exception( "Cross-source collision" );
			}
			Reject( new[] { bookmark, bookmark }, ids );
			ResourceLibrary.Mounted = new ProductResource[] { assets[0], null };
			if ( ProductCatalog.TryDiscover( compiled, ids, out _, out _ ) ) throw new Exception( "Null asset" );

			var saved = shop.Resolve( notebook.Id );
			ResourceLibrary.Mounted = Array.Empty<ProductResource>();
			if ( !ProductCatalog.TryDiscover( compiled, ids, out var unloaded, out error ) || unloaded.Products.Count != 0 )
				throw new Exception( "Missing pack" );
			var orphan = unloaded.Resolve( saved.SavedId );
			if ( orphan.SavedId != notebook.Id || orphan.Definition != null || saved.Definition != notebook )
				throw new Exception( "Lost or substituted orphan" );
			ResourceLibrary.Mounted = assets;
			if ( !ProductCatalog.TryDiscover( compiled, Array.Empty<string>(), out var closed, out _ )
				|| closed.Products.Count != 0 || closed.Resolve( orphan.SavedId ) != orphan )
				throw new Exception( "Missing approval" );
			if ( !ProductCatalog.TryDiscover( compiled, ids, out var restored, out _ )
				|| restored.Resolve( orphan.SavedId ) != saved || restored.Resolve( "old:legacy" ).SavedId != "old:legacy" )
				throw new Exception( "Orphan recovery" );
		}
	}
}
