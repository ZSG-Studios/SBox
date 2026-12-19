using Sandbox.UI;

namespace DarkRPNext.Client;

// Only the rendered child is substituted. DrnMenuShell's visit, owner, Back and retirement
// logic is linked directly. Construction210 tests the real planner handlers separately.
internal static class DrnBuildHelp
{
    public sealed record HelpContext( Scene Scene, Connection Actor, Guid VisitId, long Revision );
}

internal sealed class DrnBuildGuide : Panel
{
    public Func<DrnBuildHelp.HelpContext> ReadContext { get; set; }
    public Func<bool> CanAct { get; set; }
    public Action<DrnBuildHelp.HelpContext> Dismissed { get; set; }
    internal bool Retired { get; set; }
    internal bool InPlanner { get; set; }
    internal bool HasActiveEstimate => InPlanner;
    internal bool BackToTopic()
    {
        if ( Retired || !InPlanner ) return false;
        InPlanner = false;
        return true;
    }
}

public partial class DrnMenuShell
{
    internal int GuideRedraws { get; private set; }
    private void StateHasChanged() => GuideRedraws++;
}
