namespace DarkRPNext
{
	public static class NoticeboardChecks
	{
		public static void Generated( string json, string revision, string id, string prompt, string heading, string message, string nextHeading )
		{
			var options = new System.Text.Json.JsonSerializerOptions {
				UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
			};
			var original = System.Text.Json.JsonSerializer.Deserialize<NoticeboardResource>( json, options );
			var updated = System.Text.Json.JsonSerializer.Deserialize<NoticeboardResource>( revision, options );
			var first = new NoticeboardDefinition( 1, id, prompt, heading, message );
			var second = first with { Heading = nextHeading };

			IReadOnlyList<NoticeboardDefinition> Read( params NoticeboardResource[] resources )
			{
				ResourceLibrary.Mounted = resources;
				if ( !NoticeboardCatalog.TryDiscover( [], out var result, out var error ) || error != null )
					throw new Exception( "Generated notice discovery failed" );
				return result;
			}

			var before = Read( original );
			ResourceLibrary.Mounted = new[] { original, updated };
			if ( NoticeboardCatalog.TryDiscover( [], out var conflict, out _ ) || conflict.Count != 0 )
				throw new Exception( "Concurrent revisions accepted for one board ID" );
			var after = Read( updated );
			if ( first == second || Read().Count != 0 || Read( original ).Single() != first
				|| before.Single() != first || after.Single() != second )
				throw new Exception( "Notice revision or rollback changed a retained snapshot" );
		}

		public static void Run( string json )
		{
			var original = new NoticeboardDefinition( 1, "city.library", "Read hours", "Library", "Open until dusk." );
			var earlier = original with { Id = "city.archive" };
			if ( !NoticeboardCatalog.TryBuild( new[] { original, earlier }, out var sorted, out var error )
				|| error != null || !sorted.SequenceEqual( new[] { earlier, original } ) )
				throw new Exception( "Noticeboard ordering" );

			if ( !NoticeboardCatalog.TryBuild( Array.Empty<NoticeboardDefinition>(), out var empty, out _ ) || empty.Count != 0 )
				throw new Exception( "Empty board set" );
			if ( NoticeboardCatalog.TryBuild( null, out var missing, out _ ) || missing.Count != 0 )
				throw new Exception( "Missing board set" );

			var sample = System.Text.Json.JsonSerializer.Deserialize<NoticeboardResource>( json,
				new System.Text.Json.JsonSerializerOptions {
					UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
				} );
			var none = Array.Empty<NoticeboardDefinition>();
			ResourceLibrary.Mounted = new[] { sample };
			if ( !NoticeboardCatalog.TryDiscover( none, out var snapshot, out error )
				|| snapshot.Single().Id != "quayside.market" || snapshot[0].Prompt != "Read the market notice"
				|| snapshot[0].Heading != sample.Heading || snapshot[0].Message != sample.Message )
				throw new Exception( "Quayside discovery" );

			void DiscoveryFault( IEnumerable<NoticeboardDefinition> registrations )
			{
				if ( NoticeboardCatalog.TryDiscover( registrations, out var partial, out var reason )
					|| partial.Count != 0 || reason != "Noticeboard discovery failed." )
					throw new Exception( "Notice discovery published partial data or leaked the failure" );
			}
			ResourceLibrary.Mounted = new InvalidOperationException( "SDK228_SENTINEL" );
			DiscoveryFault( none );
			ResourceLibrary.Mounted = ResourceLibrary.Interrupted( sample );
			DiscoveryFault( none );
			ResourceLibrary.Mounted = new[] { sample };
			DiscoveryFault( ResourceLibrary.Interrupted( original ) );
			if ( !NoticeboardCatalog.TryDiscover( new[] { original }, out var recovered, out error )
				|| error != null || !recovered.SequenceEqual( new[] { original, snapshot.Single() } ) )
				throw new Exception( "Notice retry after interrupted discovery" );

			void Reject( params NoticeboardResource[] assets )
			{
				ResourceLibrary.Mounted = assets;
				if ( NoticeboardCatalog.TryDiscover( new[] { original }, out var result, out var reason )
					|| result.Count != 0 || string.IsNullOrWhiteSpace( reason ) )
					throw new Exception( "Invalid notice leaked a candidate" );
			}
			Reject( sample, sample );
			Reject( sample, null );
			CheckRegistration( sample );
			sample.Message = "<b>changed</b>";
			Reject( sample );
			if ( snapshot[0].Message == sample.Message ) throw new Exception( "Mutable board snapshot" );

			var notice = snapshot[0];
			foreach ( var invalid in new[] {
				notice with { SchemaVersion = 0 }, notice with { SchemaVersion = 2 },
				notice with { Id = null }, notice with { Id = "bad" }, notice with { Id = "A.board" },
				notice with { Id = "a.b.c" }, notice with { Id = "a.1" }, notice with { Id = "a." + new string( 'b', 33 ) },
				notice with { Prompt = " " }, notice with { Prompt = new string( 'x', 49 ) },
				notice with { Heading = "Title\nhere" }, notice with { Heading = new string( 'x', 81 ) },
				notice with { Message = null }, notice with { Message = " padded" }, notice with { Message = new string( 'x', 513 ) }
			} )
			{
				if ( NoticeboardCatalog.TryBuild( new[] { original, invalid }, out var result, out var reason )
					|| result.Count != 0 || string.IsNullOrWhiteSpace( reason ) )
					throw new Exception( $"Accepted {invalid}" );
			}
		}
		private static void CheckRegistration( NoticeboardResource sample )
		{
			ResourceLibrary.Mounted = new[] { sample };
			var registrations = new List<NoticeboardDefinition>();
			CityExamples.LibraryNotices.Register( registrations );
			var library = registrations.Single();
			if ( library.Id != "library.returns" ||
				!NoticeboardCatalog.TryDiscover( registrations, out var first, out _ ) ||
				first.Count != 2 || first[0] != library || first[1].Id != sample.BoardId )
				throw new Exception( "Compiled registration" );

			void Conflict( IEnumerable<NoticeboardDefinition> entries, string id )
			{
				if ( NoticeboardCatalog.TryDiscover( entries, out var rejected, out var reason ) ||
					rejected.Count != 0 || reason != $"Duplicate noticeboard ID {id}." )
					throw new Exception( "Unexpected conflict result" );
			}
			var clash = library with { Id = sample.BoardId };
			Conflict( new[] { library, clash }, sample.BoardId );
			Conflict( new[] { clash, library }, sample.BoardId );
			CityExamples.LibraryNotices.Register( registrations );
			Conflict( registrations, library.Id );
			registrations.Add( clash );
			Conflict( registrations, library.Id );
			Conflict( registrations.AsEnumerable().Reverse(), library.Id );

			registrations.Clear();
			CityExamples.LibraryNotices.Register( registrations );
			if ( !NoticeboardCatalog.TryDiscover( registrations, out var retry, out _ ) || !first.SequenceEqual( retry ) )
				throw new Exception( "Registration retry" );
		}
	}
}
