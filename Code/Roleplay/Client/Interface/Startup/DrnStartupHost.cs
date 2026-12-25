using Sandbox;
using Sandbox.Modals;

namespace DarkRPNext.Client;

/// <summary>Only the local project menu scene contains this component.</summary>
public sealed class DrnStartupHost : Component
{
#if !SERVER
    private readonly Game.Overlay overlay = new();
    private DrnStartupMenu menu;
    private DrnJoinPresentation joining;
    private bool serving, connecting;
    private string offeredIdent;
    private int attempt;
    // Statics survive the menu scene reload that follows a failed join.
    private static bool joinFailed;
    private bool sawFailure;

    private bool Here() => !Application.IsDedicatedServer && Scene.IsValid() &&
        !Scene.IsEditor && Scene == Game.ActiveScene && Game.IsOnMenu && menu.IsValid() &&
        menu.Active && menu.GameObject == GameObject;

    // The platform can keep its dock open over the selected game's menu.
    private bool Visible() => Here() && !Networking.IsConnecting && !Networking.IsActive;
    private bool Available() => Visible() && !overlay.IsOpen && !LoadingScreen.IsVisible;

    private void Browse( string expected )
    {
        // The view has retired even if the project changed between drawing and clicking.
        serving = false;
        if ( !Available() || string.IsNullOrWhiteSpace( expected ) || expected != Game.Ident ) return;
        Game.Overlay.ShowServerList( new ServerListConfig( expected ) );
    }

    protected override void OnUpdate()
    {
        if ( !menu.IsValid() )
        {
            Clear();
            menu = GetComponent<DrnStartupMenu>();
        }
        if ( !Here() ) { Clear(); return; }

        if ( Networking.IsConnecting )
        {
            if ( serving ) { menu.Suspend(); serving = false; }
            if ( !connecting )
            {
                if ( !menu.Panel.IsValid() || menu.Panel.IsDeleting )
                {
                    // Still waiting for a root, unless the native loader already took over.
                    connecting = LoadingScreen.IsVisible;
                    return;
                }
                connecting = true;
                joinFailed = false;
                var id = ++attempt;
                joining = DrnJoinPresentation.TryBegin( menu.Panel,
                    () => id == attempt && connecting && Here() && Networking.IsConnecting, true );
            }
            else if ( joining != null && !joining.Refresh( menu.Panel ) ) joining = null;
            return;
        }
        if ( connecting ) EndJoin();
        if ( !Visible() )
        {
            if ( serving ) menu.Suspend();
            serving = false;
            return;
        }
        var ident = Game.Ident;
        if ( string.IsNullOrWhiteSpace( ident ) ) ident = null;
        // Keep Help and its focus intact. Refresh Browse when the player returns.
        if ( serving && menu.Requested && sawFailure == joinFailed && (offeredIdent == ident || menu.ShowingGuide) ) return;
        // s&box owns the platform dock. Game.Close is ignored on a menu scene.
        offeredIdent = ident;
        sawFailure = joinFailed;
        menu.Bind( Visible, new DrnStartupView.Actions(
            ident == null ? null : () => Browse( ident ), null,
            Settings: () => Overlay( () => Game.Overlay.ShowSettingsModal( null ) ),
            Controls: () => Overlay( Game.Overlay.ShowBinds ),
            CanInteract: Available,
            Notice: joinFailed ? "Couldn't join the city. Check your connection, then browse for a server and try again." : null ) );
        serving = menu.Requested;
    }

    private void Overlay( System.Action open )
    {
        serving = false;
        if ( !Available() ) return;
        open();
    }

    private void EndJoin()
    {
        // A join that ends back on the menu without a session failed, unless the player cancelled it.
        if ( !Networking.IsActive && Game.IsOnMenu && !DrnJoinPresentation.Cancelled ) joinFailed = true;
        DrnJoinPresentation.Cancelled = false;
        connecting = false;
        ++attempt;
        joining?.Dispose();
        joining = null;
    }

    private void Clear()
    {
        if ( connecting ) EndJoin();
        if ( serving && menu.IsValid() ) menu.Suspend();
        serving = false;
    }

    protected override void OnDisabled() => Clear();
    protected override void OnDestroy() => Clear();
#endif
}
