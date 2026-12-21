using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// The server owns every decision: discard uses the reviewed held count and the per-action limit it
// reports, protection uses the reviewed count and lock, and Check give only asks for a private preview.
public partial class DrnItemManage
{
	private int amount = 1;
	private bool confirming;
	private string status = "";
	private bool failed;
	// Per-action discard limit from the host; -1 until it answers, 0 when discarding is off.
	private int limit = -1;
	private Guid limitRequest, discardRequest, protectRequest, favoriteRequest;
	private string discardId, protectId, favoriteId;
	private bool protectWanted;
	private double deadline;
	private bool subscribed;

	private bool Busy => discardRequest != Guid.Empty || protectRequest != Guid.Empty || favoriteRequest != Guid.Empty || dropping;
	private bool dropping;
	private int session, selection;
	private string selectedId;
	private DrnInventoryRow reviewedRow;
	private int renderVersion;

	// A refreshed row can represent the same stack. Keep its feedback until identity changes.
	private void SyncSelection()
	{
		var current = DrnInventoryBrowser.Session;
		if ( reviewedRow != Row )
		{
			reviewedRow = Row;
			confirming = false;
			renderVersion++;
		}
		if ( session == current && selectedId == Row?.Id ) return;
		if ( session != current )
		{
			session = current;
			limit = -1;
			limitRequest = Guid.Empty;
		}
		selectedId = Row?.Id;
		selection++;
		amount = 1;
		confirming = dropping = failed = protectWanted = false;
		status = "";
		discardRequest = protectRequest = favoriteRequest = Guid.Empty;
		discardId = protectId = favoriteId = null;
		deadline = 0;
	}

	private bool CurrentSession() => this.IsValid() && !IsDeleting
		&& DrnInventoryBrowser.BindSession() && session == DrnInventoryBrowser.Session;

	private bool CurrentSelection( int version ) => CurrentSession() && version == selection && selectedId == Row?.Id;

	// Compare the complete row record, including changes received before the parent redraws.
	private bool CurrentRow( DrnInventoryRow row ) => row != null && Allowed() && CurrentSession()
		&& selectedId == row.Id && row == Row && row == reviewedRow && DrnInventoryBrowser.Available
		&& DrnInventoryBrowser.Find( row.Id ) == row && session == DrnInventoryBrowser.Session;

	// Drop into the world (Server 98663d1): the amount picker's value, at most the host's per-request limit.
	private void Drop( DrnInventoryRow row )
	{
		if ( !CurrentRow( row ) || Busy || !DrnItemDrops.Droppable( row ) ) return;
		status = "";
		confirming = false;
		var version = selection;
		dropping = true;
		var sent = DrnItemDrops.Send( row, Math.Min( amount, DrnItemDrops.Most( row ) ), ( ok, line ) =>
		{
			if ( !CurrentSelection( version ) ) return;
			dropping = false;
			if ( ok ) amount = 1;
			Report( line, !ok );
		} );
		if ( !sent && CurrentSelection( version ) )
		{
			dropping = false;
			Report( "Dropping is unavailable right now.", true );
		}
	}

	public DrnItemManage() => AddClass( "drn-item-manage" );

	private bool Allowed() => this.IsValid() && !IsDeleting && CanAct?.Invoke() == true;

	private int Most( DrnInventoryRow row ) => Math.Max( 1, limit > 0 ? Math.Min( limit, row.Free ) : row.Free );

	private void Step( DrnInventoryRow row, int delta )
	{
		amount = Math.Clamp( amount + delta, 1, Most( row ) );
		confirming = false;
	}

	public override void Tick()
	{
		base.Tick();
		var allowed = Allowed();
		SyncSelection();
		if ( !subscribed && allowed ) Subscribe();
		DrnItemDrops.Expire();
		if ( limit < 0 && limitRequest == Guid.Empty && allowed )
		{
			limitRequest = Guid.NewGuid();
			GameManager.ReadDiscardLimit( limitRequest );
		}
		if ( Row is { } row && amount > Most( row ) ) amount = Most( row );
		if ( Busy && !dropping && RealTime.NowDouble > deadline )
		{
			discardRequest = protectRequest = favoriteRequest = Guid.Empty;
			Report( "No answer from the server. Try again.", true );
		}
	}

	protected override void OnParametersSet()
	{
		base.OnParametersSet();
		SyncSelection();
	}

	private void Report( string text, bool bad )
	{
		status = text;
		failed = bad;
		StateHasChanged();
	}

	private void Discard( DrnInventoryRow row )
	{
		if ( !CurrentRow( row ) || Busy || !confirming || limit == 0 || row.Free <= 0 || amount < 1 || amount > Most( row ) ) return;
		var request = Guid.NewGuid();
		// Record before sending: a local host answers inside the call.
		discardRequest = request;
		discardId = row.Id;
		deadline = RealTime.NowDouble + 8;
		confirming = false;
		status = "";
		GameManager.RequestReviewedDiscard( row.Id, amount, request.ToString(), row.Quantity );
	}

	private void Protect( DrnInventoryRow row, bool enabled )
	{
		if ( !CurrentRow( row ) || Busy || row.Quantity <= 0 ) return;
		var request = Guid.NewGuid();
		protectRequest = request;
		protectId = row.Id;
		protectWanted = enabled;
		deadline = RealTime.NowDouble + 8;
		status = "";
		GameManager.SetReviewedProtection( row.Id, row.Quantity, row.Flags.HasFlag( DrnItemFlags.Protected ), enabled, false, request );
	}

	private void CheckGive( DrnInventoryRow row )
	{
		if ( !CurrentRow( row ) || Busy || row.Free <= 0 ) return;
		GameManager.PreviewNearbyInventoryGive( row.Id, Math.Min( amount, 8 ), false );
		Report( "Check sent. The answer arrives in private replies.", false );
	}

	// Saved favourite (Server 2ab4657): the host checks ownership and the cap; the row's Favorite flag follows on re-read.
	private void Favorite( DrnInventoryRow row, bool favorite )
	{
		if ( !CurrentRow( row ) || Busy ) return;
		var request = Guid.NewGuid();
		// Record before sending: a local host answers inside the call.
		favoriteRequest = request;
		favoriteId = row.Id;
		deadline = RealTime.NowDouble + 8;
		status = "";
		if ( !GameManager.RequestItemFavorite( request, row.Id, favorite ) )
		{
			favoriteRequest = Guid.Empty;
			Report( "Favorites are unavailable right now.", true );
		}
	}

#if !SERVER
	private void Subscribe()
	{
		subscribed = true;
		GameManager.DiscardLimitReply += OnLimit;
		GameManager.InventoryDiscardOutcome += OnDiscarded;
		GameManager.InventoryDiscardPending += OnDiscardPending;
		GameManager.ReviewedProtectionResult += OnProtected;
		GameManager.ItemFavoriteReply += OnFavorite;
	}

	public override void OnDeleted()
	{
		base.OnDeleted();
		if ( !subscribed ) return;
		GameManager.DiscardLimitReply -= OnLimit;
		GameManager.InventoryDiscardOutcome -= OnDiscarded;
		GameManager.InventoryDiscardPending -= OnDiscardPending;
		GameManager.ReviewedProtectionResult -= OnProtected;
		GameManager.ItemFavoriteReply -= OnFavorite;
	}

	private void OnLimit( Guid request, int value )
	{
		if ( request == Guid.Empty || request != limitRequest || !CurrentSession() ) return;
		limitRequest = Guid.Empty;
		limit = value;
		// A late host limit must not change the quantity under an open confirmation.
		if ( confirming && (limit == 0 || Row is null || amount > Most( Row )) )
		{
			confirming = false;
			if ( Row is { } row ) amount = Math.Min( amount, Most( row ) );
			renderVersion++;
		}
		StateHasChanged();
	}

	private void OnDiscardPending( Guid request, string id, int removed )
	{
		if ( request == Guid.Empty || request != discardRequest || id != discardId || id != Row?.Id || !CurrentSession() ) return;
		deadline = RealTime.NowDouble + 8;
		Report( $"Discarding… {removed} so far.", false );
	}

	private void OnDiscarded( Guid request, string id, int removed, int held, DrnDiscardRefusal reason )
	{
		if ( request == Guid.Empty || request != discardRequest || id != discardId || id != Row?.Id || !CurrentSession() ) return;
		discardRequest = Guid.Empty;
		amount = 1;
		var done = removed > 0 ? $"Discarded {removed}. You now hold {held}." : "Nothing was discarded.";
		Report( reason == DrnDiscardRefusal.None ? done : $"{done} {DiscardReason( reason )}", reason != DrnDiscardRefusal.None );
		DrnInventoryBrowser.Reload();
	}

	private static string DiscardReason( DrnDiscardRefusal reason ) => reason switch
	{
		DrnDiscardRefusal.Disabled => "Discarding is off on this server.",
		DrnDiscardRefusal.Protected => "The server protects this item.",
		DrnDiscardRefusal.Locked => "You protected this item. Remove the protection first.",
		DrnDiscardRefusal.NotOwned => "You don't have that many unequipped.",
		DrnDiscardRefusal.AmountChanged => "The amount you hold changed; check it and try again.",
		DrnDiscardRefusal.OverLimit => "That's more than this server lets you discard at once.",
		_ => "Discarding is unavailable right now. Try again.",
	};

	private void OnProtected( Guid request, string id, int held, bool personal, bool serverProtected )
	{
		if ( request == Guid.Empty || request != protectRequest || id != protectId || id != Row?.Id || !CurrentSession() ) return;
		protectRequest = Guid.Empty;
		Report( personal == protectWanted ? (personal ? "Protected from discard for this session." : "Protection removed.") : "Not changed. The amount you hold changed; check it and try again.", personal != protectWanted );
		DrnInventoryBrowser.Reload();
	}

	private void OnFavorite( Guid request, string product, bool favorite, string reason )
	{
		if ( request == Guid.Empty || request != favoriteRequest || product != favoriteId || product != Row?.Id || !CurrentSession() ) return;
		favoriteRequest = Guid.Empty;
		if ( reason.Length > 0 ) Report( reason, true );
		else Report( favorite ? "Added to Favorites." : "Removed from Favorites.", false );
		DrnInventoryBrowser.Reload();
	}
#else
	private void Subscribe() => subscribed = true;
#endif
}
