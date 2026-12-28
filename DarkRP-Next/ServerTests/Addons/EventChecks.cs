namespace DarkRPNext
{
	using CityExamples;

	public static class EventChecks
	{
		public static void Business()
		{
			var owner = new PostCommitEvents<ShopStatusChanged>.Publisher();
			var sign = new MarketActivity();
			Check( sign.TryAttach( owner.Events, out var handle ), "Attach sign" );
			Check( !new MarketActivity().TryAttach( owner.Events, out _ ), "Duplicate sign" );
			var opened = new ShopStatusChanged( "quayside.bakery", true );
			Check( owner.Publish( opened with { ShopId = "quayside.florist" } ).Count == 0 && sign.IsBakeryOpen is null, "Unrelated shop" );
			Check( owner.Publish( opened ).Count == 0 && sign.IsBakeryOpen == true, "Open" );
			Check( owner.Publish( opened with { IsOpen = false } ).Count == 0 && sign.IsBakeryOpen == false, "Close" );
			handle.Dispose();
			var fresh = new MarketActivity();
			Check( fresh.TryAttach( owner.Events, out var replacement ) && fresh.IsBakeryOpen is null, "No replay" );
			Check( owner.Publish( opened ).Count == 0 && fresh.IsBakeryOpen == true && sign.IsBakeryOpen == false, "Unload" );
			replacement.Dispose();
		}

		private static void Check( bool ok, string name )
		{
			if ( !ok ) throw new Exception( name );
		}

		public static void Run()
		{
			foreach ( var reverse in new[] { false, true } )
			{
				var owner = new PostCommitEvents<int>.Publisher();
				var calls = new List<string>();
				var entries = new[] { ("demo.z", 0), ("demo.a", 0), ("demo.start", -1), ("demo.end", 1) };
				foreach ( var (id, order) in reverse ? entries.Reverse() : entries )
				{
					Check( owner.Events.TrySubscribe( id, order, fact => {
						calls.Add( id + fact );
						if ( id == "demo.start" || id == "demo.z" ) throw new Exception( "private detail" );
					}, out _ ), "Subscribe" );
				}
				Check( !owner.Events.TrySubscribe( "demo.a", -5, _ => {}, out var duplicate ) && duplicate is null, "Duplicate" );
				Check( !owner.Events.TrySubscribe( "demo.bad", 1, null, out _ ), "Null callback" );
				Check( !owner.Events.TrySubscribe( "Bad ID", 1, _ => {}, out _ ), "Invalid ID" );
				Check( new PostCommitEvents<int>.Publisher().Publish( 0 ).Count == 0 && calls.Count == 0, "Scene isolation" );
				var failed = owner.Publish( 7 );
				Check( failed.SequenceEqual( new[] { "demo.start", "demo.z" } ), "Fault isolation" );
				Check( string.Join( ",", calls ) == "demo.start7,demo.a7,demo.z7,demo.end7", "Ordering after faults" );
			}

			var source = new PostCommitEvents<int>.Publisher();
			var seen = new List<string>();
			IDisposable self = null;
			Check( source.Events.TrySubscribe( "demo.next", 1, _ => seen.Add( "stale" ), out var next ), "Pending" );
			Check( source.Events.TrySubscribe( "demo.first", 0, fact => {
				seen.Add( "first" );
				self.Dispose();
				next.Dispose();
				source.Events.TrySubscribe( "demo.next", 1, _ => seen.Add( "replacement" ), out _ );
			}, out self ), "Self disposal" );
			Check( source.Events.TrySubscribe( "demo.last", 2, _ => seen.Add( "last" ), out _ ), "Last" );
			Check( source.Publish( 1 ).Count == 0 && string.Join( ",", seen ) == "first,last", "Disposal during callback" );
			next.Dispose();
			Check( source.Publish( 2 ).Count == 0 && string.Join( ",", seen ) == "first,last,replacement,last", "Deferred replacement" );

			var reload = new PostCommitEvents<int>.Publisher();
			var count = 0;
			IDisposable previous = null;
			for ( int i = 1; i <= 32; i++ )
			{
				Check( reload.Events.TrySubscribe( "demo.reload", 0, _ => count++, out var handle ), "Reload" );
				previous?.Dispose();
				Check( reload.Publish( i ).Count == 0 && count == i, "Exactly one callback" );
				handle.Dispose();
				Check( reload.Publish( i ).Count == 0 && count == i, "No callback after unload" );
				previous = handle;
			}
		}
	}
}
