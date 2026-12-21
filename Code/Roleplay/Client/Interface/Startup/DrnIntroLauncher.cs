#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Opens the first-time introduction once, or for a returning player the server owner's "What's changed" notice once
/// per notice id (DrnWhatsNew, darkrp/changes.json), after the local player has spawned and the loader is gone.
/// Waits for a quiet moment: no other city panel, no Q/C menu, no text entry.
/// </summary>
public sealed class DrnIntroLauncher : GameObjectSystem<DrnIntroLauncher>
{
    private const float SettleSeconds = 2.5f;
    private RealTimeSince ready;
    private bool waiting, introChecked, asked;

    public DrnIntroLauncher( Scene scene ) : base( scene )
    {
        Listen( Stage.FinishUpdate, 10, Check, "DarkRP Next introduction" );
    }

    private bool Quiet()
    {
        if ( Application.IsDedicatedServer || Scene.IsEditor || Game.IsOnMenu ) return false;
        if ( !ReferenceEquals( Scene, Game.ActiveScene ) || Scene.IsDestroyed || LoadingScreen.IsVisible ) return false;
        if ( !DrnFocus.Has || Game.IsMainMenuVisible || SpawnMenuHost.IsOpen ) return false;
        if ( Connection.Local is not { IsActive: true } ) return false;
        if ( Player.FindLocalPlayer() is not { } player || !player.IsValid() ) return false;
        if ( CityOverlay.ActiveOverlay( Scene ) != null || CityOverlay.ReportOpen( Scene ) ) return false;
        return Sandbox.UI.InputFocus.Current == null && Sandbox.UI.InputFocus.Next == null;
    }

    private void Check()
    {
        // The editor-only dev session counts the introduction as seen and never shows What's changed by itself, so
        // editor checks never have to skip them. Nothing is saved; `rp_intro` and `rp_dev_changes` still open them.
        if ( DrnDevSession.Active ) return;
        if ( asked && DrnWhatsNew.Pending is null ) return;
        if ( !Quiet() ) { waiting = false; return; }
        if ( !waiting ) { waiting = true; ready = 0; return; }
        if ( ready < SettleSeconds ) return;
        if ( !introChecked )
        {
            // A new player gets the introduction, which covers everything, so the server's current notice counts as
            // seen. A returning player (introduction already seen) gets the notice instead, once per notice id.
            var firstVisit = !DrnIntro.Seen;
            if ( firstVisit && !DrnIntro.Show() ) return;
            DrnWhatsNew.BeginJoin( firstVisit );
            introChecked = true;
        }
        if ( !asked ) { asked = GameManager.RequestChangesNotice(); return; }
        DrnWhatsNew.TryShowPending();
    }
}
#endif
