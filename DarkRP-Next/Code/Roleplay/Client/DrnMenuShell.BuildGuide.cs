using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
    private Panel buildHelpButton { get; set; }

    private protected override bool DismissLayer()
    {
        // Escape while a new key is being captured cancels the capture only (Settings · Controls).
        if ( DrnKeyCapture.Cancel() ) return true;
        // Then an open small-screen drawer.
        if ( Panel.IsValid() && Panel.Descendants.OfType<DrnRailDrawer>().Any( d => d.Close() ) ) return true;
        return DismissWorkspace();
    }
}
