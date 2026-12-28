using Sandbox.UI;
namespace DarkRPNext.Client;

// The Client harness links the Home owner. Exercise mounting and teardown with a
// single synthetic outlet. History and actual Razor layout have separate fixtures.
internal sealed class DrnWorkspaceNav
{
    internal object Model { get; } = new();
    internal Func<bool> CanRestoreDrawerFocus { get; set; }
    // No expanded drawer exists in this minimal outlet. The workspace suite links the real navigation.
    internal bool DismissDrawer(object visit) => false;
    public enum Area { City, Build }
    public sealed record Labels(string City, string Build, string Show, string Hide, string Back, string Close);
}
internal static class DrnWorkspaceHistory
{
    public sealed record Route(DrnWorkspaceNav.Area Area, Guid Id, string Title);
    public enum Change { Open, Back, Refresh, Leave, Close }
}
internal static class DrnPieceBrowser
{
    public sealed record Snapshot(Guid Visit, long Version, bool ModeAvailable);
    public sealed record Source(object Actor, Guid Visit, Snapshot Approval);
}
// This fixture never receives a catalogue from the server. The Build pages
// suite links the real offer and replaces this boundary for approved visits.
internal sealed class DrnBuildPages : IDisposable
{
    internal static DrnBuildPages Offer(CityOverlay.Audience actor, Guid visit, DrnWorkspace.Entry guide,
        Guid route, Func<DrnPieceBrowser.Source> read) => null;
    internal DrnWorkspace.Entry CurrentEntry() => null;
    public void Dispose() { }
}
internal sealed class DrnWorkspace : Panel
{
    public DrnWorkspaceNav Navigation { get; } = new();
    public sealed record Entry(DrnWorkspaceHistory.Route Route, bool Allowed, bool Advanced,
        Func<Panel,PageVisit,Panel> Mount);
    public sealed record Pages(object scope, long revision, IEnumerable<Entry> rows,
        DrnWorkspaceNav.Labels labels, Func<DrnWorkspaceHistory.Route,Guid,bool> contains,
        bool allowLeave, bool allowClose);
    public sealed class PageVisit
    {
        public bool Current { get; set; }
    }
    public PageVisit CurrentPage { get; } = new();
    public Panel Content { get; private set; }
    public static DrnWorkspace Mount(Panel owner, DrnWorkspaceNav.Area area, Func<Pages> read,
        Action<DrnWorkspaceHistory.Change> exited)
    {
        var entry = read()?.rows.FirstOrDefault(e => e.Allowed && e.Route.Area == area);
        if (entry == null) return null;
        var shell = owner.AddChild<DrnWorkspace>();
        shell.CurrentPage.Current = true;
        shell.Content = entry.Mount(shell, shell.CurrentPage);
        return shell;
    }
    public void Teardown()
    {
        CurrentPage.Current = false;
        Content = null;
    }
}
