using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnToolShortcutView
{
    private Func<bool> current;
    public Func<bool> IsCurrent
    {
        get => current;
        set
        {
            if(ReferenceEquals(current,value))return;
#if !SERVER
            Retire();
            dismissedFrame=null;
            heldBack=false;
#endif
            current=value;
        }
    }
    private bool covered;
    private Func<bool> coverage;
    public Func<bool> IsCovered
    {
        get => coverage;
        set
        {
            if(ReferenceEquals(coverage,value))return;
#if !SERVER
            Retire();
#endif
            covered=false;
            coverage=value;
        }
    }
    private Func<object> readDrawerCycle;
    public Func<object> ReadDrawerCycle
    {
        get => readDrawerCycle;
        set
        {
            if(ReferenceEquals(readDrawerCycle,value))return;
#if !SERVER
            Retire();
            drawerCycle=null;
#endif
            readDrawerCycle=value;
        }
    }
    private static string PositionText(string text) => text?.Replace(" · Key "," · Position ");
    public DrnToolShortcutView() { StyleSheet.Load("/Roleplay/Client/Interface/Build/DrnToolShortcutView.razor.scss"); }

    private sealed class Control { public Panel Button { get; set; } }
#if SERVER
    // The shared Razor tree needs the shape of its bindings, but no server
    // visit can publish a step or retain a tool assignment.
    private sealed class Step
    {
        internal Control Primary { get; }
        internal Control Cancel { get; }
        internal Control[] Slots { get; }
        internal string[] Captions { get; }
        internal string Summary { get; }
        internal string PrimaryText { get; }
        internal string Mode { get; }
        internal string Review { get; }
        internal bool Picking { get; }
        public DrnQuickTools Picker { get; set; }
    }
    private Step step => null;
    private string feedback => null;
#else
    // A fresh stamp also owns its refs. Late clears cannot reach the next review.
    private sealed class Step
    {
        internal Control Primary=new(), Cancel=new();
        internal Control[] Slots;
        internal string[] Captions;
        internal string Summary, PrimaryText, Mode, Review;
        internal int Column=-1;
        internal bool Picking, Bound;
        internal object Capture;
        public DrnQuickTools Picker { get; set; }
    }
    private Step step;
    private string feedback;
#endif
    protected override int BuildHash() => HashCode.Combine(step,feedback,covered,DrnTheme.Revision);

    private void Click(Step shown,Control control,int col=-1)
    {
#if !SERVER
        var button=control.Button;
        if(!ReferenceEquals(step,shown) || Blocked() || !ReferenceEquals(shown.Capture,offer) || !Attached(button) || !Quiet() || Input.EscapePressed ||
            (InputFocus.Next!=null && InputFocus.Next!=button) || !Live())return;
        if(control==shown.Cancel){MarkDismissed();Start();return;}
        if(offer==null){if(control==shown.Primary)Capture();return;}
        if(shown.Mode==null)
        {
            if(control!=shown.Primary)return;
            if(InputFocus.Next==button || InputFocus.Current==button)button.Blur();
            Show(new Step { Picking=true });
            return;
        }
        if(!offer.CanChoose(shown.Mode) || !ReferenceEquals(step,shown) || Blocked())return;
        if(col>=0 && col<10 && shown.Slots?[col]==control)
        {
            var text=offer.Preview(shown.Mode,col);
            if(!ReferenceEquals(step,shown) || Blocked() || !Live())return;
            if(string.IsNullOrWhiteSpace(text)){Positions(shown.Mode,true);return;}
            Show(new Step { Mode=shown.Mode, Column=col, Review=text, PrimaryText="Assign",
                Summary="Check the change, then assign." });
            return;
        }
        if(control!=shown.Primary || shown.Review==null || shown.Column<0 || shown.Column>=10)return;
        var reviewed=offer;
        // Consume the control before calling the sink. Keep its owner valid during Assign.
        Show(null);
        bool sent;
        try { sent=reviewed.Assign(shown.Mode,shown.Column); }
        finally { Retire(); }
        if(!sent && Admitted())Capture("Could not assign. Check the current layout.");
#endif
    }

    // DrnMenuShell handles the navigation drawer first. A typed picker Escape may
    // already have closed it before the scene-stage Back reaches the page.
    public bool DismissStep()
    {
#if !SERVER
        if(!Admitted()){Retire();return false;}
        if(Blocked()){MarkDismissed();return true;}
        if(dismissedFrame==Application.FrameCount || (heldBack && BackDown()))return true;
        var shown=step;
        if(shown==null || (!shown.Picking && shown.Mode==null))return false;

        // A true result also keeps a blocked edge from falling through to page.Open.
        if(InputFocus.Next!=null || (InputFocus.Current!=null && !Attached(InputFocus.Current)) ||
            !Quiet())return true;
        var capture=offer;
        if(capture==null || !ReferenceEquals(shown.Capture,capture) || !Live() ||
            (shown.Mode!=null && !capture.CanChoose(shown.Mode)))
        {
            if(ReferenceEquals(step,shown))Retire();
            return true;
        }
        if(!ReferenceEquals(step,shown) || !ReferenceEquals(offer,capture))return true;
        MarkDismissed();
        if(shown.Review!=null)Positions(shown.Mode);
        else Start();
        return true;
#else
        return false;
#endif
    }

#if !SERVER
    private ulong? dismissedFrame;
    private bool heldBack;
    private static bool BackDown() => Input.Keyboard.Down("ESCAPE") ||
        (Input.UsingController && Input.Down("Reload"));
    private void MarkDismissed()
    {
        dismissedFrame=Application.FrameCount;
        heldBack=BackDown();
    }
    private Func<bool> owner;
    private Panel host,lastFocus;
    private object visit;
    private DrnToolAssignment offer;
    private int generation;
    private bool Admitted() => this.IsValid() && !IsDeleting && Parent.IsValid() && DrnFocus.Has &&
        AncestorsAndSelf.All(p=>p.IsValid() && !p.IsDeleting && p.IsVisible) && IsCurrent?.Invoke()==true;
    private bool Owns(object token) => token!=null && ReferenceEquals(token,visit) &&
        ReferenceEquals(owner,IsCurrent) && ReferenceEquals(host,Parent) && Admitted() && ReferenceEquals(token,visit);
    private bool Live() => Owns(visit) && generation==DrnLoadout.Generation && (offer==null || offer.Current);
    private bool Attached(Panel p) => p.IsValid() && !p.IsDeleting && p.IsVisible && p.AncestorsAndSelf.Contains(this);
    private bool Quiet() => Input.MouseWheel==Vector2.Zero && InputFocus.Current is not TextEntry &&
        InputFocus.Next is not TextEntry && !Input.Pressed("Chat") &&
        AncestorsAndSelf.All(p=>!p.IsDragScrolling);

    // A whole drawer visit can occur between ticks. Latch the interruption
    // even when the first observer is a delayed event and the page is clear.
    private object drawerCycle;
    private bool Blocked() => !ObserveDrawer(out _) || covered;
    private bool ObserveDrawer(out bool hidden)
    {
        hidden=true;
        var read=ReadDrawerCycle;
        var cycle=Admitted() ? read?.Invoke() : null;
        if(cycle==null || !ReferenceEquals(read,ReadDrawerCycle) || IsCovered==null)
        {
            Retire();
            drawerCycle=null;
            return false;
        }
        hidden=IsCovered();
        if(hidden || (visit!=null && !ReferenceEquals(drawerCycle,cycle)))
        {
            covered=true;
            // QuickTools needs its own focus. Retire without invoking Pick or Cancel.
            if(step?.Picking==true)Show(null);
        }
        drawerCycle=cycle;
        return true;
    }

    private void Resume()
    {
        covered=false;
        if(step is not { } saved){Start();return;}
        // Reuse the captured proposal, never the pre-drawer event targets.
        Show(new Step {
            Summary=saved.Summary, PrimaryText=saved.PrimaryText, Mode=saved.Mode,
            Column=saved.Column, Review=saved.Review, Captions=saved.Captions?.ToArray(),
            Slots=saved.Slots?.Select(_=>new Control()).ToArray()
        });
    }

    private void Show(Step next)
    {
        var old=step;
        if(next!=null)next.Capture=offer;
        step=next;
        lastFocus=measuring=null;
        if(old?.Picker is { } picker && picker.IsValid() && !picker.IsDeleting)picker.Retire();
    }
    private void Retire()
    {
        visit=null;
        offer=null;
        owner=null;
        host=null;
        feedback=null;
        Show(null);
    }
    private void Capture(string reason=null)
    {
        Retire();
        if(!Admitted())return;
        var token=visit=new object();
        owner=IsCurrent;
        host=Parent;
        generation=DrnLoadout.Generation;
        offer=DrnToolAssignment.Capture(()=>Owns(token));
        if(!Live()){Retire();return;}
        Start(reason);
    }
    private void Start(string reason=null)
    {
        if(offer==null || !offer.Names.Any(offer.CanChoose))
        {
            var hint=DrnLoadout.Busy ? "Waiting for the current layout." :
                !DrnLoadout.Ready ? "Open Inventory and reload your shortcuts." :
                !DrnLoadout.Inventory.IsValid() || !DrnLoadout.Inventory.HasWeapon<Toolgun>() ?
                "You need a tool gun to assign a shortcut." : "No approved tools available. Check your tool access.";
            offer=null;
            Show(new Step { Summary=hint, PrimaryText=DrnLoadout.Busy ? null : "Check again" });
            return;
        }
        Show(new Step { PrimaryText="Choose tool", Summary=reason ??
            $"Bar {offer.Bar+1}" });
    }
    private void Positions(string mode,bool invalid=false)
    {
        var captions=Enumerable.Range(0,10).Select(i=>offer.Caption(i)).ToArray();
        Show(new Step { Mode=mode, Captions=captions, Slots=captions.Select(_=>new Control()).ToArray(),
            Summary=$"{DrnLoadout.Label("t:"+mode)} · Bar {offer.Bar+1} · " +
                (invalid ? "No change here. Choose another position." : "Choose a position.") });
    }
    private void PickerTick(Step shown)
    {
        var picker=shown.Picker;
        if(!Attached(picker)){if(shown.Bound)Start();return;}
        if(shown.Bound){if(!picker.IsOpen)Start();return;}
        var capture=offer;
        bool Current(object stamp) => ReferenceEquals(stamp,shown) && ReferenceEquals(step,shown) &&
            ReferenceEquals(capture,offer) && ReferenceEquals(picker,shown.Picker) && Attached(picker) && !Blocked() && Live();
        shown.Bound=true;
        if(!Current(shown))return;
        if(!picker.Bind(shown,capture.Names,null,Current,
            mode=>Current(shown) && capture.CanChoose(mode),
            mode=>{if(Current(shown) && Quiet() && capture.CanChoose(mode))Positions(mode);},
            ()=>{if(Current(shown)){MarkDismissed();Start();}}) && Current(shown))Start();
    }

    private Panel measuring;
    private (float Width,float Height) revealedSize;
    private (float Width,float Height,float Top,float TargetWidth,float TargetHeight,float TargetTop) sample;

    private void RevealControl(Step page)
    {
        var focus=InputFocus.Current;
        if(!Attached(focus) || !(focus==page.Primary.Button || focus==page.Cancel.Button ||
            page.Slots?.Any(slot=>slot.Button==focus)==true) ||
            !focus.AncestorsAndSelf.All(p=>p.IsValid() && !p.IsDeleting && p.IsVisible))
        {
            lastFocus=measuring=null;
            return;
        }
        var body=Box.Rect;
        var target=focus.Box.Rect;
        if(!(body.Width>0 && body.Height>0 && target.Width>0 && target.Height>0) ||
            !float.IsFinite(body.Width) || !float.IsFinite(body.Height) || !float.IsFinite(body.Top) ||
            !float.IsFinite(body.Bottom) || !float.IsFinite(target.Width) || !float.IsFinite(target.Height) ||
            !float.IsFinite(target.Top) || !float.IsFinite(target.Bottom))
        {
            measuring=null;
            return;
        }

        // Manual scrolling consumes this reveal. Panning changes target.Top,
        // so only a different focus or viewport size may arm another one.
        (float Width,float Height) size=(body.Width,body.Height);
        if(lastFocus==focus && revealedSize==size){measuring=null;return;}
        if(Input.MouseWheel!=Vector2.Zero || focus.AncestorsAndSelf.Any(p=>p.IsDragScrolling))
        {
            lastFocus=focus;
            revealedSize=size;
            measuring=null;
            return;
        }
        if(InputFocus.Next!=null || !Quiet()){measuring=null;return;}
        var bounds=(size.Width,size.Height,body.Top,target.Width,(float)target.Height,target.Top);
        if(measuring!=focus || sample!=bounds)
        {
            measuring=focus;
            sample=bounds;
            return;
        }
        measuring=null;
        lastFocus=focus;
        revealedSize=size;
        if(target.Top<body.Top || target.Bottom>body.Bottom)ScrollIntoView(target);
    }

    public override void Tick()
    {
        base.Tick();
        if(heldBack && !BackDown())heldBack=false;
        if(!ObserveDrawer(out var hidden))return;
        if(!Live() || (step!=null && !ReferenceEquals(step.Capture,offer)) ||
            (step?.Mode is { } mode && (offer==null || !offer.CanChoose(mode))))
        {
            if(hidden){Retire();return;}
            covered=false;
            Capture();
        }
        else if(covered && !hidden)Resume();
        if(step==null)return;
        feedback=DrnLoadout.Presentation.Text;
        if(covered)return;
        if(step is { Picking:true } shown){PickerTick(shown);return;}
        RevealControl(step);
    }
    protected override void OnVisibilityChanged()
    {
        base.OnVisibilityChanged();
        if(!IsVisible)Retire();
    }
    public override void OnDeleted(){Retire();base.OnDeleted();}
#endif
}
