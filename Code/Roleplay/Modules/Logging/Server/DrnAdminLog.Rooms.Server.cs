using DarkRPNext;
using Sandbox;

// Room rentals in the admin log: create, offer, accept, leave, keys, rent and eviction.
public sealed partial class GameManager
{
	partial void LogRoom( string action, long actor, long target, string detail ) =>
		DrnAdminLog.Account( DrnLogCategory.Property, action, actor, target, detail );
}
