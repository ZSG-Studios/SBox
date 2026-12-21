namespace DarkRPNext
{
    internal static class DrnParties
    {
        // The Civic garage fixture runs with Parties disabled.
        internal static bool Allows(long owner, long actor, DrnPartyPermission permission) => false;
    }
}

public sealed partial class GameManager
{
    // The fixture registers map vehicles and does not load a player-owned vehicle journal.
    private void OwnedGarage(Connection caller, string action, string id, ref string status, ref string rows)
    {
    }

    private bool TryLocateOwned(Connection caller, string id, Guid request) => false;
}
