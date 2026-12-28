#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;
using Shell = DarkRPNext.Client.DrnWorkspace;
using History = DarkRPNext.Client.DrnWorkspaceHistory;
using Nav = DarkRPNext.Client.DrnWorkspaceNav;

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
    partial void AddToolShortcutsPage(WorkspaceVisit work,System.Collections.Generic.List<Shell.Entry> rows)
    {
        if(!SameWorkspaceHome(work) || work.Actor.Local is not { IsActive:true } local ||
            local.SteamId.Value<=0 || work.Actor.Id==Guid.Empty || Scene.IsLoading ||
            GameManager.LocalJobRevision==null)return;

        work.Tools ??= new Shell.Entry(
            new History.Route(Nav.Area.Build,Guid.NewGuid(),"Tool shortcuts",work.Guide.Route.Id),
            true,false,(outlet,page)=>MountToolShortcuts(work,outlet,page));
        rows.Add(work.Tools);
    }

    private Panel MountToolShortcuts(WorkspaceVisit work,Panel outlet,Shell.PageVisit page)
    {
        if(page==null || work.Tools==null || !WorkspaceCurrent(work) || !page.Current)return null;
        var shell=work.Shell;
        var nav=shell.Navigation;
        var root=work.Root;
        var host=work.Attached;
        var actor=work.Actor;
        var local=actor.Local;
        var account=local.SteamId.Value;
        var role=GameManager.LocalJobRevision;
        var tools=work.Tools;
        var guide=work.Guide;
        bool retired=false;

        bool OwnsPage() => !retired && WorkspaceCurrent(work) && ReferenceEquals(root,work.Root) &&
            ReferenceEquals(host,work.Attached) && ReferenceEquals(actor,work.Actor) &&
            ReferenceEquals(local,Connection.Local) && local.IsActive && local.Id==actor.Id &&
            account>0 && local.SteamId.Value==account && role!=null && ReferenceEquals(role,GameManager.LocalJobRevision) &&
            !Scene.IsLoading && shell.IsValid() && !shell.IsDeleting && ReferenceEquals(shell,work.Shell) &&
            ReferenceEquals(shell.Parent,host) && ReferenceEquals(page,shell.CurrentPage) && page.Current &&
            ReferenceEquals(tools,work.Tools) && ReferenceEquals(guide,work.Guide) &&
            page.Initial?.Destination.Id==tools.Route.Id && ReferenceEquals(nav,shell.Navigation) &&
            nav.IsValid() && !nav.IsDeleting && ReferenceEquals(nav.Parent,shell) &&
            outlet.IsValid() && !outlet.IsDeleting && ReferenceEquals(outlet.Parent,shell);

        if(!OwnsPage())return null;
        BindDrawerFocus(work,page);
        var child=new DrnToolShortcutView();
        bool Current() => OwnsPage() && ReferenceEquals(shell.Content,child) &&
            child.IsValid() && !child.IsDeleting && child.IsVisible && ReferenceEquals(child.Parent,outlet) &&
            outlet.IsVisible && nav.IsVisible;
        bool FocusOwned() => WorkspaceFocus(work,InputFocus.Current) && WorkspaceFocus(work,InputFocus.Next) &&
            !Input.Pressed("Chat");
        // Sections can cover a live review before its list is drawn.
        bool Admitted() => Current() && FocusOwned();
        bool Covered() => !Admitted() || nav.CoversPage;
        bool Back()
        {
            if(!OwnsPage() || !ReferenceEquals(shell.Content,child))return false;
            if(Covered() || InputFocus.Next!=null || child.DismissStep())return true;
            if(!Covered() && InputFocus.Next==null)page.Open(page.Row(guide.Route.Id));
            return true;
        }
        void Retire()
        {
            if(retired)return;
            retired=true;
            work.ToolsBack=null;
            work.RetireTools=null;
            if(child.IsValid() && !child.IsDeleting)
            {
                child.IsCurrent=null;
                child.IsCovered=null;
                child.ReadDrawerCycle=null;
            }
        }

        work.RetireTools=Retire;
        work.ToolsBack=Back;
        child.IsCurrent=Admitted;
        child.IsCovered=Covered;
        child.ReadDrawerCycle=()=>Admitted() ? nav.DrawerCycle : null;
        child.Parent=outlet;
        return child;
    }
}
#endif
