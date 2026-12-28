using System;
using Sandbox;

namespace DarkRPNext.Client;

// Inventory capacity (project rule): the limits the host's owner set on different items
// and on units, if any. Asked again after every item read so it follows buys, drops and discards; shown in the Items card subtitle.
// Nothing is shown until the host answers: no invented capacity.
public partial class DrnInventoryPage
{
	private int capacityUsed = -1, capacityLimit = -1;
	private int capacityUnits = 0, capacityUnitLimit = 0; // Only the client assigns them.
	private Guid capacityRequest;
	private int capacityGeneration = -1;
	private double capacityDeadline, nextCapacityRequest;

	private double capacityRetryAt;
	private bool capacityRetried;

	private void CapacityFailed( double now )
	{
		capacityRequest = Guid.Empty;
		capacityUsed = capacityLimit = -1;
		capacityRetryAt = capacityRetried ? 0 : now + 1;
		StateHasChanged();
	}

	private void TickCapacity()
	{
		var now = RealTime.NowDouble;
		var generation = DrnInventoryBrowser.Generation;
		if ( capacityGeneration != generation )
		{
			// A new page or session drops the old retry, but keeps host pacing across pages.
			capacityRequest = Guid.Empty;
			capacityRetryAt = 0;
			capacityRetried = false;
		}
		else if ( capacityRequest != Guid.Empty )
		{
			if ( now >= capacityDeadline ) CapacityFailed( now );
			return;
		}
		else if ( capacityRetryAt == 0 || now < capacityRetryAt ) return;

		if ( now < nextCapacityRequest || !DrnInventoryBrowser.Available ) return;
		SubscribeCapacity();
		capacityRetried = capacityGeneration == generation;
		capacityRetryAt = 0;
		capacityGeneration = generation;
		var request = Guid.NewGuid();
		// Record before sending: a local host answers inside the call.
		capacityRequest = request;
		capacityDeadline = now + 6;
		nextCapacityRequest = now + 0.25;
		if ( !GameManager.RequestInventoryCapacity( request ) && capacityRequest == request )
			CapacityFailed( RealTime.NowDouble );
	}

	/// <summary>"N items · M of L kinds · U of V units", each part only when the host sets that limit (" · nearly full" from 90%, " · full" at it).</summary>
	private string ItemsSubtitle( int items, int weapons )
	{
		var count = ItemCount( items, weapons );
		if ( capacityUsed < 0 ) return count;
		if ( capacityLimit > 0 ) count += $" · {DrnFormat.Number( capacityUsed )} of {DrnFormat.Number( capacityLimit )} kinds";
		if ( capacityUnitLimit > 0 ) count += $" · {DrnFormat.Number( capacityUnits )} of {DrnFormat.Number( capacityUnitLimit )} units";
		return count + CapacityNote;
	}

	private string CapacityNote => Reached( 100 ) ? " · full" : Reached( 90 ) ? " · nearly full" : "";

	// Has either limit that is set been filled to this percentage?
	private bool Reached( int percent ) => capacityLimit > 0 && capacityUsed * 100L >= (long)capacityLimit * percent
		|| capacityUnitLimit > 0 && capacityUnits * 100L >= (long)capacityUnitLimit * percent;

#if !SERVER
	private bool capacitySubscribed;

	private void SubscribeCapacity()
	{
		if ( capacitySubscribed ) return;
		capacitySubscribed = true;
		GameManager.InventoryCapacityReply += ReceiveCapacity;
	}

	private void UnsubscribeCapacity()
	{
		if ( !capacitySubscribed ) return;
		capacitySubscribed = false;
		GameManager.InventoryCapacityReply -= ReceiveCapacity;
	}

	private void ReceiveCapacity( Guid request, int used, int limit, int units, int unitLimit )
	{
		if ( request == Guid.Empty || !SyncSession() || request != capacityRequest ) return;
		capacityRequest = Guid.Empty;
		if ( !DrnInventoryBrowser.Available || capacityGeneration != DrnInventoryBrowser.Generation ) return;
		var now = RealTime.NowDouble;
		if ( now >= capacityDeadline )
		{
			CapacityFailed( now );
			return;
		}
		if ( DrnDevSession.Active && DrnInventoryBrowser.DevCapacityUsed >= 0 ) (used, limit) = (DrnInventoryBrowser.DevCapacityUsed, GameManager.InventoryMaxStacks);
		(capacityUsed, capacityLimit, capacityUnits, capacityUnitLimit) = (Math.Max( 0, used ), limit, units, unitLimit);
		StateHasChanged();
	}
#else
	private void SubscribeCapacity() { }
	private void UnsubscribeCapacity() { }
#endif
}
