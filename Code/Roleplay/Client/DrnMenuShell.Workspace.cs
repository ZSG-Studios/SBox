using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;
#if !SERVER
using Shell = DarkRPNext.Client.DrnWorkspace;
using History = DarkRPNext.Client.DrnWorkspaceHistory;
using Nav = DarkRPNext.Client.DrnWorkspaceNav;
#endif

namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
    private sealed class WorkspaceVisit
    {
        public Panel Host { get; set; }
#if !SERVER
        internal Panel Root, Attached;
        internal TopicVisit Home;
        internal JobsCardOwner Viewer;
        internal Audience Actor;
        internal Vector2 SheetScroll, RailScroll;
        internal bool RestoreSheet, RestoreRail;
        internal string SourcePage;
        internal Panel Origin;
        internal int? OriginCard;
        internal Shell Shell;
        internal Shell.Pages Pages;
        internal Guid BuildVisit;
        internal Shell.Entry Guide, Published;
        internal Shell.Entry Physics { get; set; }
        internal Func<bool> PhysicsBack { get; set; }
        internal Shell.Entry Tools { get; set; }
        internal Func<bool> ToolsBack { get; set; }
        internal Action RetireTools { get; set; }
        internal DrnBuildPages Construction;
        internal long PagesRevision, ApprovalVersion;
        internal object Approval;
        internal int Frames;
#endif
    }

    private WorkspaceVisit workspaceVisit { get; set; }
#if !SERVER
    private WorkspaceVisit workspaceReturn;

    private bool SameWorkspaceHome(WorkspaceVisit work) =>
        work!=null && work.Home==visit && atHome && editingColors==null && ShellPage==work.SourcePage &&
        EnglishNavigation(Game.Language?.SelectedCode) &&
        work.Root.IsValid() && !work.Root.IsDeleting && ReferenceEquals(Panel,work.Root) &&
        ReferenceEquals(work.Home.WorkspaceAudience,work.Actor) && work.Actor?.IsCurrent==true &&
        work.Viewer.Matches(this) && ReferenceEquals(ActiveOverlay(Scene),this);

    private static bool WorkspaceFocus(WorkspaceVisit work,Panel focus) =>
        !focus.IsValid() || focus.IsDeleting || (work.Host.IsValid() && focus.AncestorsAndSelf.Contains(work.Host));

    private bool WorkspaceCurrent(WorkspaceVisit work) =>
        workspaceVisit==work && SameWorkspaceHome(work) && work.Host.IsValid() && !work.Host.IsDeleting &&
        ReferenceEquals(work.Host,work.Attached) && work.Host.AncestorsAndSelf.Contains(work.Root);

    // requested: DrnBuild.TryOpen asked for it (Help page, Build key). There is no Building guide button to check then.
    private void OpenWorkspace(TopicVisit home,int epoch,bool requested=false)
    {
        if(home==null || home!=visit || epoch!=helpEpoch || workspaceVisit!=null || !homeRail.IsValid() ||
            InputFocus.Current is TextEntry || InputFocus.Next is TextEntry || CaptureJobsOwner() is not { } viewer)return;
        if(requested ? !CanInteract() :
            PadControl(PadWorkspace)==null || LeavingFocus(buildHelpButton) || HomeInputMoving(buildHelpButton) ||
            !CanInteract())return;
        var origin=requested ? InputFocus.Next ?? InputFocus.Current : buildHelpButton;
        if(HomeInputMoving(null) || !ReturnPanel(homeRail) ||
            (origin.IsValid() && !origin.AncestorsAndSelf.Contains(Panel)))return;
        var sheet=ReturnPanel(homeSheet);
        var work=new WorkspaceVisit { Home=home, Viewer=viewer, Actor=home.WorkspaceAudience, Root=Panel,
            SourcePage=ShellPage, Origin=origin, RestoreSheet=sheet, RestoreRail=true,
            SheetScroll=sheet ? homeSheet.ScrollOffset : default, RailScroll=homeRail.ScrollOffset };
        if(origin!=null)
            foreach(var card in HomePadOrder)
                if(PadControl(card)==origin){work.OriginCard=card;break;}
        if(!SameWorkspaceHome(work))return;

        work.Guide=new(new History.Route(Nav.Area.Build,Guid.NewGuid(),"Building guide"),true,false,
            (outlet,page)=>MountWorkspaceBuild(work,outlet,page));
        PublishWorkspace(work,null);
        workspaceReturn=null;
        padSelection=null;
        padReturn=null;
        reopenJobs=null;
        freshHome=null;
        workspaceVisit=work;
        helpEpoch++;
        controlsRevision++;
        ReleaseOwnedFocus(work.Root);
        StateHasChanged();
    }

    private void BindDrawerFocus(WorkspaceVisit work,Shell.PageVisit page)
    {
        work.RetireTools?.Invoke();
        work.PhysicsBack=null;
        if(work.Shell?.Navigation is not { } nav)return;
        nav.CanRestoreDrawerFocus=()=>
            WorkspaceCurrent(work) && page.Current && !HomeInputMoving(null) && CanInteract();
    }

    private Panel MountWorkspaceBuild(WorkspaceVisit work,Panel outlet,Shell.PageVisit page)
    {
        BindDrawerFocus(work,page);
        if(work.BuildVisit==Guid.Empty)work.BuildVisit=Guid.NewGuid();
        var context=new DrnBuildHelp.HelpContext(Scene,work.Actor.Local,work.BuildVisit,1);
        var guide=outlet.AddChild<DrnBuildGuide>();
        bool Current() => WorkspaceCurrent(work) && page.Current && work.BuildVisit==context.VisitId;
        guide.ReadContext=()=>Current() ? context : null;
        guide.CanAct=()=>Current() && CanInteract();
        guide.Dismissed=shown=>
        {
            if(ReferenceEquals(context,shown) && Current())LeaveWorkspace(work,true);
        };
        return guide;
    }

    private static void EndBuildVisit(WorkspaceVisit work)
    {
        work.BuildVisit=Guid.Empty;
        work.Approval=null;
        work.ApprovalVersion=0;
        var prior=work.Construction;
        work.Construction=null;
        prior?.Dispose();
    }

    partial void AddPhysicsPage(WorkspaceVisit work,System.Collections.Generic.List<Shell.Entry> rows);

    partial void AddToolShortcutsPage(WorkspaceVisit work,System.Collections.Generic.List<Shell.Entry> rows);

    private void PublishWorkspace(WorkspaceVisit work,Shell.Entry entry)
    {
        work.Published=entry;
        // No old Shortcuts guide row: Protection's Tool shortcuts page (AddToolShortcutsPage) is the shortcuts view.
        var rows=new System.Collections.Generic.List<Shell.Entry> { work.Guide };
        AddPhysicsPage(work,rows);
        AddToolShortcutsPage(work,rows);
        if(entry!=null)
        {
            var offer=work.Construction;
            rows.Add(new(entry.Route,true,false,(outlet,page)=>
            {
                BindDrawerFocus(work,page);
                if(WorkspaceCurrent(work) && page.Current && ReferenceEquals(work.Construction,offer) &&
                    ReferenceEquals(offer.CurrentEntry(),entry))
                    return entry.Mount(outlet,page);
                // A stale navigation row may outlive its offer until the next shell tick.
                return WorkspaceCurrent(work) && page.Current ? MountWorkspaceBuild(work,outlet,page) : null;
            }));
        }
        work.Pages=new Shell.Pages(work,++work.PagesRevision,rows,
            new Nav.Labels("City","Build","Sections","Hide sections","Back","Close"),
            (_,_)=>false,allowLeave:true,allowClose:false);
    }

    private DrnBuildPages OfferConstruction(WorkspaceVisit work,DrnPieceBrowser.Source first)
    {
        // Bind to the outer Build visit, not the page that happened to discover it.
        var id=first.Visit;
        DrnPieceBrowser.Source Read()
        {
            if(!WorkspaceCurrent(work) || work.BuildVisit!=id)return null;
            var next=ReadWorkspaceConstruction();
            return ReferenceEquals(next?.Approval,first.Approval) ? next : null;
        }
        return DrnBuildPages.Offer(work.Actor,id,work.Guide,Guid.NewGuid(),Read);
    }

    // Page.Current reads the shell snapshot. Never poll approval in the shell reader.
    private void RefreshConstruction(WorkspaceVisit work)
    {
        if(!WorkspaceCurrent(work) || work.Shell?.CurrentPage is not { Current:true } page)return;
        // Keep polling existing offers so withdrawal takes effect immediately, even while
        // the player is editing an estimate. A first offer can wait until the topic returns.
        if(work.Construction==null && work.Shell.Content is DrnBuildGuide { HasActiveEstimate:true })return;
        var id=work.BuildVisit;
        var prior=work.Construction;
        var entry=prior?.CurrentEntry();
        if(!WorkspaceCurrent(work) || !page.Current || work.BuildVisit!=id)return;
        if(entry==null && id!=Guid.Empty)
        {
            work.Construction=null;
            prior?.Dispose();
            // No offer allocation on the ordinary guide-only path.
            var source=ReadWorkspaceConstruction();
            if(!WorkspaceCurrent(work) || !page.Current || work.BuildVisit!=id)return;
            // Returning from a disposed child may reuse exactly the same approval.
            // A withdrawn or replaced snapshot cannot re-enter at an old revision.
            var approval=source?.Approval;
            if(approval!=null && (ReferenceEquals(work.Approval,approval) || approval.Version>work.ApprovalVersion))
            {
                work.ApprovalVersion=approval.Version;
                work.Approval=approval;
                var offer=OfferConstruction(work,source);
                entry=offer?.CurrentEntry();
                if(!WorkspaceCurrent(work) || !page.Current || work.BuildVisit!=id)
                {
                    offer?.Dispose();
                    return;
                }
                if(entry!=null)work.Construction=offer;
                else offer?.Dispose();
            }
            else work.Approval=null;
        }
        // Replacing Pages remounts the guide. The old row already checks its exact offer
        // at mount time, so defer this redraw until Back has restored the Costs bookmark.
        if(work.Shell?.Content is DrnBuildGuide { HasActiveEstimate:true })return;
        if(WorkspaceCurrent(work) && page.Current && work.BuildVisit==id &&
            !ReferenceEquals(work.Published,entry))PublishWorkspace(work,entry);
    }
    // Optional authenticated projection. No provider means guide only.
    partial void ProjectWorkspaceConstruction(Audience actor,Guid visitId,ref DrnPieceBrowser.Source source);
    private DrnPieceBrowser.Source ReadWorkspaceConstruction()
    {
        var work=workspaceVisit;
        if(work==null || !WorkspaceCurrent(work) || work.BuildVisit==Guid.Empty ||
            work.Shell?.CurrentPage is not { Current:true } page || !CanInteract())return null;
        var id=work.BuildVisit;
        DrnPieceBrowser.Source source=null;
        try { ProjectWorkspaceConstruction(work.Actor,id,ref source); }
        catch { return null; }
        if(!WorkspaceCurrent(work) || !page.Current || work.BuildVisit!=id || !CanInteract() || source==null ||
            !ReferenceEquals(source.Actor,work.Actor) || source.Visit!=id ||
            source.Approval is not { Version: > 0, ModeAvailable:true } approval || approval.Visit!=id)return null;
        return source;
    }

    private void ClearWorkspace()
    {
        var work=workspaceVisit;
        workspaceReturn=workspaceVisit=null;
        if(work==null)return;
        work.RetireTools?.Invoke();
        work.PhysicsBack=null;
        work.Pages=null;
        EndBuildVisit(work);
        controlsRevision++;
        helpEpoch++;
        if(work.Shell.IsValid() && !work.Shell.IsDeleting)work.Shell.Teardown();
    }

    private void LeaveWorkspace(WorkspaceVisit work,bool restore)
    {
        if(work!=workspaceVisit)return;
        var recover=restore && SameWorkspaceHome(work) && !Input.Pressed("Chat") && !Input.Keyboard.Pressed("TAB") &&
            WorkspaceFocus(work,InputFocus.Current) && WorkspaceFocus(work,InputFocus.Next);
        if(work.Host.IsValid())ReleaseOwnedFocus(work.Host);
        ClearWorkspace();
        if(recover && InputFocus.Next==null)
        {
            work.Frames=8;
            workspaceReturn=work;
        }
        StateHasChanged();
    }

    private void ValidateWorkspace()
    {
        if(workspaceReturn is { } back && (!SameWorkspaceHome(back) || HomeReturnInterrupted() ||
            Input.MouseWheel.y!=0))workspaceReturn=null;
        if(workspaceVisit is not { } work)return;
        if(!SameWorkspaceHome(work) || (work.Attached!=null && (!WorkspaceCurrent(work) ||
            !WorkspaceFocus(work,InputFocus.Next) || !WorkspaceFocus(work,InputFocus.Current) ||
            Input.Pressed("Chat") || ReportOpen(Scene) || Scene.GetAllComponents<PrivateReplies>().Any(p=>p.HandlesInput || p.CoversEditor) ||
            !work.Shell.IsValid() || work.Shell.IsDeleting || work.Shell.Parent!=work.Attached)))
            LeaveWorkspace(work,false);
    }

    private bool DismissWorkspace()
    {
        if(workspaceVisit is not { } work)return false;
        if(WorkspaceCurrent(work) && work.Shell.IsValid() && !work.Shell.IsDeleting &&
            ReferenceEquals(work.Shell.Parent,work.Attached) && work.Shell.CurrentPage?.Current==true &&
            work.Shell.Navigation is { } nav && nav.DismissDrawer(nav.Model))return true;
        if(work.ToolsBack?.Invoke()==true)return true;
        if(work.PhysicsBack?.Invoke()==true)return true;
        if(WorkspaceCurrent(work) && work.Shell?.Content is DrnBuildGuide guide &&
            guide.IsValid() && !guide.IsDeleting && guide.BackToTopic())return true;
        LeaveWorkspace(work,true);
        return true;
    }

    private bool ReturnPanel(Panel panel) =>
        panel.IsValid() && !panel.IsDeleting && panel.IsVisible && panel.Box.Rect.Height>0 &&
        panel.AncestorsAndSelf.Contains(Panel);

    private bool RestoreWorkspaceHome(WorkspaceVisit back)
    {
        if(!SameWorkspaceHome(back) || !CanInteract() || HomeReturnInterrupted() ||
            Input.MouseWheel.y!=0 || Input.Pressed("Use") || Input.Keyboard.Pressed("ENTER") ||
            Input.Pressed("SlotPrev") || Input.Pressed("SlotNext") ||
            (homeRail.IsValid() && homeRail.IsDragScrolling) || (homeSheet.IsValid() && homeSheet.IsDragScrolling))
        {
            workspaceReturn=null;
            return false;
        }

        // Most rail pages have no homeSheet. Restore each surface once, independently of focus.
        if(back.RestoreRail && ReturnPanel(homeRail))
        {
            back.RestoreRail=false;
            homeRail.ScrollTo(back.RailScroll);
        }
        if(back.RestoreSheet && ReturnPanel(homeSheet))
        {
            back.RestoreSheet=false;
            homeSheet.ScrollTo(back.SheetScroll);
        }

        // Razor may replace the originating rail button. Resolve that same card on the new tree.
        var card=back.OriginCard;
        var target=card is int index ? PadControl(index) : back.Origin;
        if(!ReturnPanel(target) || target is Button { Disabled:true })
        {
            target=null;
            if(back.SourcePage=="help")
            {
                card=9;
                target=PadControl(9);
            }
        }
        var waitForTarget=card.HasValue && !ReturnPanel(target);
        if(--back.Frames>0 && (back.RestoreRail || back.RestoreSheet || waitForTarget))return true;
        workspaceReturn=null;
        if(!ReturnPanel(target) || target is Button { Disabled:true } || HomeReturnInterrupted() ||
            !SameWorkspaceHome(back) || !CanInteract())return true;
        if(target.Focus() && Input.UsingController && card is int selected)
            padSelection=(visit,selected,target);
        return true;
    }

    private bool HandleWorkspace()
    {
        if(workspaceVisit is not { } work)
            return workspaceReturn is { } back && RestoreWorkspaceHome(back);
        if(!SameWorkspaceHome(work)){LeaveWorkspace(work,false);return true;}
        if(Input.UsingController && Input.Pressed("Reload") && InputFocus.Current is not TextEntry &&
            InputFocus.Next==null && !HomeInputMoving(null))
        {
            waitingForJobsBackRelease=true;
            return DismissWorkspace();
        }
        if(work.Shell==null)
        {
            if(!work.Host.IsValid() || work.Host.IsDeleting || !work.Host.IsVisible ||
                !WorkspaceFocus(work,InputFocus.Current) || !WorkspaceFocus(work,InputFocus.Next) ||
                !work.Host.AncestorsAndSelf.Contains(work.Root) || work.Host.Box.Rect.Height<=0 ||
                work.Host.Children.Any(p=>!p.IsDeleting))
            {
                if(++work.Frames>8)LeaveWorkspace(work,false);
                return true;
            }
            work.Attached=work.Host;
            work.Shell=Shell.Mount(work.Host,Nav.Area.Build,
                ()=>WorkspaceCurrent(work) ? work.Pages : null,
                _=>LeaveWorkspace(work,true));
            return true;
        }
        RefreshConstruction(work);
        if(!WorkspaceCurrent(work))return true;
        // A catalogue change invalidates the old page before the shell mounts its successor.
        // Only the guide that still owns the current page can close the workspace.
        if(work.Shell.CurrentPage?.Current==true &&
            work.Shell.Content is DrnBuildGuide { Retired:true })LeaveWorkspace(work,false);
        return true;
    }
#else
    private void OpenWorkspace(TopicVisit home,int epoch,bool requested=false) { }
    private void ClearWorkspace() { }
    private void ValidateWorkspace() { }
    private bool DismissWorkspace() => false;
    private bool HandleWorkspace() => false;
#endif
}
