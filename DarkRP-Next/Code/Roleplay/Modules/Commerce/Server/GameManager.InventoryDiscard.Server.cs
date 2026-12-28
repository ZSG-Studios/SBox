using DarkRPNext;
using System.Security.Cryptography;
using System.Text;

public sealed partial class GameManager
{
	private sealed class PendingDiscard
	{
		internal Connection Caller;
		internal object Admission;
		internal object Settings;
		internal object DiscardContinuity;
		internal Profile Expected;
		internal string Product;
		internal Guid Request;
		internal int Quantity;
		internal int Removed;
		internal double LastProgress;
	}

	private readonly Queue<PendingDiscard> inventoryDiscards = new();
	private bool servicingDiscard;

	private const int MaxDiscardQuantity = 8;
	private const int MaxPendingDiscards = 64;
	private const int DiscardProtectionLimit = 64;

	private static int DiscardLimit( RpSettings settings ) =>
		Math.Min( MaxDiscardQuantity, settings.MaxDiscardUnitsPerAction );

	private bool CurrentDiscardSession( Connection caller, object admission ) =>
		Application.IsDedicatedServer && Networking.IsHost && OwnsActiveScene()
		&& ProfileReady( caller ) && ReferenceEquals( sessions[caller.Id], admission )
		&& caller.IsActive && ReferenceEquals( Connection.Find( caller.Id ), caller )
		&& Connection.All.Contains( caller );

	private bool CurrentStack( PendingDiscard job ) =>
		CurrentDiscardSession( job.Caller, job.Admission ) && RpConfig.Current is { } settings
		&& (ReferenceEquals( job.Settings, settings )
			|| (job.DiscardContinuity is not null && ReferenceEquals( job.DiscardContinuity, settings.DiscardContinuity )))
		&& settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" );

	private bool BeginDiscardRequest( Connection caller, out object admission )
	{
		admission = null;
		if ( servicingDiscard || caller is null || !sessions.TryGetValue( caller.Id, out var session )
			|| !CurrentDiscardSession( caller, session ) ) return false;
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < session.NextRequest ) return false;
		session.NextRequest = now + 0.25;
		admission = session;
		return true;
	}

	private void ShowDiscardRoom( Connection caller, string id, int quantity, bool french )
	{
		if ( !BeginDiscardRequest( caller, out var admission ) ) return;
		var initial = RpConfig.Current;
		var readable = TryReadProtectionProfile( caller, admission, french, out var profile, notifyPending: false );
		var settings = RpConfig.Current;
		var inventory = settings?.Enabled( "Characters" ) == true && settings.Enabled( "Inventory" );
		PendingDiscard Pending() => inventoryDiscards.FirstOrDefault( job => ReferenceEquals( job.Admission, admission ) );
		bool CurrentReader() => !servicingDiscard && CurrentProtectionRecipient( caller, admission, profile )
			&& ReferenceEquals( settings, RpConfig.Current )
			&& inventory == (settings?.Enabled( "Characters" ) == true && settings.Enabled( "Inventory" ));
		if ( !CurrentReader() || (initial is not null && !ReferenceEquals( initial, settings )) ) return;
		if ( !readable || profile is null )
		{
			var pending = Pending();
			var unavailable = pending is not null
				? (french ? "Suppression en cours. Réessayez après confirmation." : "Discard pending. Try again after confirmation.")
				: (french ? "Aperçu de suppression indisponible." : "Discard preview unavailable.");
			ReplyIfCurrent( caller, unavailable, () => CurrentReader() && ReferenceEquals( pending, Pending() ) );
			return;
		}
		var limit = DiscardLimit( settings );
		bool CurrentRules() => CurrentReader() && inventory && limit == DiscardLimit( settings ) && Pending() is null;
		if ( !Purchase.ValidProduct( id ) || quantity < 1 || quantity > limit )
		{
			ReplyIfCurrent( caller, french ? $"Indiquez un identifiant exact et une quantité de 1 à {limit}."
				: $"Enter an exact item ID and a quantity from 1 to {limit}.", CurrentRules );
			return;
		}

		var held = profile.Inventory.GetValueOrDefault( id );
		var locks = sessions[caller.Id].ProtectedDiscards;
		var personal = locks?.Contains( id ) == true;
		var enabled = settings.Enabled( "InventoryDiscard" );
		var allowed = settings.CanDiscardProduct( id );
		var full = inventoryDiscards.Count >= MaxPendingDiscards;
		var sequence = profile.Sequence;
		var reasons = new List<string>();
		if ( !enabled ) reasons.Add( french ? "Suppression désactivée" : "Discard disabled" );
		if ( !allowed ) reasons.Add( french ? "Protection du serveur" : "Server protection" );
		if ( personal ) reasons.Add( french ? "Protection personnelle" : "Personal lock" );
		if ( held < quantity ) reasons.Add( french ? "Stock insuffisant" : "Insufficient quantity" );
		else if ( held - EquippedUnits( caller, id ) < quantity ) reasons.Add( "Equipped units cannot be discarded" );
		if ( full || sequence > int.MaxValue - 1 - quantity )
			reasons.Add( french ? "Suppression indisponible" : "Discard unavailable" );

		// Report the change in usage, even when saved holdings already exceed a lowered cap.
		var freed = reasons.Count == 0 ? quantity : 0;
		var remaining = held - freed;
		var slots = freed > 0 && remaining == 0 ? 1 : 0;
		var message = french
			? $"Aperçu de suppression | {id} × {quantity}\nEn stock : {held} | Reste prévu : {remaining} | Unités libérées : {freed} | Emplacements de pile libérés : {slots}"
			: $"Discard preview | {id} × {quantity}\nHeld: {held} | Would remain: {remaining} | Units freed: {freed} | Stack slots freed: {slots}";
		if ( limit < MaxDiscardQuantity ) message += french ? $"\nLimite par action : {limit}" : $"\nLimit per action: {limit}";
		if ( reasons.Count > 0 ) message += "\n" + string.Join( " | ", reasons );
		ReplyIfCurrent( caller, message, () => CurrentRules() && sequence == profile.Sequence
			&& full == (inventoryDiscards.Count >= MaxPendingDiscards)
			&& held == profile.Inventory.GetValueOrDefault( id )
			&& ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards ) && personal == (locks?.Contains( id ) == true)
			&& enabled == settings.Enabled( "InventoryDiscard" ) && allowed == settings.CanDiscardProduct( id ) );
	}

	private void ShowDiscardRules( Connection caller, bool french, Guid? request = null )
	{
		if ( !BeginDiscardRequest( caller, out var admission ) ) return;
		var profile = Accounts.Get( caller.Id );
		if ( !RpConfig.EnsureLoaded() || !CurrentDiscardSession( caller, admission )
			|| !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) ) return;

		var settings = RpConfig.Current;
		var inventory = settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" );
		var enabled = inventory && settings.Enabled( "InventoryDiscard" );
		var limit = DiscardLimit( settings );
		if ( request is Guid nonce )
		{
			if ( nonce == Guid.Empty || profile is null || !ReferenceEquals( settings, RpConfig.Current ) ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( Current != this || !CurrentDiscardSession( caller, admission )
					|| !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) || !ReferenceEquals( settings, RpConfig.Current )
					|| enabled != (settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" ) && settings.Enabled( "InventoryDiscard" ))
					|| limit != DiscardLimit( settings ) ) return;
				ReceiveDiscardLimit( caller.Id, nonce, enabled ? limit : 0 );
			}
			return;
		}
		var state = enabled ? (french ? "activée" : "enabled") : (french ? "désactivée" : "disabled");
		var message = french
			? $"Suppression manuelle : {state} | Limite par action : {limit} unités."
			: $"Manual discard: {state} | Limit per action: {limit} units.";
		if ( !inventory )
			message += french ? " Consultation et protection indisponibles." : " Inventory reads and protection unavailable.";
		else if ( !enabled )
			message += french ? " La consultation et la protection restent activées." : " Inventory reads and protection remain enabled.";
		else
			message += french ? " Les piles protégées sont exclues." : " Protected stacks are excluded.";
		var restricted = inventory && profile is not null
			? profile.Inventory.Where( item => item.Value > 0 && !settings.CanDiscardProduct( item.Key ) )
				.ToDictionary( item => item.Key, item => item.Value, StringComparer.Ordinal )
			: null;
		if ( restricted is { Count: > 0 } )
			message += french
				? " Retirer une protection personnelle ne permet pas de supprimer un objet protégé par le serveur."
				: " Removing a personal lock does not allow discarding a server-protected item.";
		bool CurrentRules()
		{
			if ( !CurrentProtectionRecipient( caller, admission, profile ) || !ReferenceEquals( settings, RpConfig.Current )
				|| inventory != (settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" ))
				|| enabled != (inventory && settings.Enabled( "InventoryDiscard" )) || limit != DiscardLimit( settings ) ) return false;
			if ( restricted is null ) return true;

			var count = 0;
			foreach ( var item in profile.Inventory )
			{
				if ( item.Value <= 0 || settings.CanDiscardProduct( item.Key ) ) continue;
				if ( !restricted.TryGetValue( item.Key, out var held ) || held != item.Value ) return false;
				count++;
			}
			return count == restricted.Count;
		}
		ReplyIfCurrent( caller, message, CurrentRules );
	}

	private bool TryReadProtectionProfile( Connection caller, object admission, bool french, out Profile profile, bool notifyPending = true )
	{
		profile = Accounts.Get( caller.Id );
		if ( !RpConfig.EnsureLoaded() || !CurrentDiscardSession( caller, admission )
			|| !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) || !RpConfig.Current.Enabled( "Characters" )
			|| !RpConfig.Current.Enabled( "Inventory" ) ) return false;

		if ( !inventoryDiscards.Any( job => ReferenceEquals( job.Admission, admission ) ) ) return true;
		if ( notifyPending ) Reply( caller, french ? "Suppression en cours. Réessayez après confirmation." : "Discard pending. Try again after confirmation." );
		return false;
	}

	// Always project into a separate set. A partial union must never be published.
	private static HashSet<string> ProjectHeldProtections( Profile profile, HashSet<string> existing, int limit = DiscardProtectionLimit ) =>
		ProjectHeldProtections( profile, existing, limit, out _, countOverflow: false );

	private static HashSet<string> ProjectHeldProtections( Profile profile, HashSet<string> existing, int limit,
		out int additions, bool countOverflow, Func<string, bool> matches = null, int? maximumQuantity = null, int? minimumQuantity = null )
	{
		additions = 0;
		var proposed = new HashSet<string>( StringComparer.Ordinal );
		if ( existing is not null ) proposed.UnionWith( existing );
		var available = Math.Max( 0, limit - proposed.Count );
		foreach ( var item in profile.Inventory )
		{
			if ( item.Value <= 0 || !Purchase.ValidProduct( item.Key ) || proposed.Contains( item.Key ) ) continue;
			if ( maximumQuantity is int maximum && item.Value > maximum ) continue;
			if ( minimumQuantity is int minimum && item.Value < minimum ) continue;
			if ( matches is not null && !matches( item.Key ) ) continue;
			if ( ++additions > available )
			{
				if ( !countOverflow ) return null;
				continue;
			}
			proposed.Add( item.Key );
		}
		return additions > available ? null : proposed;
	}

	private sealed record DelistedProtectionScope( ShopStartup Shop, RpSettings Settings, HashSet<string> Ids );

	private DelistedProtectionScope ReadDelistedProtectionScope( Connection caller, object admission, Profile profile )
	{
		var settings = RpConfig.Current;
		if ( profile is null || !settings.Enabled( "Commerce" ) || !settings.Enabled( "Economy" )
			|| ShopStartup.Get( Scene ) is not { } shop || !shop.TryGetApprovedProducts( out var approved ) || approved is null
			|| !ReferenceEquals( shop, ShopStartup.Get( Scene ) ) || !ReferenceEquals( settings, RpConfig.Current )
			|| !CurrentDiscardSession( caller, admission ) || !ReferenceEquals( profile, Accounts.Get( caller.Id ) )
			|| servicingDiscard || inventoryDiscards.Any( job => ReferenceEquals( job.Admission, admission ) )
			|| heldProtectionReviews.ContainsKey( caller.Id ) ) return null;

		// Match the delisted picker, including already locked stacks. A missing catalog never proves delisting.
		var ids = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var item in profile.Inventory )
			if ( item.Value > 0 && Purchase.ValidProduct( item.Key ) && approved.Resolve( item.Key ).Definition is null )
				ids.Add( item.Key );
		return new( shop, settings, ids );
	}

	private sealed record HeldProtectionReview( Guid Token, object Admission, Profile Profile, HashSet<string> Locks,
		HashSet<string> Original, Dictionary<string, int> Quantities, int Limit, double IssuedAt,
		string Tag, string TagProduct, IReadOnlyList<string> TagGeneration, HashSet<string> UnlockIds = null, HashSet<string> QuickIds = null,
		DelistedProtectionScope Delisted = null, int? MaximumQuantity = null, int? MinimumQuantity = null );

	private readonly Dictionary<Guid, HeldProtectionReview> heldProtectionReviews = new();

	private static bool ValidProtectionTag( string tag ) => tag is { Length: >= 1 and <= 24 }
		&& tag.All( c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' );

	private bool MatchesProtectionTag( string id, string tag ) =>
		inventoryLabels.GetTags( id ).Contains( tag, StringComparer.Ordinal );

	private bool RefreshProtectionTags( Connection caller, object admission, Profile profile )
	{
		var settings = RpConfig.Current;
		return inventoryLabels.TryRefresh( out _ ) && CurrentDiscardSession( caller, admission )
			&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( profile, Accounts.Get( caller.Id ) )
			&& !servicingDiscard && !inventoryDiscards.Any( job => ReferenceEquals( job.Admission, admission ) )
			&& !heldProtectionReviews.ContainsKey( caller.Id );
	}

	private HashSet<string> HeldUnlockIds( Profile profile, HashSet<string> locks, string tag, HashSet<string> selectedIds,
		int? maximumQuantity, int? minimumQuantity )
	{
		var ids = new HashSet<string>( StringComparer.Ordinal );
		if ( locks is null ) return ids;
		var matches = ProtectionScope( tag, selectedIds );
		if ( matches is null && maximumQuantity is null && minimumQuantity is null ) return ids;
		foreach ( var id in locks )
		{
			var held = profile.Inventory.GetValueOrDefault( id );
			if ( held <= 0 || !Purchase.ValidProduct( id ) ) continue;
			if ( maximumQuantity is int maximum && held > maximum ) continue;
			if ( minimumQuantity is int minimum && held < minimum ) continue;
			if ( matches is null || matches( id ) ) ids.Add( id );
		}
		return ids;
	}

	private void SendTaggedUnlockReview( Connection caller, string tag, Guid request ) =>
		SendHeldProtectionReview( caller, request, tag ?? string.Empty, unlock: true );

	private static HashSet<string> QuickProtectionIds( string first, string second, string third )
	{
		var slots = new HashSet<string>( StringComparer.Ordinal ) { first, second, third };
		slots.RemoveWhere( string.IsNullOrEmpty );
		return slots;
	}

	private void SendQuickUnlockReview( Connection caller, string first, string second, string third, Guid request ) =>
		SendHeldProtectionReview( caller, request, unlock: true, quickIds: QuickProtectionIds( first, second, third ) );

	private void SendQuickProtectionReview( Connection caller, string first, string second, string third, Guid request ) =>
		SendHeldProtectionReview( caller, request, quickIds: QuickProtectionIds( first, second, third ) );

	private Func<string, bool> ProtectionScope( string tag, HashSet<string> selectedIds )
	{
		if ( selectedIds is not null ) return selectedIds.Contains;
		if ( tag is not null ) return id => MatchesProtectionTag( id, tag );
		return null;
	}

	private void SendPairProtectionReview( Connection caller, string first, string second, Guid request ) =>
		SendHeldProtectionReview( caller, request, quickIds: new HashSet<string>( StringComparer.Ordinal ) { first, second },
			requirePair: true );

	private void SendPairUnlockReview( Connection caller, string first, string second, Guid request ) =>
		SendHeldProtectionReview( caller, request, unlock: true,
			quickIds: new HashSet<string>( StringComparer.Ordinal ) { first, second }, requirePair: true );

	private void SendHeldProtectionReview( Connection caller, Guid request, string tag = null, bool unlock = false,
		HashSet<string> quickIds = null, bool delistedOnly = false, int? maximumQuantity = null, int? minimumQuantity = null, bool requirePair = false )
	{
		if ( request == Guid.Empty || !BeginDiscardRequest( caller, out var admission ) ) return;
		heldProtectionReviews.Remove( caller.Id );
		if ( minimumQuantity is int minimum && (minimum is < 1 or > 9999 || maximumQuantity.HasValue
			|| tag is not null || quickIds is not null || delistedOnly) ) return;
		if ( maximumQuantity is int maximum && (maximum is < 1 or > 9999
			|| tag is not null || quickIds is not null || delistedOnly) ) return;
		// A pair uses the same exact ID scope as quick slots, but both selections must be held.
		if ( requirePair && quickIds is not { Count: 2 } ) return;
		if ( quickIds is not null && (tag is not null || quickIds.Any( id => !Purchase.ValidProduct( id ) )) ) return;
		if ( !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		if ( requirePair && quickIds.Any( id => profile.Inventory.GetValueOrDefault( id ) <= 0 ) ) return;
		if ( tag is not null && (!ValidProtectionTag( tag ) || !RefreshProtectionTags( caller, admission, profile )) ) return;
		if ( delistedOnly && (tag is not null || quickIds is not null) ) return;
		var delisted = delistedOnly ? ReadDelistedProtectionScope( caller, admission, profile ) : null;
		if ( delistedOnly && delisted is null ) return;
		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now + 10 <= now ) return;
		foreach ( var pair in heldProtectionReviews.ToArray() )
			if ( !ReferenceEquals( sessions.GetValueOrDefault( pair.Key ), pair.Value.Admission )
				|| now < pair.Value.IssuedAt || now >= pair.Value.IssuedAt + 10 )
				heldProtectionReviews.Remove( pair.Key );

		var locks = sessions[caller.Id].ProtectedDiscards;
		var settings = RpConfig.Current;
		var limit = settings.MaxPersonalInventoryLocks;
		HeldProtectionReview staged = null;
		Func<bool> CaptureDeliveryGuard()
		{
			// Empty and over-cap replies have no staged quantities. Keep their inputs only until delivery.
			var held = staged is null ? new Dictionary<string, int>( profile.Inventory, StringComparer.Ordinal ) : null;
			var originalLocks = staged is null && locks is not null ? new HashSet<string>( locks, StringComparer.Ordinal ) : null;
			var labels = staged is null && tag is not null ? inventoryLabels.ActiveSnapshot : null;
			var catalog = staged is null ? delisted?.Shop.CatalogIdentity : null;
			return CurrentReview;

			bool CurrentReview()
			{
				if ( !CurrentQuantityReader( caller, admission, profile, settings ) || servicingDiscard
					|| !ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards )
					|| !ReferenceEquals( staged, heldProtectionReviews.GetValueOrDefault( caller.Id ) ) ) return false;

				if ( staged is null )
					return limit == settings.MaxPersonalInventoryLocks
						&& (locks is null || originalLocks.SetEquals( locks ))
						&& (tag is null || ReferenceEquals( labels, inventoryLabels.ActiveSnapshot ))
						&& (delisted is null || (ReferenceEquals( delisted.Shop, ShopStartup.Get( Scene ) )
							&& ReferenceEquals( catalog, delisted.Shop.CatalogIdentity )))
						&& held.Count == profile.Inventory.Count
						&& profile.Inventory.All( row => held.TryGetValue( row.Key, out var amount ) && amount == row.Value );

				var delivery = RealTime.NowDouble;
				return double.IsFinite( delivery ) && delivery >= staged.IssuedAt && delivery < staged.IssuedAt + 10
					&& (locks is null || locks.SetEquals( staged.Original ))
					&& staged.Quantities.All( row => profile.Inventory.GetValueOrDefault( row.Key ) == row.Value );
			}
		}

		if ( limit is < 1 or > DiscardProtectionLimit || locks?.Count > DiscardProtectionLimit ) return;
		if ( unlock )
		{
			if ( tag is null && quickIds is null && delisted is null && maximumQuantity is null && minimumQuantity is null ) return;
			var ids = HeldUnlockIds( profile, locks, tag, delisted?.Ids ?? quickIds, maximumQuantity, minimumQuantity );
			var unlockToken = Guid.Empty;
			if ( ids.Count > 0 )
			{
				var snapshot = new HashSet<string>( locks, StringComparer.Ordinal );
				var counts = snapshot.ToDictionary( id => id, id => profile.Inventory.GetValueOrDefault( id ), StringComparer.Ordinal );
				// An unlocked selection must still match at confirmation, without becoming an unlock target.
				if ( requirePair )
				{
					foreach ( var selected in quickIds )
						counts[selected] = profile.Inventory.GetValueOrDefault( selected );
				}
				var product = tag is null ? null : ids.First();
				unlockToken = Guid.NewGuid();
				staged = new( unlockToken, admission, profile, locks, snapshot, counts, limit, now,
					tag, product, product is null ? null : inventoryLabels.GetTags( product ), ids, quickIds, delisted, maximumQuantity, minimumQuantity );
				heldProtectionReviews[caller.Id] = staged;
			}
			var currentUnlock = CaptureDeliveryGuard();
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !currentUnlock() ) return;
				ReceiveTaggedUnlockReview( caller.Id, request, unlockToken, ids.Count );
			}
			return;
		}

		var available = Math.Max( 0, limit - (locks?.Count ?? 0) );
		var proposed = ProjectHeldProtections( profile, locks, limit, out var additions, countOverflow: true,
			matches: ProtectionScope( tag, delisted?.Ids ?? quickIds ),
			maximumQuantity: maximumQuantity, minimumQuantity: minimumQuantity );
		var token = Guid.Empty;
		if ( proposed is not null && additions > 0 )
		{
			// The quantity snapshot includes both IDs even if one was already locked.
			if ( requirePair && !quickIds.IsSubsetOf( proposed ) ) return;
			var original = locks is null ? null : new HashSet<string>( locks, StringComparer.Ordinal );
			var quantities = proposed.ToDictionary( id => id, id => profile.Inventory.GetValueOrDefault( id ), StringComparer.Ordinal );
			token = Guid.NewGuid();
			// Every rebuilt catalog allocates fresh nonempty tag lists, even for unchanged products.
			var tagProduct = tag is null ? null : proposed.First( id => original?.Contains( id ) != true );
			staged = new( token, admission, profile, locks, original, quantities, limit, now,
				tag, tagProduct, tagProduct is null ? null : inventoryLabels.GetTags( tagProduct ), QuickIds: quickIds,
				Delisted: delisted, MaximumQuantity: maximumQuantity, MinimumQuantity: minimumQuantity );
			heldProtectionReviews[caller.Id] = staged;
		}
		var currentProtection = CaptureDeliveryGuard();
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !currentProtection() ) return;
			ReceiveHeldProtectionReview( caller.Id, request, token, additions, available );
		}
	}

	private HeldProtectionReview TakeHeldProtectionReview( Connection caller, Guid token, bool unlock = false )
	{
		if ( caller is null || token == Guid.Empty || !heldProtectionReviews.TryGetValue( caller.Id, out var review )
			|| (review.UnlockIds is not null) != unlock || review.Token != token || !CurrentDiscardSession( caller, review.Admission ) ) return null;
		heldProtectionReviews.Remove( caller.Id );
		return review;
	}

	private void AbandonHeldProtection( Connection caller, Guid token ) => TakeHeldProtectionReview( caller, token );

	private void AbandonTaggedUnlock( Connection caller, Guid token ) => TakeHeldProtectionReview( caller, token, unlock: true );

	private void ConfirmTaggedUnlock( Connection caller, Guid token, bool french ) =>
		ConfirmProtectionReview( caller, token, french, unlock: true );

	private void ConfirmHeldProtection( Connection caller, Guid token, bool french ) =>
		ConfirmProtectionReview( caller, token, french, unlock: false );

	private void ConfirmProtectionBatch( Connection caller, Guid token, bool unlock, bool french, Guid request ) =>
		ConfirmPersonalLockReview( caller, token, french, request, unlock, depleted: false );

	// A committed result belongs to the original recipient even if the locks change again.
	private bool CurrentProtectionRecipient( Connection caller, object admission, Profile profile ) =>
		CurrentDiscardSession( caller, admission ) && Current == this && ReferenceEquals( profile, Accounts.Get( caller.Id ) );

	private void ConfirmPersonalLockReview( Connection caller, Guid token, bool french, Guid request, bool unlock, bool depleted )
	{
		if ( request == Guid.Empty || token == Guid.Empty || Current != this || caller is null
			|| !sessions.TryGetValue( caller.Id, out var admission ) || !CurrentDiscardSession( caller, admission ) ) return;
		var profile = Accounts.Get( caller.Id );
		if ( profile is null ) return;
		// A new profile in the same admission invalidates the review, not the recipient.
		if ( depleted )
		{
			if ( depletedReviews.TryGetValue( caller.Id, out var cleanup ) && cleanup.Token == token
				&& !ReferenceEquals( cleanup.Admission, admission ) ) return;
		}
		else if ( heldProtectionReviews.TryGetValue( caller.Id, out var pending ) && pending.Token == token
			&& !ReferenceEquals( pending.Admission, admission ) ) return;

		var result = depleted ? ConfirmDepletedReview( caller, token, french )
			: ConfirmProtectionReview( caller, token, french, unlock );
		if ( result is not { } counts || !CurrentProtectionRecipient( caller, admission, profile ) ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentProtectionRecipient( caller, admission, profile ) ) return;
			ReceiveProtectionBatchResult( caller.Id, request, counts.Changed, counts.Remaining );
		}
	}

	// Null means the underlying data was unavailable. A refused confirmation carries no counts.
	private (int Changed, int Remaining)? ConfirmProtectionReview( Connection caller, Guid token, bool french, bool unlock )
	{
		var review = TakeHeldProtectionReview( caller, token, unlock );
		if ( review is null ) return (-1, -1);
		if ( servicingDiscard ) return (-1, -1);
		if ( !TryReadProtectionProfile( caller, review.Admission, french, out var profile ) )
		{
			if ( inventoryDiscards.Any( job => ReferenceEquals( job.Admission, review.Admission ) ) ) return (-1, -1);
			return null;
		}

		if ( !ReferenceEquals( profile, review.Profile ) ) return RefuseChangedProtectionReview( caller, french );
		if ( review.Tag is not null && !RefreshProtectionTags( caller, review.Admission, profile ) ) return null;
		if ( review.Delisted is { } expected )
		{
			var sample = RealTime.NowDouble;
			if ( !double.IsFinite( sample ) || sample < review.IssuedAt || sample >= review.IssuedAt + 10
				|| !ReferenceEquals( review.Profile, profile ) ) return (-1, -1);
			var fresh = ReadDelistedProtectionScope( caller, review.Admission, profile );
			if ( fresh is null ) return null;
			if ( !ReferenceEquals( fresh.Shop, expected.Shop ) || !ReferenceEquals( fresh.Settings, expected.Settings )
				|| !fresh.Ids.SetEquals( expected.Ids ) )
			{
				Reply( caller, french ? "Catalogue modifié. Vérifiez à nouveau les protections."
					: "Catalog changed. Review your protections again." );
				return (-1, -1);
			}
		}
		var session = sessions[caller.Id];
		var locks = session.ProtectedDiscards;
		var limit = RpConfig.Current.MaxPersonalInventoryLocks;
		var now = RealTime.NowDouble;
		if ( double.IsFinite( now ) && now >= review.IssuedAt && now < review.IssuedAt + 10
			&& !heldProtectionReviews.ContainsKey( caller.Id ) && ReferenceEquals( profile, review.Profile )
			&& (unlock || limit == review.Limit) && ReferenceEquals( locks, review.Locks )
			&& (locks is null || locks.SetEquals( review.Original ))
			&& (review.Tag is null || ReferenceEquals( review.TagGeneration, inventoryLabels.GetTags( review.TagProduct ) ))
			&& review.Quantities.All( row => profile.Inventory.GetValueOrDefault( row.Key ) == row.Value ) )
		{
			if ( unlock )
			{
				if ( review.UnlockIds.SetEquals( HeldUnlockIds( profile, locks, review.Tag,
					review.Delisted?.Ids ?? review.QuickIds, review.MaximumQuantity, review.MinimumQuantity ) ) )
				{
					var remaining = new HashSet<string>( locks, StringComparer.Ordinal );
					remaining.ExceptWith( review.UnlockIds );
					session.ProtectedDiscards = remaining;
					var total = remaining.Count;
					ReplyProtectionRemoval( caller, review.Admission, profile, remaining, review.UnlockIds.Count, french );
					return (review.UnlockIds.Count, total);
				}
			}
			else
			{
				var proposed = ProjectHeldProtections( profile, locks, limit, out _, countOverflow: false,
					matches: ProtectionScope( review.Tag, review.Delisted?.Ids ?? review.QuickIds ),
					maximumQuantity: review.MaximumQuantity, minimumQuantity: review.MinimumQuantity );
				if ( proposed is not null && proposed.SetEquals( review.Quantities.Keys ) )
				{
					var total = proposed.Count;
					var added = ApplyHeldProtections( caller, proposed, limit, french );
					return (added, total);
				}
			}
		}

		return RefuseChangedProtectionReview( caller, french );
	}

	private (int Changed, int Remaining) RefuseChangedProtectionReview( Connection caller, bool french )
	{
		Reply( caller, french ? "Aperçu périmé. Vérifiez à nouveau les protections."
			: "Review expired or changed. Check your protections again." );
		return (-1, -1);
	}

	private static string ProtectionOverage( int count, int limit, bool french )
	{
		if ( count <= limit ) return "";
		return french ? $" | Dépassement : {count - limit}. Protections conservées."
			: $" | Over limit by {count - limit}. Existing locks kept.";
	}

	private void SendPairLockStatus( Connection caller, string first, string second, Guid request )
	{
		if ( request == Guid.Empty || Current != this || first == second
			|| !Purchase.ValidProduct( first ) || !Purchase.ValidProduct( second )
			|| !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		var settings = RpConfig.Current;
		var locks = sessions[caller.Id].ProtectedDiscards;
		var firstHeld = profile.Inventory.GetValueOrDefault( first );
		var secondHeld = profile.Inventory.GetValueOrDefault( second );
		var firstPersonal = locks?.Contains( first ) == true;
		var secondPersonal = locks?.Contains( second ) == true;
		// A depleted personal lock is still visible. Do not expose policy for arbitrary absent IDs.
		if ( firstHeld < 0 || secondHeld < 0 || (firstHeld == 0 && !firstPersonal) || (secondHeld == 0 && !secondPersonal) ) return;
		var firstServer = !settings.CanDiscardProduct( first );
		var secondServer = !settings.CanDiscardProduct( second );

		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentQuantityReader( caller, admission, profile, settings )
				|| !ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards )
				|| firstPersonal != (locks?.Contains( first ) == true) || secondPersonal != (locks?.Contains( second ) == true)
				|| firstHeld != profile.Inventory.GetValueOrDefault( first ) || secondHeld != profile.Inventory.GetValueOrDefault( second )
				|| firstServer != !settings.CanDiscardProduct( first ) || secondServer != !settings.CanDiscardProduct( second ) ) return;
			ReceivePairLockStatus( caller.Id, request, firstHeld, firstPersonal, firstServer, secondHeld, secondPersonal, secondServer );
		}
	}

	private void SendStackProtection( Connection caller, string id, Guid request )
	{
		if ( request == Guid.Empty || Current != this || !Purchase.ValidProduct( id )
			|| !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		DeliverStackProtection( caller, admission, profile, id, request, false );
	}

	private void DeliverStackProtection( Connection caller, object admission, Profile profile, string id, Guid request, bool reviewed )
	{
		var settings = RpConfig.Current;
		var locks = sessions[caller.Id].ProtectedDiscards;
		var held = profile.Inventory.GetValueOrDefault( id );
		var personal = locks?.Contains( id ) == true;
		if ( held < 0 || (!reviewed && held == 0 && !personal) ) return;
		// A reviewed mismatch can report depletion without revealing policy for an absent unlocked ID.
		bool ServerProtected() => (held > 0 || personal) && !settings.CanDiscardProduct( id );
		var serverProtected = ServerProtected();

		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentQuantityReader( caller, admission, profile, settings )
				|| !ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards ) || personal != (locks?.Contains( id ) == true)
				|| held != profile.Inventory.GetValueOrDefault( id ) || serverProtected != ServerProtected() ) return;
			if ( reviewed ) ReceiveReviewedProtectionResult( caller.Id, request, id, held, personal, serverProtected );
			else ReceiveStackProtection( caller.Id, request, id, held, personal, serverProtected );
		}
	}

	private void ShowProtectedSummary( Connection caller, bool french, Guid request = default )
	{
		if ( !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, french, out var profile, notifyPending: request == Guid.Empty )
			|| profile is null ) return;
		var existing = sessions[caller.Id].ProtectedDiscards;
		var total = existing?.Count ?? 0;
		var settings = RpConfig.Current;
		var held = 0;
		var serverHeld = 0;
		var unique = 0;
		long units = 0;
		foreach ( var item in profile.Inventory )
		{
			if ( item.Value <= 0 ) continue;
			var personal = existing?.Contains( item.Key ) == true;
			var server = !settings.CanDiscardProduct( item.Key );
			if ( personal )
			{
				held++;
				units += item.Value;
			}
			if ( server ) serverHeld++;
			if ( personal || server ) unique++;
		}
		var depleted = total - held;
		var limit = settings.MaxPersonalInventoryLocks;
		if ( request != Guid.Empty )
		{
			if ( !CurrentDiscardSession( caller, admission ) || !ReferenceEquals( profile, Accounts.Get( caller.Id ) )
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( existing, sessions[caller.Id].ProtectedDiscards ) ) return;
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentQuantityReader( caller, admission, profile, settings )
					|| !ReferenceEquals( existing, sessions[caller.Id].ProtectedDiscards )
					|| limit != settings.MaxPersonalInventoryLocks || total != (existing?.Count ?? 0)
					|| depleted != (existing?.Count( id => profile.Inventory.GetValueOrDefault( id ) <= 0 ) ?? 0) ) return;
				ReceiveProtectionCapacity( caller.Id, request, total, limit, depleted );
			}
			return;
		}
		var free = Math.Max( 0, limit - total );
		var excess = ProtectionOverage( total, limit, french );
		var fits = ProjectHeldProtections( profile, existing, limit ) is not null;
		if ( serverHeld > 0 )
		{
			Reply( caller, french
				? $"Piles en stock protégées par le serveur : {serverHeld} | Par vous : {held} | Total sans doublons : {unique}\nProtections personnelles | Unités protégées : {units} | Protections sans stock : {depleted} | Places libres : {free}/{limit}{excess} | Assez de place pour protéger toutes les piles en stock : {(fits ? "oui" : "non")}"
				: $"Held stacks protected by server: {serverHeld} | By you: {held} | Unique protected stacks: {unique}\nPersonal locks | Protected units: {units} | Depleted locks: {depleted} | Free slots: {free}/{limit}{excess} | Room to protect all held stacks: {(fits ? "yes" : "no")}" );
			return;
		}
		Reply( caller, french
			? $"Piles protégées en stock : {held} | Unités protégées : {units} | Protections sans stock : {depleted}\nPlaces libres : {free}/{limit}{excess} | Assez de place pour protéger toutes les piles en stock : {(fits ? "oui" : "non")}"
			: $"Protected held stacks: {held} | Protected units: {units} | Depleted locks: {depleted}\nFree slots: {free}/{limit}{excess} | Room to protect all held stacks: {(fits ? "yes" : "no")}" );
	}

	private void HandleHeldTagProtection( Connection caller, string tag, bool apply, bool french )
	{
		if ( !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, french, out var profile ) ) return;
		var settings = RpConfig.Current;
		bool CurrentReader() => CurrentQuantityReader( caller, admission, profile, settings )
			&& settings.Enabled( "Characters" ) && settings.Enabled( "Inventory" );
		if ( !ValidProtectionTag( tag ) )
		{
			ReplyIfCurrent( caller, french ? "Étiquette d’inventaire invalide." : "Invalid inventory tag.", CurrentReader );
			return;
		}

		var refreshed = inventoryLabels.TryRefresh( out _ );
		if ( !CurrentDiscardSession( caller, admission ) || !ReferenceEquals( settings, RpConfig.Current )
			|| !ReferenceEquals( profile, Accounts.Get( caller.Id ) )
			|| !TryReadProtectionProfile( caller, admission, french, out _ ) ) return;
		var publication = inventoryLabels.ActiveSnapshot;
		bool CurrentLabels() => CurrentReader() && ReferenceEquals( publication, inventoryLabels.ActiveSnapshot );
		if ( !refreshed )
		{
			ReplyIfCurrent( caller, french ? "Étiquettes d’inventaire indisponibles." : "Inventory tags unavailable.", CurrentLabels );
			return;
		}

		var session = sessions[caller.Id];
		var existing = session.ProtectedDiscards;
		var proposed = new HashSet<string>( StringComparer.Ordinal );
		if ( existing is not null ) proposed.UnionWith( existing );
		var limit = settings.MaxPersonalInventoryLocks;
		var free = Math.Max( 0, limit - proposed.Count );
		var matches = 0;
		var needed = 0;
		foreach ( var item in profile.Inventory )
		{
			if ( item.Value <= 0 || !Purchase.ValidProduct( item.Key )
				|| !MatchesProtectionTag( item.Key, tag ) ) continue;
			matches++;
			if ( existing?.Contains( item.Key ) == true ) continue;
			// Keep counting after overflow, but never publish a partial set.
			if ( ++needed <= free ) proposed.Add( item.Key );
		}

		if ( !apply || needed > free )
		{
			var summary = french
				? $"Piles correspondantes : {matches} | Protections à ajouter : {needed} | Places libres : {free}"
				: $"Matching stacks: {matches} | Protections needed: {needed} | Free slots: {free}";
			if ( limit < DiscardProtectionLimit ) summary += $"/{limit}" + ProtectionOverage( existing?.Count ?? 0, limit, french );
			if ( needed > free ) summary += french ? " | Limite dépassée. Aucune modification." : " | Limit exceeded. No changes made.";
			var locks = existing is null ? null : new HashSet<string>( existing, StringComparer.Ordinal );
			var holdings = new Dictionary<string, int>( profile.Inventory, StringComparer.Ordinal );
			ReplyIfCurrent( caller, summary, () => CurrentLabels() && limit == settings.MaxPersonalInventoryLocks
				&& ReferenceEquals( existing, session.ProtectedDiscards ) && (locks is null || locks.SetEquals( existing ))
				&& holdings.Count == profile.Inventory.Count
				&& profile.Inventory.All( row => holdings.TryGetValue( row.Key, out var amount ) && amount == row.Value ) );
			return;
		}

		if ( needed > 0 ) session.ProtectedDiscards = proposed;
		Reply( caller, french
			? $"Piles correspondantes : {matches} | Protections ajoutées : {needed}"
			: $"Matching stacks: {matches} | Protections added: {needed}" );
	}

	private static bool ValidQuickSlots( string first, string second, string third ) =>
		Purchase.ValidProduct( first ) && Purchase.ValidProduct( second ) && Purchase.ValidProduct( third )
		&& first != second && first != third && second != third;

	private bool CurrentQuantityReader( Connection caller, object admission, Profile profile, RpSettings settings ) =>
		Current == this && CurrentDiscardSession( caller, admission )
		&& ReferenceEquals( profile, Accounts.Get( caller.Id ) ) && ReferenceEquals( settings, RpConfig.Current )
		&& !inventoryDiscards.Any( job => ReferenceEquals( job.Admission, admission ) );

	private void SendQuickCounts( Connection caller, string first, string second, string third, Guid request )
	{
		if ( request == Guid.Empty || !BeginDiscardRequest( caller, out var admission )
			|| !ValidQuickSlots( first, second, third )
			|| !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		var settings = RpConfig.Current;
		int Held( string id ) => profile.Inventory.GetValueOrDefault( id );
		var a = Held( first );
		var b = Held( second );
		var c = Held( third );
		if ( a < 0 || b < 0 || c < 0 ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentQuantityReader( caller, admission, profile, settings )
				|| a != Held( first ) || b != Held( second ) || c != Held( third ) ) return;
			ReceiveQuickCounts( caller.Id, request, a, b, c );
		}
	}

	private void ShowQuickSet( Connection caller, string first, string second, string third, bool french )
	{
		if ( !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, french, out var profile ) || profile is null ) return;
		if ( !ValidQuickSlots( first, second, third ) )
		{
			Reply( caller, french ? "Choisissez trois identifiants d’objet distincts." : "Choose three distinct item IDs." );
			return;
		}

		var settings = RpConfig.Current;
		var locks = sessions[caller.Id].ProtectedDiscards;
		(int Held, bool Locked) Snapshot( string id ) =>
			(profile.Inventory.GetValueOrDefault( id ), locks?.Contains( id ) == true);
		var a = Snapshot( first );
		var b = Snapshot( second );
		var c = Snapshot( third );
		string Row( int slot, string id, (int Held, bool Locked) state )
		{
			var label = state.Locked
				? (french ? "Protégé" : "Protected")
				: (french ? "Non protégé" : "Unprotected");
			return $"{slot}. {id} × {state.Held} | {label}";
		}

		var heading = french ? "Protection contre la suppression pour cette session" : "Discard protection this session";
		var message = $"{heading}\n{Row( 1, first, a )}\n{Row( 2, second, b )}\n{Row( 3, third, c )}";
		ReplyIfCurrent( caller, message, () => CurrentDiscardSession( caller, admission )
			&& ReferenceEquals( profile, Accounts.Get( caller.Id ) ) && ReferenceEquals( settings, RpConfig.Current )
			&& ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards )
			&& !inventoryDiscards.Any( job => ReferenceEquals( job.Admission, admission ) )
			&& Snapshot( first ) == a && Snapshot( second ) == b && Snapshot( third ) == c );
	}

	private void ProtectHeldStackPair( Connection caller, string first, string second, bool french ) =>
		ProtectHeldSelection( caller, french, first, second );

	private void ProtectHeldSelection( Connection caller, bool french, params string[] ids )
	{
		if ( !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, french, out var profile ) ) return;

		ApplyHeldSelection( caller, profile, ids, french, page: false );
	}

	private void ProtectDisplayedPage( Connection caller, string first, string second, string third, string fourth, bool french, Guid request ) =>
		ProtectDisplayedPageCore( caller, new[] { first, second, third, fourth }, null, french, request );

	private void ProtectReviewedHeldPage( Connection caller, string first, string second, string third, string fourth,
		int a, int b, int c, int d, bool french, Guid request ) =>
		ProtectDisplayedPageCore( caller, new[] { first, second, third, fourth }, new[] { a, b, c, d }, french, request );

	private void ProtectDisplayedPageCore( Connection caller, string[] ids, int[] expected, bool french, Guid request )
	{
		if ( request == Guid.Empty || Current != this || !BeginDiscardRequest( caller, out var admission ) ) return;
		var readable = TryReadProtectionProfile( caller, admission, french, out var profile );
		if ( profile is null || !CurrentProtectionRecipient( caller, admission, profile ) ) return;
		var added = readable ? ApplyHeldSelection( caller, profile, ids, french, page: true, expected: expected ) : -1;
		if ( !CurrentProtectionRecipient( caller, admission, profile ) ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentProtectionRecipient( caller, admission, profile ) ) return;
			ReceiveHeldPageProtection( caller.Id, request, added );
		}
	}

	private static bool TrySelectionIds( string[] ids, bool page, out HashSet<string> selected )
	{
		selected = new( StringComparer.Ordinal );
		// Only a displayed page allows trailing empty strings. Pair and quick-set slots are mandatory.
		var count = ids.Length;
		if ( page )
			while ( count > 0 && ids[count - 1] == "" ) count--;
		for ( int index = 0; index < count; index++ )
		{
			var id = ids[index];
			if ( string.IsNullOrEmpty( id ) || !Purchase.ValidProduct( id ) || !selected.Add( id ) ) return false;
		}
		return count > 0;
	}

	private void SendHeldPageProtection( Connection caller, string first, string second, string third, string fourth, Guid request )
	{
		var ids = new[] { first, second, third, fourth };
		if ( request == Guid.Empty || Current != this || !BeginDiscardRequest( caller, out var admission )
			|| !TrySelectionIds( ids, true, out var selected )
			|| !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		var settings = RpConfig.Current;
		var locks = sessions[caller.Id].ProtectedDiscards;
		var counts = new int[selected.Count];
		int presentMask = 0, sessionMask = 0, serverMask = 0;
		for ( int i = 0; i < counts.Length; i++ )
		{
			var bit = 1 << i;
			var id = ids[i];
			counts[i] = profile.Inventory.GetValueOrDefault( id );
			if ( counts[i] < 0 ) return;
			if ( counts[i] > 0 ) presentMask |= bit;
			if ( locks?.Contains( id ) == true ) sessionMask |= bit;
			// Depleted personal locks remain visible. Absent unlocked IDs reveal no server policy.
			if ( ((presentMask | sessionMask) & bit) != 0 && !settings.CanDiscardProduct( id ) ) serverMask |= bit;
		}

		using ( Rpc.FilterInclude( caller ) )
		{
			if ( Current != this || !CurrentDiscardSession( caller, admission )
				|| !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) || !ReferenceEquals( settings, RpConfig.Current )
				|| !ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards )
				|| inventoryDiscards.Any( job => ReferenceEquals( job.Admission, admission ) ) ) return;
			for ( int i = 0; i < counts.Length; i++ )
			{
				var bit = 1 << i;
				var personal = (sessionMask & bit) != 0;
				var blocked = (serverMask & bit) != 0;
				if ( counts[i] != profile.Inventory.GetValueOrDefault( ids[i] )
					|| personal != (locks?.Contains( ids[i] ) == true)
					|| ((counts[i] > 0 || personal) && blocked != !settings.CanDiscardProduct( ids[i] )) ) return;
			}
			ReceiveHeldPageStatus( caller.Id, request, presentMask, sessionMask, serverMask );
		}
	}

	private void SendHeldPageQuantities( Connection caller, string first, string second, string third, string fourth, Guid request )
	{
		if ( request == Guid.Empty || Current != this || !BeginDiscardRequest( caller, out var admission )
			|| !TrySelectionIds( new[] { first, second, third, fourth }, true, out _ )
			|| !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		var settings = RpConfig.Current;
		int Held( string id ) => id == "" ? 0 : profile.Inventory.GetValueOrDefault( id );
		var a = Held( first );
		var b = Held( second );
		var c = Held( third );
		var d = Held( fourth );
		if ( a < 0 || b < 0 || c < 0 || d < 0 ) return;
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentQuantityReader( caller, admission, profile, settings )
				|| a != Held( first ) || b != Held( second ) || c != Held( third ) || d != Held( fourth ) ) return;
			ReceiveHeldPageQuantities( caller.Id, request, a, b, c, d );
		}
	}

	private int ApplyHeldSelection( Connection caller, Profile profile, string[] ids, bool french, bool page, int[] expected = null )
	{
		if ( !TrySelectionIds( ids, page, out var proposed ) || proposed.Any( id => profile.Inventory.GetValueOrDefault( id ) <= 0 ) )
		{
			if ( page ) return -1;
			Reply( caller, ids.Length == 3
				? (french ? "Choisissez trois objets distincts de votre inventaire." : "Choose three distinct items you hold.")
				: (french ? "Choisissez deux objets distincts de votre inventaire." : "Choose two distinct items you hold.") );
			return -1;
		}

		// Compare in displayed order before unioning any existing locks, including already protected rows.
		if ( expected is not null )
		{
			if ( expected.Length != ids.Length ) return -1;
			for ( int i = 0; i < ids.Length; i++ )
			{
				if ( ids[i] == "" )
				{
					if ( expected[i] != 0 ) return -1;
				}
				else if ( expected[i] <= 0 || profile.Inventory.GetValueOrDefault( ids[i] ) != expected[i] ) return -1;
			}
		}

		var count = proposed.Count;
		var session = sessions[caller.Id];
		var existing = session.ProtectedDiscards;
		if ( existing is not null ) proposed.UnionWith( existing );
		var limit = RpConfig.Current.MaxPersonalInventoryLocks;
		var added = proposed.Count - (existing?.Count ?? 0);
		if ( added > 0 && proposed.Count > limit )
		{
			Reply( caller, french
				? $"Limite de {limit} protections par session dépassée. Aucune modification."
				: $"This would exceed the session limit of {limit} protections. No changes made." );
			return -1;
		}

		if ( added > 0 ) session.ProtectedDiscards = proposed;
		Reply( caller, french
			? $"Protections ajoutées : {added} | Déjà protégés : {count - added}"
			: $"Protections added: {added} | Already protected: {count - added}" );
		return added;
	}

	private void ProtectAllHeldStacks( Connection caller, bool french )
	{
		if ( !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, french, out var profile ) ) return;
		var session = sessions[caller.Id];


		var limit = RpConfig.Current.MaxPersonalInventoryLocks;
		var proposed = ProjectHeldProtections( profile, session.ProtectedDiscards, limit );
		if ( proposed is null )
		{
			Reply( caller, french
				? $"Limite de {limit} protections par session dépassée. Aucune modification."
				: $"This would exceed the session limit of {limit} protections. Nothing changed." );
			return;
		}

		ApplyHeldProtections( caller, proposed, limit, french );
	}

	private int ApplyHeldProtections( Connection caller, HashSet<string> proposed, int limit, bool french )
	{
		var session = sessions[caller.Id];
		var added = proposed.Count - (session.ProtectedDiscards?.Count ?? 0);
		if ( added > 0 ) session.ProtectedDiscards = proposed;
		Reply( caller, french
			? $"Protections ajoutées : {added} | Total pour cette session : {proposed.Count}/{limit}"
			: $"Protections added: {added} | Session total: {proposed.Count}/{limit}" );
		return added;
	}

	private static string ServerProtectedAfterUnlock( string id, bool french ) =>
		french ? $"{id} | Protection personnelle retirée. Le serveur interdit toujours la suppression."
			: $"{id} | Personal lock removed. The server still blocks discard.";

	private void RemoveDepletedProtection( Connection caller, string id, bool french )
	{
		if ( !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, french, out var profile ) ) return;
		if ( !Purchase.ValidProduct( id ) )
		{
			Reply( caller, french ? "Identifiant de produit invalide." : "Invalid product ID." );
			return;
		}

		// The picker may predate a purchase. Only the current inventory can establish depletion.
		if ( profile?.Inventory is not { } inventory ) return;
		var quantity = inventory.GetValueOrDefault( id );
		if ( quantity != 0 )
		{
			Reply( caller, french
				? $"{id} | Quantité non nulle. Protection inchangée."
				: $"{id} | Quantity is not zero. Protection unchanged." );
			return;
		}

		var removed = sessions[caller.Id].ProtectedDiscards?.Remove( id ) == true;
		if ( removed && !RpConfig.Current.CanDiscardProduct( id ) )
		{
			Reply( caller, ServerProtectedAfterUnlock( id, french ) );
			return;
		}
		Reply( caller, removed
			? (french ? $"{id} | Protection retirée." : $"{id} | Discard protection removed.")
			: (french ? $"{id} | Aucune protection à retirer." : $"{id} | No discard protection to remove.") );
	}

	private sealed record DepletedReview( Guid Token, object Admission, Profile Profile, HashSet<string> Locks,
		Dictionary<string, int> Quantities, double IssuedAt );

	private readonly Dictionary<Guid, DepletedReview> depletedReviews = new();

	private void SendDepletedRemoval( Connection caller, Guid request )
	{
		if ( request == Guid.Empty || !BeginDiscardRequest( caller, out var admission ) ) return;
		depletedReviews.Remove( caller.Id );
		if ( !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		var now = RealTime.NowDouble;
		if ( !double.IsFinite( now ) || now + 10 <= now ) return;
		// Retain at most one short-lived review per current admission without a timer.
		foreach ( var pair in depletedReviews.ToArray() )
			if ( !ReferenceEquals( sessions.GetValueOrDefault( pair.Key ), pair.Value.Admission )
				|| now < pair.Value.IssuedAt || now >= pair.Value.IssuedAt + 10 )
				depletedReviews.Remove( pair.Key );

		var locks = sessions[caller.Id].ProtectedDiscards;
		var quantities = new Dictionary<string, int>( StringComparer.Ordinal );
		var count = 0;
		if ( locks is not null )
		{
			if ( locks.Count > DiscardProtectionLimit ) return;
			foreach ( var id in locks )
			{
				var held = profile.Inventory.GetValueOrDefault( id );
				if ( !Purchase.ValidProduct( id ) || held < 0 ) return;
				quantities.Add( id, held );
				if ( held == 0 ) count++;
			}
		}

		var settings = RpConfig.Current;
		bool CurrentSnapshot() => CurrentQuantityReader( caller, admission, profile, settings ) && !servicingDiscard
			&& ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards )
			&& (locks?.Count ?? 0) == quantities.Count
			&& quantities.All( row => locks.Contains( row.Key ) && profile.Inventory.GetValueOrDefault( row.Key ) == row.Value );

		if ( !CurrentSnapshot() || depletedReviews.ContainsKey( caller.Id ) ) return;
		var token = count == 0 ? Guid.Empty : Guid.NewGuid();
		DepletedReview staged = null;
		if ( count > 0 )
		{
			staged = new( token, admission, profile, locks, quantities, now );
			depletedReviews[caller.Id] = staged;
		}

		using ( Rpc.FilterInclude( caller ) )
		{
			// Empty results also yield to a newer review on this admission.
			if ( !CurrentSnapshot() || !ReferenceEquals( staged, depletedReviews.GetValueOrDefault( caller.Id ) ) ) return;
			if ( staged is not null )
			{
				var delivery = RealTime.NowDouble;
				if ( !double.IsFinite( delivery ) || delivery < staged.IssuedAt || delivery >= staged.IssuedAt + 10 ) return;
			}
			ReceiveDepletedRemoval( caller.Id, request, token, count );
		}
	}

	private DepletedReview TakeDepletedReview( Connection caller, Guid token )
	{
		if ( caller is null || token == Guid.Empty || !depletedReviews.TryGetValue( caller.Id, out var review )
			|| review.Token != token || !CurrentDiscardSession( caller, review.Admission ) ) return null;
		depletedReviews.Remove( caller.Id );
		return review;
	}

	private void AbandonDepletedRemoval( Connection caller, Guid token ) => TakeDepletedReview( caller, token );

	private void ConfirmDepletedRemoval( Connection caller, Guid token, bool french ) =>
		ConfirmDepletedReview( caller, token, french );

	private (int Changed, int Remaining)? ConfirmDepletedReview( Connection caller, Guid token, bool french )
	{
		var review = TakeDepletedReview( caller, token );
		if ( review is null || servicingDiscard ) return (-1, -1);
		if ( !TryReadProtectionProfile( caller, review.Admission, french, out var profile ) )
		{
			if ( inventoryDiscards.Any( job => ReferenceEquals( job.Admission, review.Admission ) ) ) return (-1, -1);
			return null;
		}

		var now = RealTime.NowDouble;
		var locks = sessions[caller.Id].ProtectedDiscards;
		if ( !double.IsFinite( now ) || now < review.IssuedAt || now >= review.IssuedAt + 10
			|| !ReferenceEquals( profile, review.Profile ) || !ReferenceEquals( locks, review.Locks )
			|| locks.Count != review.Quantities.Count || depletedReviews.ContainsKey( caller.Id )
			|| review.Quantities.Any( row => !locks.Contains( row.Key )
				|| profile.Inventory.GetValueOrDefault( row.Key ) != row.Value ) )
		{
			return RefuseChangedProtectionReview( caller, french );
		}

		// Only personal locks captured at zero are eligible. Server policy remains independent.
		var removed = locks.RemoveWhere( id => review.Quantities[id] == 0 );
		var remaining = locks.Count;
		ReplyProtectionRemoval( caller, review.Admission, profile, locks, removed, french );
		return (removed, remaining);
	}

	private void RemoveDepletedProtections( Connection caller, bool french )
	{
		if ( !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, french, out var profile ) ) return;

		var ids = sessions[caller.Id].ProtectedDiscards;
		var removed = ids?.RemoveWhere( id => profile.Inventory.GetValueOrDefault( id ) == 0 ) ?? 0;
		ReplyProtectionRemoval( caller, admission, profile, ids, removed, french );
	}

	private void ReplyProtectionRemoval( Connection caller, object admission, Profile profile, HashSet<string> locks, int removed, bool french )
	{
		var settings = RpConfig.Current;
		var limit = settings.MaxPersonalInventoryLocks;
		var snapshot = locks is null ? null : new HashSet<string>( locks, StringComparer.Ordinal );
		var remaining = snapshot?.Count ?? 0;
		bool CurrentTotal() => CurrentProtectionRecipient( caller, admission, profile )
			&& ReferenceEquals( settings, RpConfig.Current ) && limit == settings.MaxPersonalInventoryLocks
			&& ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards )
			&& (snapshot is null || snapshot.SetEquals( locks ));
		ReplyIfCurrent( caller, french
			? $"Protections retirées : {removed} | Total pour cette session : {remaining}/{limit}"
			: $"Protections removed: {removed} | Session total: {remaining}/{limit}", CurrentTotal );
	}

	private void SendLargestStackChoices( Connection caller, int page, Guid request ) =>
		SendRankedStackChoices( caller, page, request, StackChoiceScope.Largest );

	private void SendSmallestStackChoices( Connection caller, int page, Guid request ) =>
		SendRankedStackChoices( caller, page, request, StackChoiceScope.Smallest );

	private void SendUnprotectedChoices( Connection caller, int page, Guid request ) =>
		SendRankedStackChoices( caller, page, request, StackChoiceScope.Unprotected );

	private enum StackChoiceScope { Largest, Smallest, Unprotected }

	private void SendRankedStackChoices( Connection caller, int page, Guid request, StackChoiceScope scope )
	{
		const int size = 4;
		if ( request == Guid.Empty || page < 1 || page > int.MaxValue / size
			|| !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		var settings = RpConfig.Current;
		var unprotectedOnly = scope == StackChoiceScope.Unprotected;
		var locks = unprotectedOnly ? sessions[caller.Id].ProtectedDiscards : null;
		var excluded = locks is null ? null : new HashSet<string>( locks, StringComparer.Ordinal );
		var ranked = scope == StackChoiceScope.Smallest
			? profile.Inventory.Where( item => item.Value > 0 )
				.OrderBy( item => item.Value ).ThenBy( item => item.Key, StringComparer.Ordinal )
			: InventoryPage.Largest( profile.Inventory, excluded );
		var rankedPage = ranked.Skip( (page - 1) * size ).Take( size );
		var selected = rankedPage.ToArray();
		bool CurrentPageReader() => CurrentQuantityReader( caller, admission, profile, settings )
			&& (!unprotectedOnly || (ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards )
				&& (locks is null || excluded.SetEquals( locks ))));
		if ( selected.Any( item => !Purchase.ValidProduct( item.Key ) ) || !CurrentPageReader() ) return;

		string Slot( int index ) => index < selected.Length ? selected[index].Key : "";
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentPageReader() || !selected.SequenceEqual( rankedPage ) ) return;
			if ( unprotectedOnly )
				ReceiveUnprotectedChoices( caller.Id, request, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
			else if ( scope == StackChoiceScope.Smallest )
				ReceiveSmallestStackChoices( caller.Id, request, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
			else
				ReceiveLargestStackChoices( caller.Id, request, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
		}
	}
	private void SendDepletedLocks( Connection caller, int page, Guid request )
	{
		const int size = 4;
		if ( request == Guid.Empty || page < 1 || page > DiscardProtectionLimit / size
			|| !BeginDiscardRequest( caller, out var admission ) ) return;

		var readable = TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false );
		if ( profile is null || !CurrentProtectionRecipient( caller, admission, profile ) ) return;
		var settings = RpConfig.Current;
		var ids = sessions[caller.Id].ProtectedDiscards;
		// Keep the empty reply that clears prior rows when protection reads are unavailable.
		string DepletedPage() => !readable || ids is null ? "" : string.Join( "\n", ids
			.Where( id => Purchase.ValidProduct( id ) && profile.Inventory.GetValueOrDefault( id ) == 0 )
			.OrderBy( id => id, StringComparer.Ordinal )
			.Skip( (page - 1) * size ).Take( size ) );

		var rows = DepletedPage();
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentProtectionRecipient( caller, admission, profile ) || !ReferenceEquals( settings, RpConfig.Current )
				|| !ReferenceEquals( ids, sessions[caller.Id].ProtectedDiscards )
				|| (readable && inventoryDiscards.Any( job => ReferenceEquals( job.Admission, admission ) ))
				|| rows != DepletedPage() ) return;
			ReceiveDepletedLocks( caller.Id, request, page, rows );
		}
	}

	private void ShowReclaimableStacks( Connection caller, int page, bool french, Guid? request = null )
	{
		var size = request.HasValue ? 4 : 3;
		if ( request.HasValue && (request == Guid.Empty || page < 1 || page > int.MaxValue / size) ) return;
		if ( !BeginDiscardRequest( caller, out var admission ) ) return;
		var readable = TryReadProtectionProfile( caller, admission, french, out var profile, notifyPending: false );
		var settings = RpConfig.Current;
		bool Enabled() => settings?.Enabled( "Characters" ) == true && settings.Enabled( "Inventory" )
			&& settings.Enabled( "InventoryDiscard" );
		if ( !readable || profile is null || !Enabled() || inventoryDiscards.Count >= MaxPendingDiscards )
		{
			if ( request.HasValue || !CurrentProtectionRecipient( caller, admission, profile ) ) return;
			PendingDiscard Pending() => inventoryDiscards.FirstOrDefault( job => ReferenceEquals( job.Admission, admission ) );
			var pending = Pending();
			var unavailable = pending is not null
				? (french ? "Suppression en cours. Réessayez après confirmation." : "Discard pending. Try again after confirmation.")
				: (french ? "Vérification indisponible. Réessayez plus tard." : "Stack review unavailable. Try again later.");
			ReplyIfCurrent( caller, unavailable, () => CurrentProtectionRecipient( caller, admission, profile )
				&& ReferenceEquals( settings, RpConfig.Current ) && ReferenceEquals( pending, Pending() )
				&& (pending is not null || profile is null || !Enabled() || inventoryDiscards.Count >= MaxPendingDiscards) );
			return;
		}
		bool CurrentReader() => CurrentQuantityReader( caller, admission, profile, settings )
			&& Enabled() && inventoryDiscards.Count < MaxPendingDiscards;
		if ( page < 1 || page > int.MaxValue / size )
		{
			ReplyIfCurrent( caller, french ? "Page invalide." : "Invalid page.", CurrentReader );
			return;
		}

		var limit = DiscardLimit( settings );
		var locks = sessions[caller.Id].ProtectedDiscards;
		var eligiblePage = profile.Inventory
			.Where( item => item.Value >= 1 && item.Value <= limit && Purchase.ValidProduct( item.Key ) && settings.CanDiscardProduct( item.Key )
				&& locks?.Contains( item.Key ) != true && profile.Sequence <= int.MaxValue - 1 - item.Value )
			.OrderBy( item => item.Value ).ThenBy( item => item.Key, StringComparer.Ordinal )
			.Skip( (page - 1) * size ).Take( size );
		var rows = eligiblePage.ToArray();

		var reviewedLocks = locks is null ? null : new HashSet<string>( locks, StringComparer.Ordinal );
		bool CurrentPage() => CurrentReader() && DiscardLimit( settings ) == limit
			&& ReferenceEquals( locks, sessions[caller.Id].ProtectedDiscards )
			&& (locks is null || reviewedLocks.SetEquals( locks )) && rows.SequenceEqual( eligiblePage );
		if ( !CurrentReader() ) return;
		if ( request is Guid nonce )
		{
			string Slot( int index ) => index < rows.Length ? rows[index].Key : "";
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentPage() ) return;
				ReceiveReclaimableChoices( caller.Id, nonce, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
			}
			return;
		}
		var message = rows.Length > 0 ? string.Join( "\n", rows.Select( item => $"{item.Key} × {item.Value}" ) )
			: page == 1 ? (french ? "Aucune pile non protégée à supprimer en une fois." : "No unprotected stacks fit one discard.")
			: (french ? "Aucune pile sur cette page." : "No stacks on this page.");
		ReplyIfCurrent( caller, message, CurrentPage );
	}

	private static IEnumerable<string> PersonalLockPage( HashSet<string> ids, int skip, int size ) =>
		ids.OrderBy( key => key, StringComparer.Ordinal ).Skip( skip ).Take( size );

	private void SendPersonalLockChoices( Connection caller, int page, Guid request )
	{
		const int size = 4;
		if ( request == Guid.Empty || page < 1 || page > DiscardProtectionLimit / size
			|| !BeginDiscardRequest( caller, out var admission )
			|| !TryReadProtectionProfile( caller, admission, false, out var profile, notifyPending: false )
			|| profile is null ) return;

		var settings = RpConfig.Current;
		var ids = sessions[caller.Id].ProtectedDiscards;
		IEnumerable<string> PageIds() => ids is null ? Array.Empty<string>() : PersonalLockPage( ids, (page - 1) * size, size );
		var selected = PageIds().ToArray();
		if ( selected.Any( id => !Purchase.ValidProduct( id ) ) || !CurrentQuantityReader( caller, admission, profile, settings )
			|| !ReferenceEquals( ids, sessions[caller.Id].ProtectedDiscards ) ) return;

		string Slot( int index ) => index < selected.Length ? selected[index] : "";
		using ( Rpc.FilterInclude( caller ) )
		{
			if ( !CurrentQuantityReader( caller, admission, profile, settings )
				|| !ReferenceEquals( ids, sessions[caller.Id].ProtectedDiscards )
				|| !selected.SequenceEqual( PageIds(), StringComparer.Ordinal ) ) return;
			ReceivePersonalLockChoices( caller.Id, request, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
		}
	}

	private void ShowProtectedStacks( Connection caller, int page, bool french, (int Minimum, int Maximum)? range = null, Guid? choices = null )
	{
		if ( choices.HasValue && (choices == Guid.Empty || page is < 1 or > 16 || range is not { } boundsForChoices
			|| boundsForChoices.Minimum < 0 || boundsForChoices.Maximum > 9999 || boundsForChoices.Minimum > boundsForChoices.Maximum) ) return;
		if ( !BeginDiscardRequest( caller, out var admission ) ) return;
		var readable = TryReadProtectionProfile( caller, admission, french, out var profile, notifyPending: false );
		var settings = RpConfig.Current;
		bool CurrentReader() => CurrentProtectionRecipient( caller, admission, profile )
			&& ReferenceEquals( settings, RpConfig.Current ) && settings?.Enabled( "Characters" ) == true
			&& settings.Enabled( "Inventory" );
		if ( profile is null || !CurrentReader() ) return;
		if ( !readable )
		{
			if ( choices.HasValue ) return;
			var pending = inventoryDiscards.FirstOrDefault( job => ReferenceEquals( job.Admission, admission ) );
			if ( pending is not null )
				ReplyIfCurrent( caller, french ? "Suppression en cours. Réessayez après confirmation."
					: "Discard pending. Try again after confirmation.",
					() => CurrentReader() && inventoryDiscards.Any( job => ReferenceEquals( pending, job ) ) );
			return;
		}

		var ids = sessions[caller.Id].ProtectedDiscards;
		// Keep depleted locks in the snapshot, including those outside the displayed page.
		var quantities = ids?.ToDictionary( id => id,
			id => (Held: profile.Inventory.GetValueOrDefault( id ), CanDiscard: settings.CanDiscardProduct( id )), StringComparer.Ordinal );
		bool CurrentPage() => CurrentReader() && !inventoryDiscards.Any( job => ReferenceEquals( job.Admission, admission ) )
			&& ReferenceEquals( ids, sessions[caller.Id].ProtectedDiscards )
			&& (ids is null || (ids.Count == quantities.Count && quantities.All( row =>
				ids.Contains( row.Key ) && profile.Inventory.GetValueOrDefault( row.Key ) == row.Value.Held
				&& settings.CanDiscardProduct( row.Key ) == row.Value.CanDiscard )));

		const int size = 4;
		if ( page < 1 || page > (DiscardProtectionLimit + size - 1) / size )
		{
			ReplyIfCurrent( caller, french ? "Page invalide." : "Invalid page.", CurrentPage );
			return;
		}

		if ( range is { } bounds && (bounds.Minimum < 0 || bounds.Maximum > 9999 || bounds.Minimum > bounds.Maximum) )
		{
			ReplyIfCurrent( caller, french ? "Indiquez une plage de quantités de 0 à 9999."
				: "Enter a quantity range from 0 to 9999.", CurrentPage );
			return;
		}

		var matches = ids;
		if ( ids is not null && range is { } filter )
			matches = new HashSet<string>( ids.Where( id => quantities[id].Held >= filter.Minimum
				&& quantities[id].Held <= filter.Maximum ), StringComparer.Ordinal );

		var skip = (page - 1) * size;
		if ( choices is Guid request )
		{
			var selected = matches is null ? Array.Empty<string>() : PersonalLockPage( matches, skip, size ).ToArray();
			if ( selected.Any( id => !Purchase.ValidProduct( id ) ) ) return;
			string Slot( int index ) => index < selected.Length ? selected[index] : "";
			using ( Rpc.FilterInclude( caller ) )
			{
				if ( !CurrentPage() ) return;
				ReceivePersonalLockChoices( caller.Id, request, Slot( 0 ), Slot( 1 ), Slot( 2 ), Slot( 3 ) );
			}
			return;
		}

		if ( ids is null || ids.Count == 0 )
		{
			ReplyIfCurrent( caller, french ? "Aucune protection pour cette session." : "No protected items this session.", CurrentPage );
			return;
		}
		if ( matches.Count == 0 )
		{
			ReplyIfCurrent( caller, french ? "Aucune pile protégée dans cette plage de quantités."
				: "No protected stacks in this quantity range.", CurrentPage );
			return;
		}
		if ( skip >= matches.Count )
		{
			ReplyIfCurrent( caller, french ? "Aucun objet sur cette page." : "No items on that page.", CurrentPage );
			return;
		}

		// Protection survives depletion. Page the session IDs, not the current inventory.
		var rows = new List<string>( size + 2 );
		var depleted = false;
		foreach ( var id in PersonalLockPage( matches, skip, size ) )
		{
			var quantity = quantities[id].Held;
			var label = quantities[id].CanDiscard ? "" : (french ? " | Aussi protégé par le serveur" : " | Also protected by server");
			rows.Add( $"{id} × {quantity}{label}" );
			if ( quantity == 0 ) depleted = true;
		}
		if ( depleted )
			rows.Add( french
				? "Quantité zéro : vous pouvez retirer la protection avec l’ID exact."
				: "Zero quantity? You can still unprotect the item using its exact ID." );
		if ( matches.Count > skip + size )
			rows.Add( french ? $"Page suivante : {page + 1}" : $"Next page: {page + 1}" );
		ReplyIfCurrent( caller, string.Join( "\n", rows ), CurrentPage );
	}

	private void HandleDiscardProtection( Connection caller, string id, bool? enabled, bool french,
		int? expectedCount = null, bool expectedPersonal = false, Guid request = default )
	{
		if ( !BeginDiscardRequest( caller, out var admission ) || !Purchase.ValidProduct( id )
			|| !TryReadProtectionProfile( caller, admission, french, out var profile ) ) return;
		var session = sessions[caller.Id];
		// Only the legacy routes omit the review. Depleted locks have a separate removal path.
		if ( expectedCount is int reviewed )
		{
			if ( Current != this || profile is null ) return;
			if ( reviewed <= 0 || profile.Inventory.GetValueOrDefault( id ) != reviewed
				|| (session.ProtectedDiscards?.Contains( id ) == true) != expectedPersonal )
			{
				if ( request != Guid.Empty && reviewed > 0 )
				{
					DeliverStackProtection( caller, admission, profile, id, request, true );
					return;
				}
				Reply( caller, french
					? "La quantité ou la protection a changé. Vérifiez à nouveau la pile."
					: "The quantity or protection changed. Check the stack again." );
				return;
			}
		}
		if ( enabled == true )
		{
			if ( profile.Inventory.GetValueOrDefault( id ) <= 0 )
			{
				Reply( caller, french ? "Objet absent de votre inventaire." : "Item not held." );
				return;
			}
			var ids = session.ProtectedDiscards ??= new( StringComparer.Ordinal );
			var limit = RpConfig.Current.MaxPersonalInventoryLocks;
			if ( ids.Count >= limit && !ids.Contains( id ) )
			{
				if ( ids.Count > limit )
				{
					Reply( caller, (french ? $"Limite : {limit}" : $"Limit: {limit}") + ProtectionOverage( ids.Count, limit, french ) );
					return;
				}
				Reply( caller, french
					? $"Limite de {limit} objets protégés par session atteinte. Retirez une protection pour en ajouter une autre."
					: $"Session limit of {limit} protected items reached. Unprotect an item to add another." );
				return;
			}
			ids.Add( id );
		}
		else if ( enabled == false )
		{
			var removed = session.ProtectedDiscards?.Remove( id ) == true;
			if ( removed && request == Guid.Empty && !RpConfig.Current.CanDiscardProduct( id ) )
			{
				Reply( caller, ServerProtectedAfterUnlock( id, french ) );
				return;
			}
		}

		if ( request != Guid.Empty )
		{
			DeliverStackProtection( caller, admission, profile, id, request, true );
			return;
		}

		var active = session.ProtectedDiscards?.Contains( id ) == true;
		Reply( caller, french
			? $"{id} | Protection contre la suppression pour cette session : {(active ? "activée" : "désactivée")}."
			: $"{id} | Discard protection for this session: {(active ? "on" : "off")}." );
	}

	private void DiscardInventory( Connection caller, string id, int quantity, string requestId, int? expectedCount = null )
	{
		if ( !BeginDiscardRequest( caller, out var admission ) ) return;
		if ( quantity is < 1 or > MaxDiscardQuantity || !Purchase.ValidProduct( id )
			|| requestId is not { Length: 32 } || !Guid.TryParseExact( requestId, "N", out var request )
			|| request == Guid.Empty ) return;

		var profile = Accounts.Get( caller.Id );
		if ( !RpConfig.EnsureLoaded() ) return;
		var settings = RpConfig.Current;
		var job = new PendingDiscard
		{
			Caller = caller, Admission = admission, Settings = settings, Expected = profile,
			Product = id, Request = request, Quantity = quantity, LastProgress = RealTime.NowDouble
		};
		if ( !CurrentStack( job ) || !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) ) return;
		var session = sessions[caller.Id];
		var pending = inventoryDiscards.FirstOrDefault( queued => ReferenceEquals( queued.Admission, session ) );
		if ( pending is not null )
		{
			if ( pending.Request == request && pending.Product == id && pending.Quantity == quantity )
				ReportDiscardPending( pending, true );
			return;
		}
		if ( StopDisabledDiscard( job ) ) return;
		// A queued request may already have reduced the stack. Only compare a new admission.
		// Null is exclusive to the legacy route. The reviewed RPC always supplies an integer.
		var held = profile.Inventory.GetValueOrDefault( id );
		var refusal = quantity > DiscardLimit( settings ) ? DrnDiscardRefusal.OverLimit
			: expectedCount is int reviewed && (reviewed <= 0 || held != reviewed) ? DrnDiscardRefusal.AmountChanged
			: session.ProtectedDiscards?.Contains( id ) == true ? DrnDiscardRefusal.Locked
			: held < quantity || held - EquippedUnits( caller, id ) < quantity ? DrnDiscardRefusal.NotOwned
			: inventoryDiscards.Count >= MaxPendingDiscards || profile.Sequence > int.MaxValue - 1 - quantity ? DrnDiscardRefusal.Unavailable
			: DrnDiscardRefusal.None;
		if ( refusal != DrnDiscardRefusal.None )
		{
			FinishDiscard( job, refusal );
			return;
		}
		// Only accepted work may survive a strict cap-only reduction. New requests use the exact snapshot.
		if ( !ReferenceEquals( profile, Accounts.Get( caller.Id ) ) || !CurrentStack( job ) ) return;
		job.DiscardContinuity = settings.DiscardContinuity;
		inventoryDiscards.Enqueue( job );
	}

	private void ReportDiscardPending( PendingDiscard job, bool retry )
	{
		// Match the client timeout clock. A retry can request an earlier update,
		// without extending the job or changing its place in the queue.
		var now = RealTime.NowDouble;
		// Until the first write, this may be a replay of an already finished request.
		if ( job.Removed <= 0 || job.Removed >= job.Quantity
			|| !double.IsFinite( now ) || !double.IsFinite( job.LastProgress )
			|| now - job.LastProgress < (retry ? 1 : 5) || !CurrentStack( job )
			|| !ReferenceEquals( Accounts.Get( job.Caller.Id ), job.Expected ) ) return;

		var expected = job.Expected;
		var removed = job.Removed;
		job.LastProgress = now;
		using ( Rpc.FilterInclude( job.Caller ) )
		{
			if ( !CurrentStack( job ) || Current != this || !ReferenceEquals( expected, Accounts.Get( job.Caller.Id ) )
				|| !ReferenceEquals( expected, job.Expected ) || job.Removed != removed || job.LastProgress != now
				|| !inventoryDiscards.Any( queued => ReferenceEquals( queued, job ) ) ) return;
			ReceiveDiscardPending( job.Caller.Id, job.Request, job.Product, removed );
		}
	}

	// A policy replacement may stop a queued prefix. Return only the already confirmed count.
	private bool StopDisabledDiscard( PendingDiscard job )
	{
		var settings = RpConfig.Current;
		if ( settings is null ) return true;
		var disabled = !settings.Enabled( "InventoryDiscard" );
		var serverProtected = !settings.CanDiscardProduct( job.Product );
		if ( !disabled && !serverProtected ) return false;
		if ( !settings.Enabled( "Characters" ) || !settings.Enabled( "Inventory" )
			|| !CurrentDiscardSession( job.Caller, job.Admission ) ) return true;
		// A stop can follow a committed debit before job.Expected advances.
		var profile = Accounts.Get( job.Caller.Id );
		var remaining = profile.Inventory.GetValueOrDefault( job.Product );
		using ( Rpc.FilterInclude( job.Caller ) )
		{
			if ( !CurrentDiscardSession( job.Caller, job.Admission ) || Current != this
				|| !ReferenceEquals( settings, RpConfig.Current ) || !ReferenceEquals( profile, Accounts.Get( job.Caller.Id ) ) ) return true;
			ReceiveInventoryDiscard( job.Caller.Id, job.Request, job.Product, job.Removed, remaining,
				(int)(job.Removed >= job.Quantity ? DrnDiscardRefusal.None : disabled ? DrnDiscardRefusal.Disabled : DrnDiscardRefusal.Protected) );
		}
		return true;
	}

	// Final reply. Without a reason, a short result means the stack or profile changed while units were being removed.
	private void FinishDiscard( PendingDiscard job, DrnDiscardRefusal refusal = DrnDiscardRefusal.None )
	{
		if ( !CurrentStack( job ) ) return;
		var profile = Accounts.Get( job.Caller.Id );
		var remaining = profile.Inventory.GetValueOrDefault( job.Product );
		using ( Rpc.FilterInclude( job.Caller ) )
		{
			if ( !CurrentStack( job ) || Current != this || !ReferenceEquals( profile, Accounts.Get( job.Caller.Id ) ) ) return;
			if ( refusal == DrnDiscardRefusal.None && job.Removed < job.Quantity ) refusal = DrnDiscardRefusal.AmountChanged;
			ReceiveInventoryDiscard( job.Caller.Id, job.Request, job.Product, job.Removed, remaining, (int)refusal );
		}
	}

	// Round-robin, one v4 create and exact readback at most per host update.
	private void AdvanceInventoryDiscard()
	{
		if ( servicingDiscard || inventoryDiscards.Count == 0 ) return;
		var job = inventoryDiscards.Dequeue();

		servicingDiscard = true;
		try
		{
			if ( StopDisabledDiscard( job ) || !CurrentStack( job ) ) return;
			var caller = job.Caller;
			if ( Accounts is not IInventoryDebitSession debits || !ReferenceEquals( job.Expected, Accounts.Get( caller.Id ) ) )
			{
				FinishDiscard( job );
				return;
			}

			// The first durable row spends the request across restarts, even when
			// a retry changes product or quantity after an interrupted prefix.
			var receipt = job.Removed == 0
				? new Guid( SHA256.HashData( Encoding.UTF8.GetBytes( $"discard/{job.Expected.Account:X16}/{job.Request:N}" ) )[..16] )
				: Guid.NewGuid();
			if ( StopDisabledDiscard( job ) || !CurrentStack( job ) ) return;
			int sequence;
			try
			{
				sequence = debits.TryDebitItem( caller.Id, job.Expected, job.Product, receipt );
			}
			catch ( Exception )
			{
				Log.Error( "Inventory discard interrupted. Profile recovery required." );
				if ( OwnsActiveScene() && sessions.TryGetValue( caller.Id, out var current )
					&& ReferenceEquals( current, job.Admission ) && ReferenceEquals( Connection.Find( caller.Id ), caller ) )
					ProfileUnavailable( caller );
				return;
			}

			if ( sequence > 0 ) job.Removed++;
			if ( StopDisabledDiscard( job ) ) return;
			if ( !CurrentStack( job ) ) return;
			if ( sequence > 0 )
			{
				job.Expected = Accounts.Get( caller.Id );
				if ( job.Removed < job.Quantity && job.Expected.Sequence == sequence && job.Expected.Receipt == receipt )
				{
					inventoryDiscards.Enqueue( job );
					ReportDiscardPending( job, false );
					return;
				}
			}
			FinishDiscard( job );
		}
		finally { servicingDiscard = false; }
	}
}
