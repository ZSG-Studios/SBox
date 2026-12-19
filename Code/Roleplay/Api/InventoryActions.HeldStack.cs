#if !SERVER
using System;
using System.Collections.Generic;
using System.Globalization;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

// Exact ID pages use compact rows with empty trailing slots. History has a fourth slot.
internal abstract class ExactIdPageRequest( Action<IReadOnlyList<string>> receive )
	: InventoryActions.InventoryLookup<IReadOnlyList<string>>( receive )
{
	private readonly string language = Game.Language?.SelectedCode;
	private readonly long account = Connection.Local?.SteamId.Value ?? 0;

	protected void Reply( Guid token, string first, string second, string third ) =>
		ReplyFour( token, first, second, third, "" );

	protected void ReplyFour( Guid token, string first, string second, string third, string fourth )
	{
		if ( !Matches( token ) ) return;
		if ( Game.Language?.SelectedCode != language || Connection.Local?.SteamId.Value != account )
		{
			Dispose();
			return;
		}

		var ids = new List<string>( 4 );
		bool ended = false;
		foreach ( var id in new[] { first, second, third, fourth } )
		{
			if ( id == "" ) { ended = true; continue; }
			if ( ended || id is not { Length: 32 } || !Guid.TryParseExact( id, "N", out var key )
				|| key == Guid.Empty || key.ToString( "N" ) != id || ids.Contains( id ) ) return;
			ids.Add( id );
		}
		Complete( ids.AsReadOnly() );
	}
}

public static partial class InventoryActions
{
	/// <summary>Read up to four held IDs for an exact tag, in ordinal order. Empty pages
	/// are valid. Dispose when the tag, page or view changes, even without a reply.</summary>
	public static bool TryRequestTaggedStackChoices( string tag, int page, Action<IReadOnlyList<string>> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > 9999 || !IsValidProtectionTag( tag ) ) return false;
		return new TaggedStackChoicesRequest( tag, page, receive ).TrySend( out request );
	}

	private sealed class TaggedStackChoicesRequest( string tag, int page, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.TaggedStackChoicesReply += Reply;
			GameManager.ReadTaggedStackChoices( tag, page, token );
		}

		protected override void Unsubscribe() => GameManager.TaggedStackChoicesReply -= Reply;
	}

	/// <summary>Read up to four held IDs absent from the approved catalog at lookup time.
	/// A missing catalog may yield no reply. An empty page is valid. This read establishes
	/// no purchase or discard eligibility. Dispose on page or visit change.</summary>
	public static bool TryRequestDelistedStackChoices( int page, Action<IReadOnlyList<string>> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 4 ) return false;
		return new DelistedStackChoicesRequest( page, receive ).TrySend( out request );
	}

	private sealed class DelistedStackChoicesRequest( int page, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.DelistedStackChoicesReply += Reply;
			GameManager.ReadDelistedStackChoices( page, token );
		}

		protected override void Unsubscribe() => GameManager.DelistedStackChoicesReply -= Reply;
	}

	/// <summary>Read up to four held IDs without a personal discard lock, largest first.
	/// Server restrictions may still prevent discard. Dispose on page or visit change.</summary>
	public static bool TryRequestUnprotectedChoices( int page, Action<IReadOnlyList<string>> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidStackPage( page ) ) return false;
		return new UnprotectedChoicesRequest( page, receive ).TrySend( out request );
	}

	private sealed class UnprotectedChoicesRequest( int page, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.UnprotectedChoicesReply += Reply;
			GameManager.ReadUnprotectedChoices( page, token );
		}

		protected override void Unsubscribe() => GameManager.UnprotectedChoicesReply -= Reply;
	}

	/// <summary>Read up to four held IDs, smallest positive quantities first.
	/// Protected and delisted stacks may appear. An empty page is valid.
	/// Dispose on page or visit change. This read grants no discard rights.</summary>
	public static bool TryRequestSmallestStackChoices( int page, Action<IReadOnlyList<string>> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 4 ) return false;
		return new SmallestStackChoicesRequest( page, receive ).TrySend( out request );
	}

	private sealed class SmallestStackChoicesRequest( int page, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.SmallestStackChoicesReply += Reply;
			GameManager.ReadSmallestStackChoices( page, token );
		}

		protected override void Unsubscribe() => GameManager.SmallestStackChoicesReply -= Reply;
	}

	/// <summary>Read matching stack and unit totals across all pages of a localized label search.
	/// No matches return (0, 0). Only the latest totals request can deliver. Dispose on search,
	/// language or visit change even if no reply arrives.</summary>
	public static bool TryRequestLabelTotals( string term, bool french, Action<int, long> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanSearchByLabel( term, 1 ) ) return false;
		return new LabelTotalsRequest( term, french, row => receive( row.Stacks, row.Units ) ).TrySend( out request );
	}

	private sealed class LabelTotalsRequest( string term, bool french, Action<(int Stacks, long Units)> receive )
		: InventoryLookup<(int, long)>( receive )
	{
		private static LabelTotalsRequest pending;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.InventoryLabelTotalsReply += Reply;
			GameManager.ReadInventoryLabelTotals( term, french, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.InventoryLabelTotalsReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, int stacks, long units )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| !ValidStackTotals( 1, int.MaxValue, stacks, units ) ) Dispose();
			else Complete( (stacks, units) );
		}
	}

	/// <summary>Read up to four held product IDs in localized label order using the same
	/// literal search as TrySearchByLabel. Only the latest lookup can deliver. Dispose on search,
	/// page, language or visit change even if no reply arrives.</summary>
	public static bool TryRequestLabelChoices( string term, int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanSearchByLabel( term, page ) ) return false;
		return new LabelChoicesRequest( term, page, french, receive ).TrySend( out request );
	}

	private sealed class LabelChoicesRequest( string term, int page, bool french, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		private static LabelChoicesRequest pending;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.InventoryLabelChoicesReply += Reply;
			GameManager.ReadInventoryLabelChoices( term, page, french, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.InventoryLabelChoicesReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}
	}

	/// <summary>Read up to four held product IDs in the host's largest-stack order.
	/// An empty page is valid. This says nothing about discard eligibility.
	/// Dispose on page or visit change, even without a reply.</summary>
	public static bool TryRequestLargestStackChoices( int page, Action<IReadOnlyList<string>> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 4 ) return false;
		return new LargestStackChoicesRequest( page, receive ).TrySend( out request );
	}

	private sealed class LargestStackChoicesRequest( int page, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.LargestStackChoicesReply += Reply;
			GameManager.ReadLargestStackChoices( page, token );
		}

		protected override void Unsubscribe() => GameManager.LargestStackChoicesReply -= Reply;
	}

	/// <summary>Review how many held stacks would gain personal protection and the slots available.
	/// An empty token means nothing can be confirmed. Dispose on replacement or leaving the view.</summary>
	public static bool TryRequestHeldProtectionReview( Action<Guid, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null ) return false;
		return new HeldProtectionRequest( GameManager.ReadHeldProtectionReview,
			row => receive( row.Token, row.Additions, row.Available ) )
			.TrySend( out request );
	}

	/// <summary>Review personal protection for held stacks with at most the supplied
	/// quantity (1–9999). Dispose on threshold or view change. Confirm or abandon
	/// the returned held protection token separately. No stock is changed.</summary>
	public static bool TryRequestLowStockProtectionReview( int maximumQuantity, Action<Guid, int, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || maximumQuantity is < 1 or > 9999 ) return false;
		return new HeldProtectionRequest( nonce => GameManager.ReadLowStockProtectionReview( maximumQuantity, nonce ),
			row => receive( row.Token, row.Additions, row.Available ) ).TrySend( out request );
	}

	/// <summary>Review protection for all stacks holding at least the given quantity (1–9999).
	/// Dispose on threshold or view change. Confirm or abandon the held protection token separately.</summary>
	public static bool TryRequestHighStockProtectionReview( int minimumQuantity, Action<Guid, int, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || minimumQuantity is < 1 or > 9999 ) return false;
		return new HeldProtectionRequest( nonce => GameManager.ReadHighStockProtectionReview( minimumQuantity, nonce ),
			row => receive( row.Token, row.Additions, row.Available ) ).TrySend( out request );
	}

	/// <summary>Review personal protection for held products no longer listed for sale.
	/// Replaces any pending held review. Dispose on view change. Only a nonempty token
	/// can be confirmed or abandoned separately through the held protection methods.</summary>
	public static bool TryRequestDelistedProtectionReview( Action<Guid, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null ) return false;
		return new HeldProtectionRequest( GameManager.ReadDelistedProtectionReview,
			row => receive( row.Token, row.Additions, row.Available ) ).TrySend( out request );
	}

	/// <summary>Review only the exact tag. A new review replaces the previous held or tagged review.
	/// Confirm or abandon the matching nonempty token separately. Dispose on tag or view change.</summary>
	public static bool TryRequestTaggedProtectionReview( string tag, Action<Guid, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || !IsValidProtectionTag( tag ) ) return false;
		return new HeldProtectionRequest( nonce => GameManager.ReadTaggedProtectionReview( tag, nonce ),
			row => receive( row.Token, row.Additions, row.Available ) ).TrySend( out request );
	}

	/// <summary>Review additions for distinct filled quick slots only. Empty slots never expand
	/// to all holdings. Dispose on edits. Confirm or abandon the held protection token separately.</summary>
	public static bool TryRequestQuickProtectionReview( string first, string second, string third,
		Action<Guid, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || !TryCountQuickProducts( first, second, third, out var maximum ) ) return false;
		return new HeldProtectionRequest( nonce => GameManager.ReadQuickProtectionReview( first, second, third, nonce ),
			row => receive( row.Token, row.Additions, row.Available ), maximum ).TrySend( out request );
	}

	private static bool ValidHeldPair( string first, string second ) =>
		first != second && AddonMetadata.ValidId( first ) && AddonMetadata.ValidId( second );

	/// <summary>Read both products in input order. Each entry gives held units, personal lock
	/// and server restriction. Zero units can retain a personal lock. No review is created.
	/// Dispose on selection change. A new pair status request supersedes the prior one.</summary>
	public static bool TryRequestPairLockStatus( string first, string second,
		Action<int, bool, bool, int, bool, bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidHeldPair( first, second ) ) return false;
		return new PairLockStatusRequest( first, second, row => receive( row.FirstHeld, row.FirstPersonal,
			row.FirstServer, row.SecondHeld, row.SecondPersonal, row.SecondServer ) ).TrySend( out request );
	}

	private sealed class PairLockStatusRequest( string first, string second, Action<(int FirstHeld, bool FirstPersonal,
		bool FirstServer, int SecondHeld, bool SecondPersonal, bool SecondServer)> receive )
		: InventoryLookup<(int, bool, bool, int, bool, bool)>( receive )
	{
		private static PairLockStatusRequest pending;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			pending?.Dispose();
			pending = this;
			GameManager.PairLockStatusReply += Reply;
			GameManager.ReadPairLockStatus( first, second, nonce );
		}

		protected override void Unsubscribe()
		{
			GameManager.PairLockStatusReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid nonce, int a, bool personalA, bool serverA, int b, bool personalB, bool serverB )
		{
			if ( !Matches( nonce ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| a < 0 || b < 0 || (a == 0 && !personalA) || (b == 0 && !personalB) ) Dispose();
			else Complete( (a, personalA, serverA, b, personalB, serverB) );
		}
	}

	/// <summary>Review two distinct held stacks. Returns a token, additions and free slots.
	/// Dispose on draft change. Confirm or abandon the held protection token explicitly.</summary>
	public static bool TryRequestPairProtectionReview( string first, string second,
		Action<Guid, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || !ValidHeldPair( first, second ) ) return false;
		return new HeldProtectionRequest( nonce => GameManager.ReadPairProtectionReview( first, second, nonce ),
			row => receive( row.Token, row.Additions, row.Available ), 2 ).TrySend( out request );
	}

	// The host has one outstanding review across protection and unlock scopes.
	private static IDisposable pendingHeldReview;

	private sealed class HeldProtectionRequest( Action<Guid> read, Action<(Guid Token, int Additions, int Available)> receive,
		int maximum = int.MaxValue )
		: InventoryLookup<(Guid, int, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			pendingHeldReview?.Dispose();
			pendingHeldReview = this;
			GameManager.HeldProtectionReviewReply += Reply;
			read( nonce );
		}

		protected override void Unsubscribe()
		{
			GameManager.HeldProtectionReviewReply -= Reply;
			if ( ReferenceEquals( pendingHeldReview, this ) ) pendingHeldReview = null;
		}

		private void Reply( Guid nonce, Guid token, int additions, int available )
		{
			if ( !Matches( nonce ) ) return;
			var canConfirm = additions > 0 && additions <= available;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| additions < 0 || additions > maximum || available is < 0 or > 64 || (token != Guid.Empty) != canConfirm )
			{
				Dispose();
				return;
			}
			Complete( (token, additions, available) );
		}
	}

	/// <summary>Explicitly confirm this review within ten seconds. Only the host can accept it.</summary>
	public static bool TryConfirmHeldProtection( Guid token, bool french )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.ConfirmHeldProtection( token, french );
		return true;
	}

	/// <summary>Confirm once. The host returns additions and total personal locks, or (-1, -1)
	/// for refusal. A newer batch replaces the observer. Dispose on timeout or view change.</summary>
	public static bool TryConfirmHeldProtection( Guid token, bool french, Action<int, int> receive, out IDisposable request ) =>
		ConfirmProtectionBatch( token, ProtectionBatch.Protect, french, receive, out request );

	/// <summary>Cancel this review without changing personal protections.</summary>
	public static bool TryAbandonHeldProtection( Guid token )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.AbandonHeldProtection( token );
		return true;
	}

	/// <summary>Review removing personal locks from held stacks of 1 to maximumQuantity
	/// units (1–9999). Dispose on limit or view change. Confirm or abandon the nonempty
	/// token separately via TryConfirmTaggedUnlock or TryAbandonTaggedUnlock.</summary>
	public static bool TryRequestLowStockUnlockReview( int maximumQuantity, Action<Guid, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || maximumQuantity is < 1 or > 9999 ) return false;
		return new UnlockReviewRequest( nonce => GameManager.ReadLowStockUnlockReview( maximumQuantity, nonce ), 64,
			row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Review removing personal locks from held stacks with at least minimumQuantity
	/// units (1–9999). Dispose on threshold or view change. Confirm or abandon a nonempty
	/// token separately via TryConfirmTaggedUnlock or TryAbandonTaggedUnlock.</summary>
	public static bool TryRequestHighStockUnlockReview( int minimumQuantity, Action<Guid, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || minimumQuantity is < 1 or > 9999 ) return false;
		return new UnlockReviewRequest( nonce => GameManager.ReadHighStockUnlockReview( minimumQuantity, nonce ), 64,
			row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Review removing personal locks only from held products no longer listed for sale.
	/// Dispose on view change. Confirm or abandon a nonempty token separately with
	/// TryConfirmTaggedUnlock or TryAbandonTaggedUnlock. No item is discarded.</summary>
	public static bool TryRequestDelistedUnlockReview( Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null ) return false;
		return new UnlockReviewRequest( GameManager.ReadDelistedUnlockReview, 64,
			row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Review removing personal discard locks from held stacks with this exact tag.
	/// Replaces any pending held protection review. Zero matches return an empty token.
	/// Dispose on tag or view change. No item is discarded.</summary>
	public static bool TryRequestTaggedUnlockReview( string tag, Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || !IsValidProtectionTag( tag ) ) return false;
		return new UnlockReviewRequest( nonce => GameManager.ReadTaggedUnlockReview( tag, nonce ), 64,
			row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Review personal locks on held quick-slot products. Empty slots are ignored and
	/// duplicates count once. An empty set never expands to all holdings. Dispose on slot or view change.
	/// Use TryConfirmTaggedUnlock or TryAbandonTaggedUnlock separately with the returned token.</summary>
	public static bool TryRequestQuickUnlockReview( string first, string second, string third,
		Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || !TryCountQuickProducts( first, second, third, out var maximum ) ) return false;
		return new UnlockReviewRequest( nonce => GameManager.ReadQuickUnlockReview( first, second, third, nonce ),
			maximum, row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	/// <summary>Review personal lock removal for two distinct held stacks. Dispose on draft change.
	/// Use TryConfirmTaggedUnlock or TryAbandonTaggedUnlock separately. Server restrictions remain.</summary>
	public static bool TryRequestPairUnlockReview( string first, string second,
		Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || !ValidHeldPair( first, second ) ) return false;
		return new UnlockReviewRequest( nonce => GameManager.ReadPairUnlockReview( first, second, nonce ),
			2, row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	private static bool TryCountQuickProducts( string first, string second, string third, out int maximum )
	{
		maximum = 0;
		var products = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var id in new[] { first, second, third } )
		{
			if ( string.IsNullOrEmpty( id ) ) continue;
			if ( !AddonMetadata.ValidId( id ) ) return false;
			products.Add( id );
		}
		maximum = products.Count;
		return true;
	}

	private sealed class UnlockReviewRequest( Action<Guid> read, int maximum, Action<(Guid Token, int Count)> receive )
		: InventoryLookup<(Guid, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			pendingHeldReview?.Dispose();
			pendingHeldReview = this;
			GameManager.TaggedUnlockReviewReply += Reply;
			read( nonce );
		}

		protected override void Unsubscribe()
		{
			GameManager.TaggedUnlockReviewReply -= Reply;
			if ( ReferenceEquals( pendingHeldReview, this ) ) pendingHeldReview = null;
		}

		private void Reply( Guid nonce, Guid token, int count )
		{
			if ( !Matches( nonce ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| count < 0 || count > maximum || (token == Guid.Empty) != (count == 0) )
			{
				Dispose();
				return;
			}
			Complete( (token, count) );
		}
	}

	/// <summary>Explicitly confirm the exact tagged or quick-slot unlock within ten seconds. The host rechecks membership.</summary>
	public static bool TryConfirmTaggedUnlock( Guid token, bool french )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.ConfirmTaggedUnlock( token, french );
		return true;
	}

	/// <summary>Confirm once. The host returns removals and remaining personal locks, or (-1, -1)
	/// for refusal. A newer batch replaces the observer. Dispose on timeout or view change.</summary>
	public static bool TryConfirmTaggedUnlock( Guid token, bool french, Action<int, int> receive, out IDisposable request ) =>
		ConfirmProtectionBatch( token, ProtectionBatch.Unlock, french, receive, out request );

	private enum ProtectionBatch { Protect, Unlock, Depleted }

	private static bool ConfirmProtectionBatch( Guid token, ProtectionBatch scope, bool french,
		Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( token == Guid.Empty || receive is null ) return false;
		return new ProtectionBatchRequest( token, scope, french, row => receive( row.Changed, row.Total ) )
			.TrySend( out request );
	}

	private sealed class ProtectionBatchRequest( Guid token, ProtectionBatch scope, bool french,
		Action<(int Changed, int Total)> receive ) : InventoryLookup<(int, int)>( receive )
	{
		private static ProtectionBatchRequest pending;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ProtectionBatchResult += Reply;
			if ( scope == ProtectionBatch.Depleted ) GameManager.ConfirmDepletedRemoval( token, french, nonce );
			else GameManager.ConfirmProtectionBatch( token, scope == ProtectionBatch.Unlock, french, nonce );
		}

		protected override void Unsubscribe()
		{
			GameManager.ProtectionBatchResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid nonce, int changed, int total )
		{
			if ( !Matches( nonce ) ) return;
			var refused = changed == -1 && total == -1;
			var valid = changed is >= 0 and <= 64 && total is >= 0 and <= 64
				&& (scope == ProtectionBatch.Protect ? changed <= total : changed + total <= 64);
			if ( (!valid && !refused) || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( (changed, total) );
		}
	}

	/// <summary>Cancel the reviewed unlock without changing any locks.</summary>
	public static bool TryAbandonTaggedUnlock( Guid token )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.AbandonTaggedUnlock( token );
		return true;
	}

	/// <summary>Review personal protections on empty stacks. Zero returns Guid.Empty.
	/// Dispose on view change. A review never removes protection by itself.</summary>
	public static bool TryRequestDepletedRemoval( Action<Guid, int> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null ) return false;
		return new DepletedRemovalRequest( row => receive( row.Token, row.Count ) ).TrySend( out request );
	}

	private sealed class DepletedRemovalRequest( Action<(Guid Token, int Count)> receive )
		: InventoryLookup<(Guid, int)>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			GameManager.DepletedRemovalReply += Reply;
			GameManager.ReadDepletedRemoval( nonce );
		}

		protected override void Unsubscribe() => GameManager.DepletedRemovalReply -= Reply;

		private void Reply( Guid nonce, Guid token, int count )
		{
			if ( !Matches( nonce ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| count is < 0 or > 64 || (token == Guid.Empty) != (count == 0) )
			{
				Dispose();
				return;
			}
			Complete( (token, count) );
		}
	}

	/// <summary>Confirm a reviewed count explicitly. The host checks the ten-second window,
	/// current protections and quantities. True only means the token was nonempty.</summary>
	public static bool TryConfirmDepletedRemoval( Guid token, bool french )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.ConfirmDepletedRemoval( token, french );
		return true;
	}

	/// <summary>Confirm only the reviewed empty stacks. The host reports released personal
	/// lock slots and remaining locks, or (-1, -1) when a new review is required. Dispose on
	/// timeout or view change. A newer protection batch supersedes this observer.</summary>
	public static bool TryConfirmDepletedRemoval( Guid token, bool french, Action<int, int> receive, out IDisposable request ) =>
		ConfirmProtectionBatch( token, ProtectionBatch.Depleted, french, receive, out request );

	/// <summary>Keep protections and retire only this exact review.</summary>
	public static bool TryAbandonDepletedRemoval( Guid token )
	{
		if ( token == Guid.Empty ) return false;
		GameManager.AbandonDepletedRemoval( token );
		return true;
	}

	/// <summary>Read up to four whole-stack candidates for a fresh review. An empty page
	/// is valid. This snapshot authorizes no discard. Only the latest read can deliver.
	/// Dispose on page or visit change even without a reply.</summary>
	public static bool TryRequestReclaimableChoices( int page, Action<IReadOnlyList<string>> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > int.MaxValue / 4 ) return false;
		return new ReclaimableChoicesRequest( page, receive ).TrySend( out request );
	}

	private sealed class ReclaimableChoicesRequest( int page, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		private static ReclaimableChoicesRequest pending;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.ReclaimableChoicesReply += Reply;
			GameManager.ReadReclaimableChoices( page, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.ReclaimableChoicesReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}
	}

	/// <summary>Explicit private snapshot for new manual discards. Zero means disabled,
	/// otherwise the maximum is 1–8 units. Existing retry quantities stay unchanged.
	/// True indicates local dispatch only. Dispose on view change, even without a reply.</summary>
	public static bool TryRequestDiscardLimit( Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null ) return false;
		return new DiscardLimitRequest( receive ).TrySend( out request );
	}

	private sealed class DiscardLimitRequest( Action<int> callback ) : InventoryLookup<int>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid nonce )
		{
			GameManager.DiscardLimitReply += Reply;
			GameManager.ReadDiscardLimit( nonce );
		}

		protected override void Unsubscribe() => GameManager.DiscardLimitReply -= Reply;

		private void Reply( Guid nonce, int limit )
		{
			if ( !Matches( nonce ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| limit is < 0 or > 8 )
			{
				Dispose();
				return;
			}
			Complete( limit );
		}
	}

	/// <summary>Read up to four personally protected product IDs in host order, including
	/// depleted stacks. Pages 1–16 may be empty. True indicates local dispatch only.
	/// Only the latest lookup can deliver. Dispose on leaving the view even if no reply arrives.
	/// No protection is changed.</summary>
	public static bool TryRequestPersonalLockChoices( int page, Action<IReadOnlyList<string>> receive,
		out IDisposable request )
	{
		request = null;
		if ( page is < 1 or > 16 || receive is null ) return false;
		return new PersonalLockChoicesRequest( token => GameManager.ReadPersonalLockChoices( page, token ), receive )
			.TrySend( out request );
	}

	/// <summary>Read up to four personally protected IDs on pages 1–16 by inclusive held
	/// quantity (0–9999). Use 0–0 for depleted stacks. Only the latest filtered or unfiltered
	/// personal lock lookup can deliver. Dispose on range, page, language or visit change.</summary>
	public static bool TryRequestLockedStockChoices( int minimum, int maximum, int page,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || minimum < 0 || maximum > 9999 || minimum > maximum
			|| page is < 1 or > 16 || !CanReadInventory() ) return false;
		return new PersonalLockChoicesRequest(
			token => GameManager.ReadLockedStockChoices( minimum, maximum, page, token ), receive ).TrySend( out request );
	}

	private sealed class PersonalLockChoicesRequest( Action<Guid> read, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		private static PersonalLockChoicesRequest pending;

		protected override void Send( Guid token )
		{
			// The shared receiver retains just one personal-lock nonce.
			pending?.Dispose();
			pending = this;
			GameManager.PersonalLockChoicesResult += Reply;
			read( token );
		}

		protected override void Unsubscribe()
		{
			GameManager.PersonalLockChoicesResult -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}
	}

	/// <summary>Read up to four held product IDs at or below the requested quantity, in host order.
	/// Maximum quantity and page each range from 1 to 9999. True indicates local dispatch only.
	/// Dispose when leaving the view or changing page, threshold or language, even without a reply.</summary>
	public static bool TryRequestLowStackChoices( int maximumQuantity, int page,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || maximumQuantity is < 1 or > 9999 || page is < 1 or > 9999 ) return false;
		return new LowStackChoicesRequest( maximumQuantity, page, receive ).TrySend( out request );
	}

	private sealed class LowStackChoicesRequest( int maximumQuantity, int page, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.LowStackChoicesReply += Reply;
			GameManager.ReadLowStackChoices( maximumQuantity, page, token );
		}

		protected override void Unsubscribe() => GameManager.LowStackChoicesReply -= Reply;
	}

	/// <summary>Read up to four held IDs at or above the minimum. Minimum and page are 1–9999.
	/// Dispose on page, threshold or visit change. This does not request a protection review.</summary>
	public static bool TryRequestHighStackChoices( int minimumQuantity, int page,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || minimumQuantity is < 1 or > 9999 || page is < 1 or > 9999 ) return false;
		return new HighStackChoicesRequest( minimumQuantity, page, receive ).TrySend( out request );
	}

	private sealed class HighStackChoicesRequest( int minimumQuantity, int page, Action<IReadOnlyList<string>> callback )
		: CatalogChoicesRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.HighStackChoicesReply += Reply;
			GameManager.ReadHighStackChoices( minimumQuantity, page, token );
		}

		protected override void Unsubscribe() => GameManager.HighStackChoicesReply -= Reply;
	}

	private static bool ValidStackRange( int minimum, int maximum ) =>
		minimum >= 1 && minimum <= maximum && maximum <= 9999;

	private static bool ValidStackTotals( int minimum, int maximum, int stacks, long units ) =>
		stacks >= 0 && units >= (long)stacks * minimum && units <= (long)stacks * maximum;

	/// <summary>Read stack count and total units across all pages of an inclusive 1–9999 range.
	/// An empty result returns (0, 0). A new totals request supersedes only the last totals read.
	/// Dispose when changing filters, language or view, even without a reply.</summary>
	public static bool TryRequestStackRangeTotals( int minimum, int maximum, Action<int, long> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidStackRange( minimum, maximum ) ) return false;
		return new StackRangeTotalsRequest( minimum, maximum, row => receive( row.Stacks, row.Units ) ).TrySend( out request );
	}

	private sealed class StackRangeTotalsRequest( int minimum, int maximum, Action<(int Stacks, long Units)> receive )
		: InventoryLookup<(int, long)>( receive )
	{
		private static StackRangeTotalsRequest pending;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.StackRangeTotalsReply += Reply;
			GameManager.ReadStackRangeTotals( minimum, maximum, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.StackRangeTotalsReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, int stacks, long units )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language
				|| !ValidStackTotals( minimum, maximum, stacks, units ) ) Dispose();
			else Complete( (stacks, units) );
		}
	}

	/// <summary>Read up to four held product IDs, fewest units first then exact ID.
	/// Both quantity bounds are inclusive. Bounds and page are 1–9999. Equal bounds
	/// select one exact quantity. A new range request replaces the previous observer.
	/// Dispose when changing filters, page, language or view, even without a reply.</summary>
	public static bool TryRequestStackRange( int minimum, int maximum, int page,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidStackRange( minimum, maximum ) || page is < 1 or > 9999 )
			return false;
		return new StackRangeRequest( minimum, maximum, page, receive ).TrySend( out request );
	}

	private sealed class StackRangeRequest( int minimum, int maximum, int page, Action<IReadOnlyList<string>> receive )
		: CatalogChoicesRequest( receive )
	{
		private static StackRangeRequest pending;

		protected override void Send( Guid token )
		{
			// The host retains one range nonce, independent of the low and high pickers.
			pending?.Dispose();
			pending = this;
			GameManager.StackRangeReply += Reply;
			GameManager.ReadStackRange( minimum, maximum, page, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.StackRangeReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}
	}

	// Both product and vehicle model IDs use AddonMetadata's canonical grammar.
	internal abstract class CatalogChoicesRequest( Action<IReadOnlyList<string>> callback )
		: InventoryLookup<IReadOnlyList<string>>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected void Reply( Guid token, string first, string second, string third, string fourth )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			var ids = DecodeCatalogChoices( first, second, third, fourth );
			if ( ids is null ) { Dispose(); return; }
			Complete( ids );
		}
	}

	/// <summary>After explicit confirmation protect one displayed page, in order. Pad unused
	/// trailing slots with empty strings. Returns newly protected count or -1 for refusal.
	/// Dispose on view change. Missing replies do not justify automatic retries.</summary>
	public static bool TryProtectHeldPage( string first, string second, string third, string fourth,
		bool french, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || DecodeCatalogChoices( first, second, third, fourth ) is not { Count: > 0 } ids )
			return false;
		return new HeldPageProtectionRequest( ids.Count, receive,
			token => GameManager.ProtectHeldPage( first, second, third, fourth, french, token ) ).TrySend( out request );
	}

	/// <summary>Confirm protection of the exact reviewed rows and quantities in displayed order.
	/// Use empty strings and zeroes for unused trailing rows. The host returns the number of new
	/// protections or -1 on refusal. Dispose on page change. Both page confirmation methods
	/// share one pending receipt. Replacing it cannot cancel a submission already sent.</summary>
	public static bool TryProtectReviewedPage( string first, string second, string third, string fourth,
		int a, int b, int c, int d, bool french, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || DecodeCatalogChoices( first, second, third, fourth ) is not { Count: > 0 } ids
			|| a <= 0 || (second == "" ? b != 0 : b <= 0) || (third == "" ? c != 0 : c <= 0)
			|| (fourth == "" ? d != 0 : d <= 0) ) return false;

		// Capture only the reviewed strings and value types, never a live page or a mutable list.
		return new HeldPageProtectionRequest( ids.Count, receive,
			token => GameManager.ProtectReviewedPage( first, second, third, fourth, a, b, c, d, french, token ) )
			.TrySend( out request );
	}

	private sealed class HeldPageProtectionRequest( int count, Action<int> receive, Action<Guid> submit )
		: InventoryLookup<int>( receive )
	{
		private static HeldPageProtectionRequest pending;
		private readonly string language = Game.Language?.SelectedCode;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.HeldPageProtectionReply += Reply;
			submit( token );
		}

		protected override void Unsubscribe()
		{
			GameManager.HeldPageProtectionReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, int newlyProtected )
		{
			if ( !Matches( token ) ) return;
			if ( newlyProtected < -1 || newlyProtected > count || language != Game.Language?.SelectedCode
				|| account != Connection.Local?.SteamId.Value ) { Dispose(); return; }
			Complete( newlyProtected );
		}
	}

	/// <summary>Read quantities for one to four distinct displayed IDs in order. Pad unused
	/// trailing slots with empty strings. Depleted and unused rows return zero. A new lookup
	/// supersedes the previous one. Dispose when the page changes or closes.</summary>
	public static bool TryRequestHeldPageQuantities( string first, string second, string third, string fourth,
		Action<int, int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || DecodeCatalogChoices( first, second, third, fourth ) is not { Count: > 0 } )
			return false;
		return new HeldPageQuantitiesRequest( first, second, third, fourth,
			row => receive( row.A, row.B, row.C, row.D ) ).TrySend( out request );
	}

	private sealed class HeldPageQuantitiesRequest( string first, string second, string third, string fourth,
		Action<(int A, int B, int C, int D)> receive ) : InventoryLookup<(int, int, int, int)>( receive )
	{
		private static HeldPageQuantitiesRequest pending;
		private readonly string language = Game.Language?.SelectedCode;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.HeldPageQuantitiesReply += Reply;
			GameManager.ReadHeldPageQuantities( first, second, third, fourth, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.HeldPageQuantitiesReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, int a, int b, int c, int d )
		{
			if ( !Matches( token ) ) return;
			if ( a < 0 || b < 0 || c < 0 || d < 0 || (second == "" && b != 0)
				|| (third == "" && c != 0) || (fourth == "" && d != 0)
				|| language != Game.Language?.SelectedCode || account != Connection.Local?.SteamId.Value )
			{
				Dispose();
				return;
			}
			Complete( (a, b, c, d) );
		}
	}

	/// <summary>A session lock can outlast the stack. When both Present and SessionProtected
	/// are false, server policy is undisclosed. This snapshot never authorizes discard.</summary>
	public readonly record struct HeldPageStatus( string Id, bool Present, bool SessionProtected, bool ServerProtected );

	/// <summary>Read one to four distinct IDs in displayed order. Use empty strings for unused trailing slots.
	/// The result includes absent rows and omits padding. A new read replaces the previous one.
	/// Dispose on page change or close. This never changes protection.</summary>
	public static bool TryRequestHeldPageProtection( string first, string second, string third, string fourth,
		Action<IReadOnlyList<HeldPageStatus>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || DecodeCatalogChoices( first, second, third, fourth ) is not { Count: > 0 } ids )
			return false;
		return new HeldPageStatusRequest( ids, receive ).TrySend( out request );
	}

	private sealed class HeldPageStatusRequest( IReadOnlyList<string> ids, Action<IReadOnlyList<HeldPageStatus>> receive )
		: InventoryLookup<IReadOnlyList<HeldPageStatus>>( receive )
	{
		private static HeldPageStatusRequest pending;
		private readonly string language = Game.Language?.SelectedCode;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.HeldPageStatusReply += Reply;
			string Slot( int index ) => index < ids.Count ? ids[index] : "";
			GameManager.ReadHeldPageProtection( ids[0], Slot( 1 ), Slot( 2 ), Slot( 3 ), token );
		}

		protected override void Unsubscribe()
		{
			GameManager.HeldPageStatusReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, int present, int session, int server )
		{
			if ( !Matches( token ) ) return;
			var used = (1 << ids.Count) - 1;
			if ( ((present | session) & ~used) != 0 || (server & ~(present | session)) != 0
				|| language != Game.Language?.SelectedCode || account != Connection.Local?.SteamId.Value )
			{
				Dispose();
				return;
			}
			var rows = new List<HeldPageStatus>( ids.Count );
			for ( int i = 0; i < ids.Count; i++ )
			{
				var bit = 1 << i;
				rows.Add( new( ids[i], (present & bit) != 0, (session & bit) != 0, (server & bit) != 0 ) );
			}
			Complete( rows.AsReadOnly() );
		}
	}

	private static IReadOnlyList<string> DecodeCatalogChoices( string first, string second, string third, string fourth )
	{
		var ids = new List<string>( 4 );
		bool ended = false;
		foreach ( var id in new[] { first, second, third, fourth } )
		{
			if ( id == "" ) { ended = true; continue; }
			if ( ended || !AddonMetadata.ValidId( id ) || ids.Contains( id ) ) return null;
			ids.Add( id );
		}
		return ids.AsReadOnly();
	}

	/// <summary>Read held units, positive stacks, unit limit, stack limit and per-stack limit.
	/// Each zero limit means unlimited. Retained inventory may exceed current limits.
	/// True means local dispatch only. Dispose when leaving the view or replacing this request.</summary>
	public static bool TryRequestInventoryRoom( Action<long, int, int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has ) return false;
		return new InventoryRoomRequest( row => receive( row.UsedUnits, row.HeldStacks, row.UnitLimit,
			row.StackLimit, row.PerStackLimit ) ).TrySend( out request );
	}

	private sealed class InventoryRoomRequest(
		Action<(long UsedUnits, int HeldStacks, int UnitLimit, int StackLimit, int PerStackLimit)> callback )
		: InventoryLookup<(long, int, int, int, int)>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.InventoryRoomReply += Reply;
			GameManager.ReadInventoryRoom( token );
		}

		protected override void Unsubscribe() => GameManager.InventoryRoomReply -= Reply;

		private void Reply( Guid token, long usedUnits, int heldStacks, int unitLimit, int stackLimit, int perStackLimit )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || heldStacks < 0 || usedUnits < heldStacks
				|| (heldStacks == 0 && usedUnits != 0) || unitLimit is < 0 or > 1_000_000
				|| stackLimit is < 0 or > 1_024 || perStackLimit is < 0 or > 1_000_000 )
			{
				Dispose();
				return;
			}
			Complete( (usedUnits, heldStacks, unitLimit, stackLimit, perStackLimit) );
		}
	}

	// A reduced policy limit can leave more retained personal locks than the current limit.
	private static bool ValidProtectionCapacity( int total, int limit, int depleted ) =>
		total is >= 0 and <= 64 && limit is >= 1 and <= 64 && depleted >= 0 && depleted <= total;

	/// <summary>Read personal lock count, effective limit and depleted lock count, in that order.
	/// Retained locks may exceed the limit. True means local dispatch only. Dispose when leaving
	/// the view or replacing this read, even if no reply arrives.</summary>
	public static bool TryRequestProtectionCapacity( Action<int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has ) return false;
		return new ProtectionCapacityRequest( snapshot => receive( snapshot.Total, snapshot.Limit, snapshot.Depleted ) )
			.TrySend( out request );
	}

	private sealed class ProtectionCapacityRequest( Action<(int Total, int Limit, int Depleted)> callback )
		: InventoryLookup<(int, int, int)>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.ProtectionCapacityResult += Reply;
			GameManager.ReadProtectionCapacity( token );
		}

		protected override void Unsubscribe() => GameManager.ProtectionCapacityResult -= Reply;

		private void Reply( Guid token, int total, int limit, int depleted )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account
				|| !ValidProtectionCapacity( total, limit, depleted ) )
			{
				Dispose();
				return;
			}
			Complete( (total, limit, depleted) );
		}
	}

	/// <summary>Read how many additional pairs fit, one unit of each distinct held product
	/// per pair (-1 unlimited). This physical capacity snapshot reserves nothing.
	/// True means local dispatch only. Dispose on selection or view change even without a reply.</summary>
	public static bool TryRequestHeldPairSpace( string first, string second, Action<long> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidHeldPair( first, second ) ) return false;
		return new HeldPairSpaceRequest( first, second, receive ).TrySend( out request );
	}

	private sealed class HeldPairSpaceRequest( string first, string second, Action<long> callback )
		: InventoryLookup<long>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.HeldPairSpaceReply += Reply;
			GameManager.ReadHeldPairSpace( first, second, token );
		}

		protected override void Unsubscribe() => GameManager.HeldPairSpaceReply -= Reply;

		private void Reply( Guid token, string firstId, string secondId, long pairs )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account
				|| firstId != first || secondId != second || pairs < -1 )
			{
				Dispose();
				return;
			}
			Complete( pairs );
		}
	}

	/// <summary>Read room for additional complete sets of three distinct held products, one unit
	/// of each per set. -1 means unlimited. No order or reservation. Dispose on selection change
	/// or exit, even when a missing stack prevents a reply.</summary>
	public static bool TryRequestHeldTrioSpace( string first, string second, string third,
		Action<long> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidQuickSet( first, second, third ) ) return false;
		return new HeldTrioSpaceRequest( first, second, third, receive ).TrySend( out request );
	}

	private sealed class HeldTrioSpaceRequest( string first, string second, string third, Action<long> callback )
		: InventoryLookup<long>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.HeldTrioSpaceReply += Reply;
			GameManager.ReadHeldTrioSpace( first, second, third, token );
		}

		protected override void Unsubscribe() => GameManager.HeldTrioSpaceReply -= Reply;

		private void Reply( Guid token, string a, string b, string c, long additional )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account
				|| first != a || second != b || third != c || additional < -1 )
			{
				Dispose();
				return;
			}
			Complete( additional );
		}
	}

	/// <summary>Request a change to the reviewed personal lock only. Pass the exact held count
	/// and personal flag from TryRequestStackProtection. The host rechecks both before changing
	/// the lock. True means local validation passed, never that the change succeeded.</summary>
	public static bool TrySetReviewedProtection( string id, int expectedCount, bool expectedPersonal, bool enabled, bool french )
	{
		if ( !ValidProtectionChange( id, expectedCount, expectedPersonal, enabled ) ) return false;
		GameManager.SetReviewedProtection( id, expectedCount, expectedPersonal, enabled, french );
		return true;
	}

	private static bool ValidProtectionChange( string id, int expectedCount, bool expectedPersonal, bool enabled ) =>
		AddonMetadata.ValidId( id ) && expectedCount > 0 && enabled != expectedPersonal;

	/// <summary>Submit once and observe the host's held count, personal lock and server restriction.
	/// A stale review can return current state, including zero held. This is not a success flag.
	/// A newer submission replaces the observer. Dispose on timeout or view change. Disposal
	/// stops observation only. Read again before considering another change.</summary>
	public static bool TrySetReviewedProtection( string id, int expectedCount, bool expectedPersonal, bool enabled,
		bool french, Action<int, bool, bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidProtectionChange( id, expectedCount, expectedPersonal, enabled ) ) return false;
		return new StackProtectionRequest( id, row => receive( row.Held, row.Personal, row.ServerProtected ),
			token => GameManager.SetReviewedProtection( id, expectedCount, expectedPersonal, enabled, french, token ) )
			.TrySend( out request );
	}

	/// <summary>Read held quantity, personal lock and server restriction for one exact product.
	/// A depleted stack can still have a personal lock. Neither flag grants discard permission.
	/// Dispose on selection, language or visit change, even when the stack is unavailable.</summary>
	public static bool TryRequestStackProtection( string id, Action<int, bool, bool> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || !AddonMetadata.ValidId( id ) ) return false;
		return new StackProtectionRequest( id, row => receive( row.Held, row.Personal, row.ServerProtected ) )
			.TrySend( out request );
	}

	private sealed class StackProtectionRequest( string id, Action<(int Held, bool Personal, bool ServerProtected)> receive,
		Action<Guid> change = null )
		: InventoryLookup<(int, bool, bool)>( receive )
	{
		private static StackProtectionRequest pendingChange;
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			if ( change != null )
			{
				pendingChange?.Dispose();
				pendingChange = this;
				GameManager.ReviewedProtectionResult += Reply;
				change( token );
				return;
			}
			GameManager.StackProtectionReply += Reply;
			GameManager.ReadStackProtection( id, token );
		}

		protected override void Unsubscribe()
		{
			if ( change == null ) GameManager.StackProtectionReply -= Reply;
			else
			{
				GameManager.ReviewedProtectionResult -= Reply;
				if ( ReferenceEquals( pendingChange, this ) ) pendingChange = null;
			}
		}

		private void Reply( Guid token, string product, int held, bool personal, bool serverProtected )
		{
			if ( !Matches( token ) ) return;
			if ( product != id || held < 0 || (change == null && !DrnFocus.Has)
				|| (change == null && held == 0 && !personal)
				|| Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( (held, personal, serverProtected) );
		}
	}

	/// <summary>Read a positive saved quantity and physical room for additional units (-1 unlimited).
	/// This conveys no shop availability or purchase approval. True means local dispatch only.
	/// Dispose on selection or view change, even if the stack is absent and no reply arrives.</summary>
	public static bool TryRequestHeldRoom( string id, Action<int, long> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || !AddonMetadata.ValidId( id ) ) return false;
		return new HeldRoomRequest( id, row => receive( row.Held, row.AdditionalRoom ) ).TrySend( out request );
	}

	private sealed class HeldRoomRequest( string id, Action<(int Held, long AdditionalRoom)> callback )
		: InventoryLookup<(int, long)>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;

		protected override void Send( Guid token )
		{
			GameManager.HeldRoomReply += Reply;
			GameManager.ReadHeldRoom( id, token );
		}

		protected override void Unsubscribe() => GameManager.HeldRoomReply -= Reply;

		private void Reply( Guid token, string productId, int held, long additionalRoom )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account
				|| !ValidHeldRoom( id, productId, held, additionalRoom ) )
			{
				Dispose();
				return;
			}
			Complete( (held, additionalRoom) );
		}
	}

	// Only the exact requested, already held stack can supply a physical room snapshot.
	private static bool ValidHeldRoom( string id, string productId, int held, long additionalRoom ) =>
		productId == id && held > 0 && additionalRoom >= -1;

	/// <summary>Read one exact saved stack privately. An empty reply means no available stack
	/// (including disabled inventory). True indicates local dispatch only. Dispose on selection
	/// or visit change even if no reply arrives. This read never discards or protects items.</summary>
	public static bool TryRequestHeldStack( string id, Action<int?> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || !AddonMetadata.ValidId( id ) || receive is null ) return false;
		return new HeldStackRequest( id, receive ).TrySend( out request );
	}

	/// <summary>Read up to four held stacks blocked by server discard rules, independently of
	/// personal locks. Use an empty filter for all IDs or a literal case-insensitive ID fragment.
	/// True indicates local dispatch only. Dispose on changing page, sort, filter or visit.</summary>
	public static bool TryRequestServerProtectedHeldItems( int page, bool byQuantity, string filter,
		Action<IReadOnlyList<(string Id, int Count)>> receive, out IDisposable request ) =>
		RequestFilteredPage( page, byQuantity, filter, GameManager.RequestServerProtectedHeldItems, receive, out request );

	/// <summary>Read up to four positive stacks that passed both server discard rules and personal
	/// lock checks at read time. An empty filter matches all IDs. This snapshot reserves nothing
	/// and grants no permission. Dispose when changing filter, sort, page or visit.</summary>
	public static bool TryRequestDiscardCandidateItems( int page, bool byQuantity, string filter,
		Action<IReadOnlyList<(string Id, int Count)>> receive, out IDisposable request ) =>
		RequestFilteredPage( page, byQuantity, filter, GameManager.RequestDiscardCandidateItems, receive, out request );

	/// <summary>Request up to three distinct tags from held stacks in ordinal order. A valid
	/// empty page has no tags. Unavailable data may yield no callback. Dispose on page or visit change.</summary>
	public static bool TryRequestHeldTags( int page, Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( page is < 1 or > int.MaxValue / 3 || receive is null ) return false;
		return new HeldTagsRequest( page, receive ).TrySend( out request );
	}

	private sealed class HeldTagsRequest( int page, Action<IReadOnlyList<string>> callback )
		: InventoryLookup<IReadOnlyList<string>>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.HeldTagsReply += Reply;
			GameManager.RequestHeldTags( page, token );
		}

		protected override void Unsubscribe() => GameManager.HeldTagsReply -= Reply;

		private void Reply( Guid token, string first, string second, string third )
		{
			if ( !Matches( token ) ) return;
			if ( Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}

			var tags = new List<string>( 3 );
			bool ended = false;
			foreach ( var tag in new[] { first, second, third } )
			{
				if ( tag == "" ) { ended = true; continue; }
				if ( ended || !IsValidProtectionTag( tag )
					|| (tags.Count > 0 && string.CompareOrdinal( tags[^1], tag ) >= 0) )
				{
					Dispose();
					return;
				}
				tags.Add( tag );
			}
			Complete( tags.AsReadOnly() );
		}
	}

	/// <summary>Read up to four held stacks with this exact catalog tag. An empty page can
	/// also mean unavailable catalog data. Dispose when changing tag, sort, page or visit.</summary>
	public static bool TryRequestHeldByTag( int page, bool byQuantity, string tag,
		Action<IReadOnlyList<(string Id, int Count)>> receive, out IDisposable request )
	{
		request = null;
		if ( !IsValidProtectionTag( tag ) ) return false;
		// The host matches catalog metadata. The product ID need not contain the tag.
		return RequestFilteredPage( page, byQuantity, "", (number, nonce, sorted, _) =>
			GameManager.RequestHeldByTag( number, nonce, sorted, tag ), receive, out request );
	}

	private static bool RequestFilteredPage( int page, bool byQuantity, string filter, Action<int, string, bool, string> send,
		Action<IReadOnlyList<(string Id, int Count)>> receive, out IDisposable request )
	{
		request = null;
		if ( !DrnFocus.Has || receive is null || page is < 1 or > int.MaxValue / 4
			|| filter is null or { Length: > 65 } ) return false;
		return new FilteredHeldPage( page, filter, nonce => send( page, nonce, byQuantity, filter ), receive )
			.TrySend( out request );
	}

	/// <summary>Request one private snapshot for three distinct IDs in the supplied order.
	/// A zero in a reply means an empty stack. True indicates local dispatch only.
	/// Dispose on slot or visit change even if the host sends no reply.</summary>
	public static bool TryRequestQuickCounts( string first, string second, string third,
		Action<int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidQuickSet( first, second, third ) ) return false;
		return new QuickCountsRequest( first, second, third, counts =>
			receive( counts.First, counts.Second, counts.Third ) ).TryRead( out request );
	}

	private static bool ValidQuickMask( int mask ) => mask is >= 0 and <= 7;

	/// <summary>Decode a restock estimate against the exact three IDs originally supplied.
	/// Returns the matching IDs in slot order. Zero is a valid empty result, never a purchase.</summary>
	public static bool TryDecodeAffordableQuickSet( string first, string second, string third, int mask,
		out IReadOnlyList<string> products )
	{
		products = null;
		if ( !ValidQuickMask( mask ) || !ValidQuickSet( first, second, third ) ) return false;
		var selected = new List<string>( 3 );
		if ( (mask & 1) != 0 ) selected.Add( first );
		if ( (mask & 2) != 0 ) selected.Add( second );
		if ( (mask & 4) != 0 ) selected.Add( third );
		products = selected.AsReadOnly();
		return true;
	}

	/// <summary>Read an ordered restock estimate. Bit values 1, 2 and 4 identify the first, second
	/// and third affordable slots respectively. Zero means none. Returns null on local refusal.
	/// Dispose on slot or visit changes even if no reply arrives. No quote or purchase is made.</summary>
	public static IDisposable TryRequestAffordableQuickSet( string first, string second, string third,
		bool french, Action<int> receive ) =>
		TryRequestAffordableQuickSet( first, second, third, french, receive, out var request ) ? request : null;

	/// <summary>True indicates local dispatch only. Dispose the handle when leaving this view.</summary>
	public static bool TryRequestAffordableQuickSet( string first, string second, string third,
		bool french, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidQuickSet( first, second, third ) ) return false;
		return new AffordableQuickSetRequest( first, second, third, french, receive ).TrySend( out request );
	}

	private sealed class AffordableQuickSetRequest( string first, string second, string third, bool french,
		Action<int> callback ) : InventoryLookup<int>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.AffordableQuickSetResult += Reply;
			GameManager.ReadAffordableQuickSet( token, first, second, third, french );
		}

		protected override void Unsubscribe() => GameManager.AffordableQuickSetResult -= Reply;

		private void Reply( Guid token, int mask )
		{
			if ( !Matches( token ) ) return;
			if ( !ValidQuickMask( mask ) || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			Complete( mask );
		}
	}

	internal abstract class InventoryLookup<T>( Action<T> receive ) : IDisposable
	{
		private readonly Guid nonce = Guid.NewGuid();
		private DiscardReceipts owner;
		private CityOverlay.Audience audience;

		internal bool TrySend( out IDisposable request )
		{
			request = null;
			if ( !Networking.IsActive || Game.IsOnMenu || Connection.Local is not { } local ) return false;
			audience = new CityOverlay.Audience( GameManager.Current, local, local.Id );
			if ( !audience.IsCurrent ) return false;
			owner = Game.ActiveScene.GetSystem<DiscardReceipts>();
			if ( owner is null || !owner.IsCurrentScene ) return false;

			request = this;
			try
			{
				owner.Retiring += Dispose;
				Send( nonce );
				return true;
			}
			catch
			{
				Dispose();
				// A synchronous reply can start a replacement using the same out variable.
				if ( ReferenceEquals( request, this ) ) request = null;
				return false;
			}
		}

		protected abstract void Send( Guid token );
		protected abstract void Unsubscribe();

		protected bool Matches( Guid requestId )
		{
			if ( receive is null ) return false;
			if ( !owner.IsCurrentScene || !Networking.IsActive || Game.IsOnMenu || !audience.IsBound )
			{
				Dispose();
				return false;
			}
			return requestId == nonce;
		}

		protected void Complete( T value )
		{
			var deliver = receive;
			Dispose();
			try { deliver( value ); }
			catch ( Exception ) { } // Keep other private inventory listeners independent.
		}

		public void Dispose()
		{
			if ( receive is null ) return;
			receive = null;
			Unsubscribe();
			owner.Retiring -= Dispose;
			owner = null;
			audience = null;
		}
	}

	/// <summary>Read suggested additional quantities in target order, including zeroes.
	/// No quote or reservation. Dispose when the plan changes or the view closes, even without a reply.</summary>
	public static bool TryRequestRestockAmounts( string first, int firstTarget, string second, int secondTarget,
		string third, int thirdTarget, Action<int, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidRestockTrio( first, firstTarget, second, secondTarget, third, thirdTarget ) ) return false;
		return new RestockAmountsRequest( firstTarget, secondTarget, thirdTarget,
			token => GameManager.ReadRestockAmounts( first, firstTarget, second, secondTarget, third, thirdTarget, token ),
			amounts => receive( amounts.First, amounts.Second, amounts.Third ) ).TryRead( out request );
	}

	/// <summary>Read suggested additional quantities for two saved targets in order.
	/// Dispose on edits or close. No purchase, quote or reservation.</summary>
	public static bool TryRequestRestockPairAmounts( string first, int firstTarget, string second, int secondTarget,
		Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !ValidRestockPair( first, firstTarget, second, secondTarget ) ) return false;
		// A zero third limit requires the unused reply slot to be exactly zero.
		return new RestockAmountsRequest( firstTarget, secondTarget, 0,
			token => GameManager.ReadRestockPairAmounts( first, firstTarget, second, secondTarget, token ),
			amounts => receive( amounts.First, amounts.Second ) ).TryRead( out request );
	}

	/// <summary>Read the suggested additional quantity for one exact target, including zero.
	/// Dispose on edits or close. No quote, reservation or purchase.</summary>
	public static bool TryRequestRestockSingleAmount( string id, int target, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || target is < 1 or > 9999 || !AddonMetadata.ValidId( id ) ) return false;
		// Both unused reply slots must be zero.
		return new RestockAmountsRequest( target, 0, 0,
			token => GameManager.ReadRestockSingleAmount( id, target, token ),
			amounts => receive( amounts.First ) ).TryRead( out request );
	}

	private abstract class CountReadRequest( Action<(int, int, int)> callback )
		: InventoryLookup<(int, int, int)>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private bool Current => DrnFocus.Has && account > 0 && Connection.Local?.SteamId.Value == account;

		internal bool TryRead( out IDisposable request )
		{
			request = null;
			return Current && TrySend( out request );
		}

		protected bool CurrentRead( Guid token )
		{
			if ( !Matches( token ) ) return false;
			if ( Current ) return true;
			Dispose();
			return false;
		}
	}

	private sealed class RestockAmountsRequest( int firstTarget, int secondTarget, int thirdTarget,
		Action<Guid> sendRead, Action<(int First, int Second, int Third)> callback )
		: CountReadRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.RestockAmountsReply += Reply;
			sendRead( token );
		}

		protected override void Unsubscribe() => GameManager.RestockAmountsReply -= Reply;

		private void Reply( Guid requestId, int a, int b, int c )
		{
			if ( !CurrentRead( requestId ) || a < 0 || a > firstTarget || b < 0 || b > secondTarget || c < 0 || c > thirdTarget ) return;
			Complete( (a, b, c) );
		}
	}

	private sealed class QuickCountsRequest( string first, string second, string third,
		Action<(int First, int Second, int Third)> callback ) : CountReadRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.QuickCountsReply += Reply;
			GameManager.ReadQuickCounts( first, second, third, token );
		}

		protected override void Unsubscribe() => GameManager.QuickCountsReply -= Reply;

		private void Reply( Guid requestId, int a, int b, int c )
		{
			if ( !CurrentRead( requestId ) || a < 0 || b < 0 || c < 0 ) return;
			Complete( (a, b, c) );
		}
	}

	private abstract class HeldPageRequest<T>( int page, Action<string> send, Action<T> callback )
		: InventoryLookup<T>( callback )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected override void Send( Guid token )
		{
			GameManager.HeldItemPageReply += Reply;
			send( token.ToString( "N" ) );
		}

		protected override void Unsubscribe() => GameManager.HeldItemPageReply -= Reply;

		private void Reply( int replyPage, Guid requestId, string rows )
		{
			if ( !Matches( requestId ) || replyPage != page ) return;
			if ( !DrnFocus.Has || Connection.Local?.SteamId.Value != account || Game.Language?.SelectedCode != language )
			{
				Dispose();
				return;
			}
			if ( rows is null or { Length: > 307 } ) return;
			ReadRows( rows );
		}

		protected abstract void ReadRows( string rows );

		protected static bool PositiveCount( string digits, out int value ) =>
			int.TryParse( digits, NumberStyles.None, CultureInfo.InvariantCulture, out value )
			&& value > 0 && value.ToString( CultureInfo.InvariantCulture ) == digits;
	}

	private sealed class FilteredHeldPage( int page, string filter, Action<string> send,
		Action<IReadOnlyList<(string Id, int Count)>> callback )
		: HeldPageRequest<IReadOnlyList<(string Id, int Count)>>( page, send, callback )
	{
		protected override void ReadRows( string rows )
		{
			var items = new List<(string Id, int Count)>( 4 );
			if ( rows.Length != 0 )
			{
				foreach ( var row in rows.Split( '\n' ) )
				{
					var split = row.IndexOf( ':' );
					if ( split < 1 || items.Count == 4 ) return;
					var id = row[..split];
					if ( !AddonMetadata.ValidId( id ) || !id.Contains( filter, StringComparison.OrdinalIgnoreCase )
						|| !PositiveCount( row[(split + 1)..], out var count ) ) return;
					foreach ( var item in items )
						if ( item.Id == id ) return;
					items.Add( (id, count) );
				}
			}
			Complete( items.AsReadOnly() );
		}
	}

	private sealed class HeldStackRequest( string id, Action<int?> callback )
		: HeldPageRequest<int?>( 1, nonce => GameManager.RequestExactHeldItem( id, nonce ), callback )
	{
		protected override void ReadRows( string rows )
		{
			// The menu's (DrnMenu) exact-page contract permits one canonical ID and one positive Int32.
			int? count = null;
			if ( rows.Length != 0 )
			{
				if ( rows.Length > id.Length + 11 || !rows.StartsWith( id + ":", StringComparison.Ordinal ) ) return;
				var digits = rows[(id.Length + 1)..];
				if ( !PositiveCount( digits, out var value ) ) return;
				count = value;
			}

			Complete( count );
		}
	}
}
#endif
