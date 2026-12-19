using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
    private sealed class BuildGuideVisit
    {
        internal TopicVisit Home;
        internal Vector2 Scroll;
        internal Func<DrnBuildHelp.HelpContext> Read;
        internal Func<bool> Current;
        internal Action<DrnBuildHelp.HelpContext> Close;
    }

    private BuildGuideVisit buildHelp, buildReturn;
    private Panel buildHelpButton { get; set; }
    private DrnBuildGuide guidePanel { get; set; }

    private void ClearBuildGuide()
    {
        buildHelp = buildReturn = null;
        guidePanel = null;
    }

    private void ReturnFromBuildHelp( BuildGuideVisit page )
    {
        if ( buildHelp != page ) return;
        var prior = guidePanel;
        ClearBuildGuide();
        helpEpoch++;
        if ( prior.IsValid() ) ReleaseOwnedFocus( prior );
        if ( page.Home == visit && atHome && InputFocus.Next == null ) buildReturn = page;
        StateHasChanged();
    }

    private protected override bool DismissLayer()
    {
        // Escape while a new key is being captured cancels the capture only (Settings · Controls).
        if ( DrnKeyCapture.Cancel() ) return true;
        if ( DismissWorkspace() ) return true;
        if ( buildHelp is not { } page ) return false;
        if ( !guidePanel.IsValid() || !guidePanel.BackToTopic() ) ReturnFromBuildHelp( page );
        return true;
    }

    private bool HandleBuildGuide()
    {
        if ( buildHelp is { } current )
        {
            if ( !current.Current() || (guidePanel.IsValid() && guidePanel.Retired) )
                ReturnFromBuildHelp( current );
            return true;
        }
        if ( buildReturn is not { } restored ) return false;
        if ( restored.Home != visit || !atHome || editingColors != null || InputFocus.Next != null ||
            InputFocus.Current != null || !EnglishNavigation( Game.Language?.SelectedCode ) ||
            HomeInputMoving( null ) || !restored.Home.IsCurrent( Scene ) )
        {
            buildReturn = null;
            return false;
        }
        if ( !homeSheet.IsValid() || homeSheet.IsDeleting || !buildHelpButton.IsValid() ||
            buildHelpButton.IsDeleting || buildHelpButton.Box.Rect.Height <= 0 ) return true;
        buildReturn = null;
        homeSheet.ScrollTo( restored.Scroll );
        buildHelpButton.Focus();
        return true;
    }
}
