using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
    private Panel buildHelpButton { get; set; }

    private protected override bool DismissLayer()
    {
        // Escape while a new key is being captured cancels the capture only (Settings · Controls).
        if ( DrnKeyCapture.Cancel() ) return true;
        return DismissWorkspace();
    }
}
