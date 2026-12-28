using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
#if SERVER
    // The shared shell reads the epoch, but the server never opens a workspace.
    private const int helpEpoch = 0;
#else
    private int helpEpoch;
#endif
}
