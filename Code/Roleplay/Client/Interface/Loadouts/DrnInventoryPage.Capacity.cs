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
	private double capacityDeadline;

	private void TickCapacity()
	{
		if ( capacityRequest != Guid.Empty && RealTime.NowDouble > capacityDeadline ) capacityRequest = Guid.Empty;
		// One read per finished item page: the browser's generation moves on every request and reply.
		if ( capacityRequest != Guid.Empty || !DrnInventoryBrowser.Available || capacityGeneration == DrnInventoryBrowser.Generation ) return;
		SubscribeCapacity();
		capacityGeneration = DrnInventoryBrowser.Generation;
		var request = Guid.NewGuid();
		// Record before sending: a local host answers inside the call.
		capacityRequest = request;
		capacityDeadline = RealTime.NowDouble + 6;
		if ( !GameManager.RequestInventoryCapacity( request ) ) capacityRequest = Guid.Empty;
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
		if ( request != capacityRequest ) return;
		capacityRequest = Guid.Empty;
		if ( DrnDevSession.Active && DrnInventoryBrowser.DevCapacityUsed >= 0 ) used = DrnInventoryBrowser.DevCapacityUsed;
		(capacityUsed, capacityLimit) = (Math.Max( 0, used ), limit);
		StateHasChanged();
	}
#else
	private void SubscribeCapacity() { }
	private void UnsubscribeCapacity() { }
#endif
}
