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

	// Drop into the world (Server 98663d1): the amount picker's value, at most the host's per-request limit.
	private void Drop( DrnInventoryRow row )
	{
		if ( !Allowed() || Busy || !DrnItemDrops.Droppable( row ) ) return;
		status = "";
		confirming = false;
		dropping = DrnItemDrops.Send( row, Math.Min( amount, DrnItemDrops.Most( row ) ), ( ok, line ) =>
		{
			dropping = false;
			if ( ok ) amount = 1;
			if ( this.IsValid() ) Report( line, !ok );
		} );
		if ( !dropping ) Report( "Dropping is unavailable right now.", true );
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
		if ( !subscribed && Allowed() ) Subscribe();
		DrnItemDrops.Expire();
		if ( limit < 0 && limitRequest == Guid.Empty && Allowed() )
		{
			limitRequest = Guid.NewGuid();
			GameManager.ReadDiscardLimit( limitRequest );
		}
		if ( Row is { } row && amount > Most( row ) ) amount = Most( row );
		if ( Busy && RealTime.NowDouble > deadline )
		{
			discardRequest = protectRequest = favoriteRequest = Guid.Empty;
			Report( "No answer from the server. Try again.", true );
		}
	}

	protected override void OnParametersSet()
	{
		base.OnParametersSet();
		if ( Row?.Id != discardId && Row?.Id != protectId && Row?.Id != favoriteId && !Busy ) confirming = false;
	}

	private void Report( string text, bool bad )
	{
		status = text;
		failed = bad;
		StateHasChanged();
	}

	private void Discard( DrnInventoryRow row )
	{
		if ( !Allowed() || Busy || row == null || amount < 1 || amount > Most( row ) ) return;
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
		if ( !Allowed() || Busy || row == null || row.Quantity <= 0 ) return;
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
		if ( !Allowed() || row == null || row.Free <= 0 ) return;
		GameManager.PreviewNearbyInventoryGive( row.Id, Math.Min( amount, 8 ), false );
		Report( "Check sent. The answer arrives in private replies.", false );
	}

	// Saved favourite (Server 2ab4657): the host checks ownership and the cap; the row's Favorite flag follows on re-read.
	private void Favorite( DrnInventoryRow row, bool favorite )
	{
		if ( !Allowed() || Busy || row == null ) return;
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
		if ( request != limitRequest ) return;
		limit = value;
		StateHasChanged();
	}

	private void OnDiscardPending( Guid request, string id, int removed )
	{
		if ( request != discardRequest || id != discardId ) return;
		deadline = RealTime.NowDouble + 8;
		Report( $"Discarding… {removed} so far.", false );
	}

	private void OnDiscarded( Guid request, string id, int removed, int held, DrnDiscardRefusal reason )
	{
		if ( request != discardRequest || id != discardId ) return;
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
		if ( request != protectRequest || id != protectId ) return;
		protectRequest = Guid.Empty;
		Report( personal == protectWanted ? (personal ? "Protected from discard for this session." : "Protection removed.") : "Not changed. The amount you hold changed; check it and try again.", personal != protectWanted );
		DrnInventoryBrowser.Reload();
	}

	private void OnFavorite( Guid request, string product, bool favorite, string reason )
	{
		if ( request != favoriteRequest || product != favoriteId ) return;
		favoriteRequest = Guid.Empty;
		if ( reason.Length > 0 ) Report( reason, true );
		else Report( favorite ? "Added to Favorites." : "Removed from Favorites.", false );
		DrnInventoryBrowser.Reload();
	}
#else
	private void Subscribe() => subscribed = true;
#endif
}
