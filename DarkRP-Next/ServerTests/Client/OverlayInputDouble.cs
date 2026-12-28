using Sandbox.UI;

namespace DarkRPNext.Client;

// The broad Client harness mounts no Theme overlay hosts. The isolated parent/dialog fixture compiles the real host.
internal static class DrnOverlayHost
{
    internal static bool OwnsInputFor( Panel owner ) => false;
}
