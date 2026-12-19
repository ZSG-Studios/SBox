// The business and role a player is on duty for, visible to everyone (roster and name plates: "Hospital · Doctor").
// Set only by the host while the player is on duty; empty when off duty, after leaving or being fired, and on disconnect
// (PlayerData goes with the connection). Business and role names are player-made, so there is no French variant.
public sealed partial class PlayerData
{
	/// <summary>Display name of the business the player is on duty for, or empty.</summary>
	[Sync( SyncFlags.FromHost )] public string PublicBusinessName { get; internal set; } = "";

	/// <summary>Display name of their role there (the rank-0 role for the owner), or empty.</summary>
	[Sync( SyncFlags.FromHost )] public string PublicBusinessRole { get; internal set; } = "";

	internal void SetPublicBusiness( string business, string role )
	{
		if ( !Networking.IsHost ) return;
		business ??= ""; role ??= "";
		if ( PublicBusinessName != business ) PublicBusinessName = business;
		if ( PublicBusinessRole != role ) PublicBusinessRole = role;
	}
}
