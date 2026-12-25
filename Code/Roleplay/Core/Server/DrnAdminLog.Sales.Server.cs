using DarkRPNext;

// Activity log for hooks whose owners are compiled alone by the store suites, so these live outside ActivityLog/*.

public sealed partial class GameManager
{
	static partial void LogCarSold( long buyer, long seller, string model, int cost ) =>
		DrnAdminLog.Account( DrnLogCategory.Money, "car bought", buyer, seller, $"{model} for ${cost}" );
}

namespace DarkRPNext
{
	internal sealed partial class DrnPassengerSeats
	{
		static partial void LogRefused( Connection rider, GameObject vehicle ) =>
			DrnAdminLog.Write( DrnLogCategory.Suspicious, "passenger refused", rider, vehicle.Name, at: vehicle.WorldPosition );
	}
}
