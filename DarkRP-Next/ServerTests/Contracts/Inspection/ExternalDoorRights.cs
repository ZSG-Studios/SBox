namespace DarkRPNext;

// Inspection exercises property title and grant decisions on a map with no business premises or party grants.
// These optional modules are outside the fixture; its real property ownership and access rules remain linked.
internal static class Businesses
{
    internal static bool HasPremisesAccess(Connection actor, string group) => false;
    internal static string ForPremises(string group) => null;
}

internal static class DrnParties
{
    internal static bool Allows(long owner, long recipient, DrnPartyPermission permission) => false;
}
