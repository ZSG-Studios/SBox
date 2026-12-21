using System;
using Sandbox;

namespace DarkRPNext.Client;

// Inventory capacity (Server 456ccf8, Coordinator ruling R-20): the host's real limit, 4096 different items per
// player. Asked again after every item read so it follows buys, drops and discards; shown in the Items card subtitle.
// Nothing is shown until the host answers: no invented capacity.
public partial class DrnInventoryPage
{
	private int capacityUsed = -1, capacityLimit = -1;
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

	/// <summary>"N items · M of 4096 kinds" once the host has answered (" · nearly full" from 90%, " · full" at the limit); just the item count before.</summary>
	private string ItemsSubtitle( int items, int weapons )
	{
		var count = ItemCount( items, weapons );
		return capacityLimit > 0 && capacityUsed >= 0
			? $"{count} · {DrnFormat.Number( capacityUsed )} of {DrnFormat.Number( capacityLimit )} kinds{CapacityNote}"
			: count;
	}

	private string CapacityNote => capacityUsed >= capacityLimit ? " · full" : capacityUsed * 10 >= capacityLimit * 9 ? " · nearly full" : "";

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

	private void ReceiveCapacity( Guid request, int used, int limit, int units )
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
		if ( DrnDevSession.Active && DrnInventoryBrowser.DevCapacityUsed >= 0 ) used = DrnInventoryBrowser.DevCapacityUsed;
		(capacityUsed, capacityLimit) = (Math.Max( 0, used ), limit);
		StateHasChanged();
	}
#else
	private void SubscribeCapacity() { }
	private void UnsubscribeCapacity() { }
#endif
}
