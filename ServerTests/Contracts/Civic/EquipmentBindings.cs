// The Civic fixture has no equipment tick. Use the profile's reservation provider
// so inventory reads and durable debits see the same equipped units.
public sealed partial class GameManager
{
    private int EquippedUnits(Connection owner, string product) =>
        profiles.ReservedUnits?.Invoke(owner.SteamId.Value, product) ?? 0;
}
