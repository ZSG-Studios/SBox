using DarkRPNext;

public sealed partial class GameManager
{
	private void ReadHeldTags( Connection caller, int page, Guid request )
	{
		const int size = 3;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller )
			|| request == Guid.Empty || page < 1 || page > int.MaxValue / size ) return;

		var session = sessions[caller.Id];
		var profile = Accounts.Get( caller.Id );
		bool CurrentReader() => ProfileReady( caller ) && ReferenceEquals( sessions[caller.Id], session )
			&& caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller )
			&& Connection.All.Contains( caller ) && ReferenceEquals( profile, Accounts.Get( caller.Id ) );

		var now = Time.NowDouble;
		if ( profile is null || !CurrentReader() || !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !CurrentReader() ) return;
		var settings = RpConfig.Current;
		if ( !settings.Enabled( "Characters" ) ) return;
		var refreshed = settings.Enabled( "Inventory" ) && inventoryLabels.TryRefresh( out _ );
		if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		if ( !refreshed )
		{
			Reply( caller, "Inventory tags unavailable." );
			return;
		}

		// LabelSearch.ReadTags validates the same literal grammar as the exact tag picker.
		var tags = profile.Inventory
			.Where( item => item.Value > 0 && AddonMetadata.ValidId( item.Key ) )
			.SelectMany( item => inventoryLabels.GetTags( item.Key ) )
			.Distinct( StringComparer.Ordinal ).OrderBy( tag => tag, StringComparer.Ordinal )
			.Skip( (page - 1) * size ).Take( size ).ToArray();
		if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		string Slot( int index ) => index < tags.Length ? tags[index] : "";
		using ( Rpc.FilterInclude( caller ) )
			ReceiveHeldTags( caller.Id, request, Slot( 0 ), Slot( 1 ), Slot( 2 ) );
	}

	private void ReadExactHeldItem( Connection caller, string id, string nonce ) =>
		ReadFilteredHeldItems( caller, 1, nonce, false, id, exactId: true );

	private void ReadSortedHeldItems( Connection caller, int page, string nonce, bool byQuantity ) =>
		ReadFilteredHeldItems( caller, page, nonce, byQuantity, "" );

	private void ReadProtectedHeldItems( Connection caller, int page, string nonce, bool byQuantity, string filter ) =>
		ReadFilteredHeldItems( caller, page, nonce, byQuantity, filter, protectedOnly: true );

	private void ReadUnprotectedHeldItems( Connection caller, int page, string nonce ) =>
		ReadFilteredHeldItems( caller, page, nonce, true, "", unprotectedOnly: true );

	private void ReadLowHeldItems( Connection caller, int page, string nonce, int maximumQuantity ) =>
		ReadFilteredHeldItems( caller, page, nonce, false, "", maximumQuantity: maximumQuantity );

	private enum HeldDiscardView { None, ServerProtected, Candidates }

	private void ReadFilteredHeldItems( Connection caller, int page, string nonce, bool byQuantity, string filter, bool protectedOnly = false, bool byLabel = false, bool french = false, bool delistedOnly = false, int? maximumQuantity = null, bool unprotectedOnly = false, bool exactId = false, HeldDiscardView discardView = HeldDiscardView.None, bool byTag = false )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller )
			|| !caller.IsActive || !ReferenceEquals( Connection.Find( caller.Id ), caller )
			|| !Connection.All.Contains( caller ) ) return;

		var session = sessions[caller.Id];
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return;
		session.NextRequest = now + 0.25;
		if ( filter is null or { Length: > 65 } || page < 1 || page > int.MaxValue / 4
			|| nonce is not { Length: 32 }
			|| !Guid.TryParseExact( nonce, "N", out var requestId ) || requestId == Guid.Empty ) return;

		if ( exactId && !AddonMetadata.ValidId( filter ) ) return;
		var candidates = discardView == HeldDiscardView.Candidates;
		var initialPolicy = discardView != HeldDiscardView.None ? RpConfig.Current : null;
		var profile = Accounts.Get( caller.Id );
		bool CurrentReader() => ProfileReady( caller ) && sessions[caller.Id] == session && caller.IsActive
			&& ReferenceEquals( Connection.Find( caller.Id ), caller ) && Connection.All.Contains( caller )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) );
		var locks = unprotectedOnly || candidates ? session.ProtectedDiscards : null;
		var snapshot = locks is null ? null : new HashSet<string>( locks, StringComparer.Ordinal );
		if ( !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) || !CurrentReader() ) return;

		if ( byTag )
		{
			if ( profile is null || filter.Length is < 1 or > 24
				|| filter.Any( c => c is not ( (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' ) ) ) return;

			var policy = RpConfig.Current;
			var refreshed = policy.Enabled( "Inventory" ) && inventoryLabels.TryRefresh( out _ );
			if ( !CurrentReader() || !ReferenceEquals( policy, RpConfig.Current ) ) return;

			// Read the active tags after all refresh callbacks. Never fall back to stale labels or ID search.
			var rows = refreshed ? FilteredHeldRows( profile.Inventory, page, byQuantity, "",
				id => inventoryLabels.GetTags( id ).Contains( filter, StringComparer.Ordinal ) ) : "";
			if ( !CurrentReader() || !ReferenceEquals( policy, RpConfig.Current ) ) return;
			using ( Rpc.FilterInclude( caller ) )
				ReceiveHeldItems( caller.Id, page, requestId, rows );
			return;
		}

		if ( discardView != HeldDiscardView.None )
		{
			if ( profile is null ) return;
			var policy = RpConfig.Current;
			if ( initialPolicy is not null && !ReferenceEquals( initialPolicy, policy ) ) return;
			bool MatchesPolicy( string id ) => candidates
				? policy.CanDiscardProduct( id ) && snapshot?.Contains( id ) != true
				: !policy.CanDiscardProduct( id );
			var rows = policy.Enabled( "Inventory" ) && (!candidates || policy.Enabled( "InventoryDiscard" ))
				? FilteredHeldRows( profile.Inventory, page, byQuantity, filter, MatchesPolicy )
				: "";
			if ( !CurrentReader() || !ReferenceEquals( policy, RpConfig.Current ) ) return;
			if ( candidates && (!ReferenceEquals( locks, session.ProtectedDiscards )
				|| (snapshot is not null && !snapshot.SetEquals( locks ))) ) return;
			using ( Rpc.FilterInclude( caller ) )
				ReceiveHeldItems( caller.Id, page, requestId, rows );
			return;
		}

		if ( exactId )
		{
			if ( profile is null ) return;
			var settingsAtRead = RpConfig.Current;
			// The saved inventory uses ordinal keys, independent of shop listings and discard locks.
			var rows = settingsAtRead.Enabled( "Inventory" ) && profile.Inventory.TryGetValue( filter, out var quantity )
				&& quantity > 0 ? $"{filter}:{quantity}" : "";
			if ( !CurrentReader() || !ReferenceEquals( settingsAtRead, RpConfig.Current ) ) return;
			using ( Rpc.FilterInclude( caller ) )
				ReceiveHeldItems( caller.Id, 1, requestId, rows );
			return;
		}

		if ( unprotectedOnly )
		{
			if ( profile is null ) return;
			var settingsAtRead = RpConfig.Current;
			var rows = "";
			if ( settingsAtRead.Enabled( "Inventory" ) )
			{
				// Match ReadUnprotectedStacks without requiring a current shop listing.
				var matches = profile.Inventory
					.Where( item => item.Value > 0 && AddonMetadata.ValidId( item.Key ) && snapshot?.Contains( item.Key ) != true )
					.OrderByDescending( item => item.Value ).ThenBy( item => item.Key, StringComparer.Ordinal );
				rows = HeldItemRows( matches, page );
			}
			if ( !CurrentReader() || !ReferenceEquals( settingsAtRead, RpConfig.Current )
				|| !ReferenceEquals( locks, session.ProtectedDiscards ) || (snapshot is not null && !snapshot.SetEquals( locks )) ) return;
			using ( Rpc.FilterInclude( caller ) )
				ReceiveHeldItems( caller.Id, page, requestId, rows );
			return;
		}

		if ( maximumQuantity is int limit )
		{
			if ( limit is < 1 or > 9999 || page > 9999 ) return;
			var settingsAtRead = RpConfig.Current;
			var rows = "";
			if ( settingsAtRead.Enabled( "Inventory" ) )
			{
				// Match ReadLowStacks ordering, including delisted and protected holdings.
				var matches = profile.Inventory
					.Where( item => item.Value > 0 && item.Value <= limit && AddonMetadata.ValidId( item.Key ) )
					.OrderBy( item => item.Value ).ThenBy( item => item.Key, StringComparer.Ordinal );
				rows = HeldItemRows( matches, page );
			}
			if ( !CurrentReader() || !ReferenceEquals( settingsAtRead, RpConfig.Current ) ) return;
			using ( Rpc.FilterInclude( caller ) )
				ReceiveHeldItems( caller.Id, page, requestId, rows );
			return;
		}

		if ( !byLabel && !delistedOnly )
		{
			SendHeldPage( caller, page, requestId, false, byQuantity, filter, protectedOnly );
			return;
		}

		var settings = RpConfig.Current;
		if ( settings.Enabled( "Inventory" ) && settings.Enabled( "Commerce" ) && settings.Enabled( "Economy" ) )
		{
			var labels = byLabel && inventoryLabels.TryRefresh( out _ ) ? inventoryLabels : null;
			if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
			if ( ShopStartup.Get( Scene ) is { } shop && shop.TryGetApprovedProducts( out var products ) && products is not null )
			{
				if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current )
					|| !ReferenceEquals( shop, ShopStartup.Get( Scene ) ) ) return;

				if ( delistedOnly )
				{
					SendHeldPage( caller, page, requestId, false, byQuantity, filter,
						catalogMatch: id => products.Resolve( id ).Definition is null );
					return;
				}

				bool Matches( string id ) => products.Resolve( id ).Definition is { } product
					&& (product.DisplayName.Contains( filter, StringComparison.OrdinalIgnoreCase )
						|| labels?.Get( id, french )?.Contains( filter, StringComparison.OrdinalIgnoreCase ) == true);
				SendHeldPage( caller, page, requestId, false, byQuantity, catalogMatch: Matches );
				return;
			}
		}

		if ( !CurrentReader() || !ReferenceEquals( settings, RpConfig.Current ) ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveHeldItems( caller.Id, page, requestId, "" );
	}

	partial void SendHeldItems( Connection owner, string argument, bool foodOnly )
	{
		if ( !Application.IsDedicatedServer ) return;
		var split = argument.IndexOf( ' ' );
		if ( split < 1 || argument.Length - split != 33
			|| !int.TryParse( argument[..split], out var page ) || page < 1 || page > int.MaxValue / 4
			|| argument[..split] != page.ToString()
			|| !Guid.TryParseExact( argument[(split + 1)..], "N", out var requestId )
			|| requestId == Guid.Empty ) return;

		SendHeldPage( owner, page, requestId, foodOnly, false );
	}

	private void SendHeldPage( Connection owner, int page, Guid requestId, bool foodOnly, bool byQuantity, string filter = "", bool protectedOnly = false, Func<string, bool> catalogMatch = null )
	{
		if ( !RpConfig.Current.Enabled( "Inventory" ) )
		{
			using ( Rpc.FilterInclude( owner ) )
				ReceiveHeldItems( owner.Id, page, requestId, "" );
			if ( !protectedOnly ) Reply( owner, "Inventory is disabled." );
			return;
		}

		if ( foodOnly )
		{
			SendHeldFood( owner, page, requestId );
			return;
		}

		// A missing protection set selects nothing. Depleted locks remain in the separate protection list.
		var protectedIds = protectedOnly ? sessions[owner.Id].ProtectedDiscards : null;
		var rows = FilteredHeldRows( Accounts.Get( owner.Id ).Inventory, page, byQuantity, filter, catalogMatch, protectedOnly, protectedIds );
		using ( Rpc.FilterInclude( owner ) )
			ReceiveHeldItems( owner.Id, page, requestId, rows );
	}

	private static string FilteredHeldRows( IReadOnlyDictionary<string, int> inventory, int page, bool byQuantity,
		string filter, Func<string, bool> match, bool protectedOnly = false, HashSet<string> protectedIds = null )
	{
		var holdings = inventory
			.Where( item => item.Value > 0 && AddonMetadata.ValidId( item.Key )
				&& (!protectedOnly || protectedIds?.Contains( item.Key ) == true)
				&& (filter.Length == 0 || item.Key.Contains( filter, StringComparison.OrdinalIgnoreCase ))
				&& (match is null || match( item.Key )) );
		var ordered = byQuantity
			? holdings.OrderByDescending( item => item.Value ).ThenBy( item => item.Key, StringComparer.Ordinal )
			: holdings.OrderBy( item => item.Key, StringComparer.Ordinal );
		return HeldItemRows( ordered, page );
	}

	private static string HeldItemRows( IEnumerable<KeyValuePair<string, int>> ordered, int page )
	{
		const int size = 4;
		return string.Join( "\n", ordered.Skip( (page - 1) * size ).Take( size )
			.Select( item => $"{item.Key}:{item.Value}" ) );
	}
}
