using DarkRPNext;

public sealed partial class GameManager
{
	private bool TryOwnedBusinessPremises( GameObject door, long account, out string premises )
	{
		premises = null;
		if ( PropertyTitleLookup.Get( Scene ) is not { } titles
			|| titles.Lookup( door, out var title ) != PropertyLookupStatus.Found || title.Title.Owner != account )
			return false;
		premises = title.Door.Group.GroupId;
		return true;
	}

	// Here and not in Business, which must not name Downtown (module cycle).
	private static string CurrentPremises( string group ) => DowntownBuildings.Current( group );

	private static string BusinessPremisesName( string group ) =>
		DowntownBuildings.All.FirstOrDefault( b => b.GroupId == group )?.Title ?? group;
}
