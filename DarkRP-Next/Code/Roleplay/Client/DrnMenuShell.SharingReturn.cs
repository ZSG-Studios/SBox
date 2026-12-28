#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

// The shell's per-frame work: the live palette, build-guide requests and moving any old topic view to its rail page.
// (The old builder-sharing focus return lived here; it only served the old topic view and is gone, R-11 step 7.)
public partial class DrnMenuShell
{
    protected override void OnUpdate()
    {
        base.OnUpdate();
        BindTheme();
        ServeBuildRequest();
        RouteRailTopic();
    }
}
#endif
