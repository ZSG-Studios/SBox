namespace DarkRPNext;

// Activities keeps who is away privately on the dedicated host (clients get DrnActivities.IsAway). Business only reads it,
// so an away worker's shift ends and the store's NPC comes back.
public sealed partial class DrnActivitiesHost
{
	/// <summary>Dedicated host: true while <paramref name="player"/> is marked away.</summary>
	internal static bool IsAwayOnHost( Connection player ) =>
		player is not null && Game.ActiveScene is { } scene && scene.IsValid() && Get( scene ) is { } host
		&& host.visitors.TryGetValue( player.Id, out var visitor ) && visitor.Away;
}
