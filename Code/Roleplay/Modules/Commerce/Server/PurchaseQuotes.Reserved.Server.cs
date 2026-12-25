namespace DarkRPNext;

// Shop and store purchases keep room for an open process, like every other way an item arrives.
internal sealed partial class PurchaseQuotes
{
	static partial void Reserved( Profile buyer, RpSettings settings, string id, ref string refusal )
	{
		if ( buyer.Processes.Count > 0 && !DrnInventoryRoom.Fits( buyer, settings, id, 1 ) )
			refusal = "Inventory space is kept for what you're making. Finish or cancel it first.";
	}
}
