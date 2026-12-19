using DarkRPNext;

// Communication's view of profiles (Modules/Communication/Server/DrnCommsHost.Server.cs).
public sealed partial class GameManager
{
	/// <summary>Communication: a connected player with a ready profile in the active scene.</summary>
	internal static bool CommsReady( Connection owner ) =>
		owner is not null && Current is { } manager && manager.ProfileReady( owner ) && Connection.All.Contains( owner );
}
