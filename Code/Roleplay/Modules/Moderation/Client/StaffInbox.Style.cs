#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public sealed partial class StaffInbox
{
    private const string BadgeSheet = "/Roleplay/Modules/Moderation/Client/StaffInbox.razor.scss";
    private readonly List<Panel> badgeRoots = new();
    private Panel badgeRoot;
    private StyleSheet themePalette;
    private bool themeLoaded;

    private static void HideRoot( Panel root )
    {
        if ( !root.IsValid() || root.IsDeleting ) return;
        root.Style.PointerEvents = PointerEvents.None;
        root.Style.Display = DisplayMode.None;
    }

    partial void HideBadge()
    {
        HideRoot( badgeRoot );
        if ( !ReferenceEquals( badgeRoot, Panel ) ) HideRoot( Panel );
        badgeRoot = null;
        if ( retired || Recipient == null ) badgeRoots.Clear();
    }

    private bool PrepareBadge( Panel root )
    {
        if ( !Pending || !root.IsValid() || root.IsDeleting )
        {
            HideBadge();
            return false;
        }
        if ( ReferenceEquals( root, badgeRoot ) ) return true;

        HideRoot( badgeRoot );
        badgeRoot = root;
        // Stay measurable but invisible until the existing notice-stack pass places this root.
        root.Style.PointerEvents = PointerEvents.None;
        root.Style.Opacity = 0;
        root.Style.Position = PositionMode.Absolute;
        root.Style.Right = Length.Percent( 2 );
        // Width comes from StaffInbox.razor.scss (5 tile units = $drn-side-width).
        root.Style.MaxWidth = Length.Percent( 30 );
        root.Style.MaxHeight = Length.Percent( 100 );
        root.Style.Overflow = OverflowMode.Hidden;
        root.Style.Display = DisplayMode.Flex;
        badgeRoots.RemoveAll( previous => !previous.IsValid() || previous.IsDeleting );
        if ( !badgeRoots.Any( previous => ReferenceEquals( previous, root ) ) )
        {
            badgeRoots.Add( root );
            root.StyleSheet.Load( BadgeSheet );
        }
        if ( !ReferenceEquals( root, Panel ) || !ReferenceEquals( root, badgeRoot ) )
        {
            HideRoot( root );
            return false;
        }
        if ( Pending && root.IsValid() && !root.IsDeleting ) return true;
        HideBadge();
        return false;
    }

    partial void PlaceBadge( bool obscured )
    {
        var root = Panel;
        if ( PrepareBadge( root ) ) root.Style.Opacity = obscured ? 0 : 1;
    }

    protected override void OnTreeBuilt()
    {
        base.OnTreeBuilt();
        var root = Panel;
        if ( !PrepareBadge( root ) ) return;
        if ( !themeLoaded ) { root.StyleSheet.Load( DrnThemedPanel.ComponentSheet ); themeLoaded = true; }
        DrnThemeSheet.Bind( root, ref themePalette );
        foreach ( var child in root.Descendants )
        {
            if ( !child.IsValid() || child.IsDeleting ) continue;
            child.Style.PointerEvents = PointerEvents.None;
            if ( child.HasClass( "badge" ) )
            {
                child.Style.Width = Length.Percent( 100 );
                child.Style.FlexDirection = FlexDirection.Column;
            }
        }
    }
}
#endif
