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
    internal readonly List<string> civicEvents = [];
    internal void CivicEvent(string icon, string title, string body) => civicEvents.Add(title);

    // Public law news joins the announcements the law checks count; a quiet enactment is only recorded.
    partial void LawChanged(string title, string body) => notices.Add(title + "|" + body);
}
