#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    // Display choices are local UI settings. Never put inventory or shortcut assignments here.
    private DrnBarOwner displayOwner;
    private Action releaseAdmission, unbindDisplay, unbindHome;
    private Panel displayHome; // the open M menu's root (DrnMenu.OpenPanel), tracked by identity
    private BarLink homeLink;

    private static bool ReadDisplay( string key, out string value )
    {
        value = null;
        try
        {
            value = Game.Cookies.Get( key, (string)null );
            return true;
        }
        catch ( Exception ) { return false; }
    }

    private bool DisplayAllowed() => BarScope( Scene, manager, recipient, account );

    private void UpdateDisplayOwner()
    {
        if ( !DisplayAllowed() )
        {
            ReleaseDisplayOwner();
            return;
        }
        displayOwner ??= new DrnBarOwner( ReadDisplay, ( key, value ) => Game.Cookies.Set( key, value ) );
        if ( releaseAdmission != null && displayOwner.Resolver( Scene, manager, recipient, account ) == null )
            ReleaseDisplayOwner();

        if ( releaseAdmission == null )
        {
            releaseAdmission = displayOwner.Admit( Scene, manager, recipient, account, DisplayAllowed );
            if ( releaseAdmission == null ) return;
            unbindDisplay = BindBarPreferences( displayOwner.Resolver );
        }

        UpdateBarPreferences();
        var current = DrnMenu.OpenPanel( Scene );
        if ( !ReferenceEquals( current, displayHome ) )
        {
            UnbindDisplayHome();
            if ( current.IsValid() )
            {
                displayHome = current;
                homeLink = barLink;
                unbindHome = DrnMenu.BindBarPreferences( Scene, CurrentBarBinding );
            }
        }
        else if ( current.IsValid() && !ReferenceEquals( homeLink, barLink ) )
        {
            homeLink = barLink;
            DrnMenu.RefreshBarPreferences( Scene );
        }
    }

    private void UnbindDisplayHome()
    {
        var detach = unbindHome;
        unbindHome = null;
        var prior = displayHome;
        displayHome = null;
        homeLink = null;
        if ( prior.IsValid() ) detach?.Invoke();
    }

    private void ReleaseDisplayOwner()
    {
        UnbindDisplayHome();
        var detach = unbindDisplay;
        var revoke = releaseAdmission;
        unbindDisplay = releaseAdmission = null;
        if ( detach != null ) detach();
        else if ( barLink != null ) ReleaseBarPreferences();
        revoke?.Invoke();
    }
}
#endif
