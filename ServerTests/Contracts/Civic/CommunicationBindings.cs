namespace DarkRPNext
{
    // The civic contract has no staff sanctions or communication-system visitors.
    internal static class DrnStaffAdmin
    {
        internal static bool IsStaffMuted(Connection connection) => false;

        internal static void ConsoleAssign(StaffAccess access, string accountText, string groupId) =>
            throw new NotSupportedException("Staff group administration requires the staff host.");
    }

    internal static class DrnCommsHost
    {
        internal static bool Blocks(long recipient, long sender) => false;

        internal static void Spoke(Connection speaker, float range) { }

        internal static void Notice(Connection owner, string icon, string text, int tone, float seconds = 5) { }
    }
}

public sealed partial class GameManager
{
    // Election checks exercise state transitions without the communication event feed.
    internal void CivicEvent(string icon, string title, string body) { }
}
