using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Only the project MenuScene launcher supplies navigation and the lifetime guard.
public sealed class DrnStartupMenu : PanelComponent
{
    private const string StartupSheet = "/Roleplay/Client/Interface/Startup/DrnStartupView.razor.scss";
    private readonly System.Collections.Generic.List<Panel> styledRoots = new();
    private Func<bool> owns;
    private DrnStartupView.Actions actions;
    private DrnStartupView view;
    private Panel mountedRoot;
    private bool requested;
    private int origin;

    internal bool Requested => requested;
    internal bool ShowingGuide => view.IsValid() && !view.IsDeleting && !view.Retired && view.ShowingGuide;

    public void Bind( Func<bool> ownsMenu, Action browseServers, Action back ) =>
        Bind( ownsMenu, new DrnStartupView.Actions( browseServers, back ) );

    public void Bind( Func<bool> ownsMenu, DrnStartupView.Actions offered )
    {
        Suspend();
        owns = ownsMenu;
        actions = offered;
        origin = 0;
        Resume();
    }

    public void Resume()
    {
        if ( view != null && view.Retired ) Suspend();
        if ( requested || Application.IsDedicatedServer || owns?.Invoke() != true ) return;
        requested = true;
        MountIfReady();
    }

    private void MountIfReady()
    {
        var root = Panel;
        if ( !requested || !ReferenceEquals( view, null ) || !root.IsValid() || root.IsDeleting ) return;
        root.Style.PointerEvents = PointerEvents.None;
        root.Style.Width = Length.Percent( 100 );
        root.Style.Height = Length.Percent( 100 );

        // A click can arrive after Panel changed but before the next component update.
        DrnStartupView mounted = null;
        bool Current() => requested && ReferenceEquals( view, mounted ) &&
            ReferenceEquals( Panel, root ) && root.IsValid() && !root.IsDeleting && owns?.Invoke() == true;
        Action Route( Action action )
        {
            if ( action == null ) return null;
            return () =>
            {
                if ( !Current() ) return;
                // The view retires before invoking its action. Never treat navigation as root loss.
                Suspend();
                action();
            };
        }

        var offered = actions ?? new DrnStartupView.Actions( null, null );
        mounted = DrnStartupView.Mount( root, Current, offered with
        {
            Servers = Route( offered.Servers ), Back = Route( offered.Back ), Settings = Route( offered.Settings ),
            Controls = Route( offered.Controls )
        }, origin );
        if ( mounted == null ) return;
        mountedRoot = root;
        view = mounted;

        // The menu owns this parent across visits. Never attach to an arbitrary preview host.
        if ( !Current() || !mounted.IsValid() || mounted.IsDeleting || mounted.Retired ||
            !ReferenceEquals( mounted.Parent, root ) ) return;
        styledRoots.RemoveAll( previous => !previous.IsValid() || previous.IsDeleting );
        if ( styledRoots.Exists( previous => ReferenceEquals( previous, root ) ) ) return;
        styledRoots.Add( root );
        root.StyleSheet.Load( StartupSheet );
    }

    protected override void OnUpdate()
    {
        if ( !requested ) return;
        if ( owns?.Invoke() != true ) { Suspend(); return; }
        if ( !ReferenceEquals( view, null ) )
        {
            // The host still owns this visit and will not Bind again for a replacement Panel.
            if ( !ReferenceEquals( mountedRoot, Panel ) || !mountedRoot.IsValid() || mountedRoot.IsDeleting )
                DetachView();
            else if ( !view.IsValid() || view.IsDeleting || view.Parent != Panel || view.Retired )
            {
                Suspend();
                return;
            }
        }
        MountIfReady();
    }

    public void Suspend()
    {
        requested = false;
        DetachView();
    }

    private void DetachView()
    {
        var old = view;
        view = null;
        mountedRoot = null;
        if ( ReferenceEquals( old, null ) ) return;
        origin = old.Origin;
        if ( old.IsValid() && !old.IsDeleting ) old.Retire();
    }

    private void Release()
    {
        Suspend();
        owns = null;
        actions = null;
    }

    protected override void OnDisabled()
    {
        Release();
        base.OnDisabled();
    }

    protected override void OnDestroy()
    {
        Release();
        styledRoots.Clear();
        base.OnDestroy();
    }
}

