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
    partial void AddPhysicsPage(WorkspaceVisit work,System.Collections.Generic.List<Shell.Entry> rows)
    {
        // Initial publication precedes shell attachment. Admission uses the captured Home owner.
        if(!SameWorkspaceHome(work) || work.Actor.Local is not { IsActive:true } local ||
            local.SteamId.Value<=0 || work.Actor.Id==Guid.Empty || Scene.IsLoading ||
            GameManager.LocalJobRevision==null)return;

        work.Physics ??= new Shell.Entry(
            new History.Route(Nav.Area.Build,Guid.NewGuid(),"Physics gun",work.Guide.Route.Id),
            true,false,(outlet,page)=>MountWorkspacePhysics(work,outlet,page));
        rows.Add(work.Physics);
    }

    private Panel MountWorkspacePhysics(WorkspaceVisit work,Panel outlet,Shell.PageVisit page)
    {
        if(page==null || work.Physics==null || work.Guide==null)return null;
        var shell=work.Shell;
        var actor=work.Actor;
        var role=GameManager.LocalJobRevision;
        var guide=work.Guide;
        var physics=work.Physics;
        Panel child=null;
        bool mounting=true;

        bool Current() => WorkspaceCurrent(work) && ReferenceEquals(work.Actor,actor) &&
            actor.Local.SteamId.Value>0 && !Scene.IsLoading && role!=null &&
            ReferenceEquals(role,GameManager.LocalJobRevision) &&
            shell.IsValid() && !shell.IsDeleting && ReferenceEquals(work.Shell,shell) &&
            ReferenceEquals(shell.Parent,work.Attached) && ReferenceEquals(shell.CurrentPage,page) &&
            page.Current && ReferenceEquals(work.Physics,physics) && ReferenceEquals(work.Guide,guide) &&
            page.Initial?.Destination.Id==physics.Route.Id &&
            outlet.IsValid() && !outlet.IsDeleting && outlet.IsVisible && ReferenceEquals(outlet.Parent,shell) &&
            (mounting || (child.IsValid() && !child.IsDeleting && child.IsVisible && ReferenceEquals(child.Parent,outlet) &&
                ReferenceEquals(shell.Content,child)));

        bool Back()
        {
            if(mounting || !Current())return false;
            if(WorkspaceFocus(work,InputFocus.Current) && WorkspaceFocus(work,InputFocus.Next))
                page.Open(page.Row(work.Guide.Route.Id));
            return true;
        }

        if(!Current())return null;
        BindDrawerFocus(work,page);
        try { child=DrnPhysicsPage.Mount(outlet,Current,()=>Back()); }
        finally { mounting=false; }
        if(!child.IsValid() || child.IsDeleting || !ReferenceEquals(child.Parent,outlet))return null;
        work.PhysicsBack=Back;
        return child;
    }
}
#endif
