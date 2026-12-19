using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Mount one guide per authenticated outer visit. Internal navigation keeps its revision.</summary>
public partial class DrnBuildGuide
{
	public Func<DrnBuildHelp.HelpContext> ReadContext { get; set; }
	public Func<bool> CanAct { get; set; }
	public Action<DrnBuildHelp.HelpContext> Dismissed { get; set; }

	private enum Route { Help, Planner, Returning, Retired }
	private Route route;
	private DrnBuildHelp Help { get; set; }
	private Panel HelpPage { get; set; }
	private DrnBuildEstimate Estimate { get; set; }
	private DrnBuildHelp retained;
	private DrnBuildHelp.HelpContext context;
	private DrnBuildHelp.PlannerIntent pending;
	private readonly HashSet<Guid> used = new();
	private Guid plannerVisit, actorId;
	private Panel[] path;
	private Func<DrnBuildHelp.HelpContext> source, readHelp;
	private Func<bool> authority, keepHelp, allowHelp, allowEstimate;
	private Action<DrnBuildHelp.HelpContext> dismiss;
	private Action<DrnBuildHelp.PlannerIntent> openPlanner;
	private Action closeHelp;
	private Action<Guid> returnHelp;
	private object phase;
	private bool compact = true, checking, restoring, focusEstimate;
	private int generation;

	public DrnBuildGuide() => StyleSheet.Load( "/Roleplay/Client/Interface/Build/DrnBuildGuide.razor.scss" );

	private bool Current()
	{
		if ( route == Route.Retired || checking ) return false;
		if ( context == null && (!Parent.IsValid() || ReadContext == null || CanAct == null || Dismissed == null) ) return false;
		checking = true;
		try
		{
			var read = ReadContext;
			var gate = CanAct;
			var close = Dismissed;
			if ( !this.IsValid() || IsDeleting || !Parent.IsValid() || Parent.IsDeleting ||
				read == null || gate == null || close == null || !gate() ) return Retire();
			var next = read();
			if ( next == null || next.VisitId == Guid.Empty || next.Revision <= 0 ||
				!ReferenceEquals( next.Scene, Game.ActiveScene ) || !next.Scene.IsValid() ||
				next.Scene.IsDestroyed || next.Scene.IsLoading || !Networking.IsActive ||
				next.Actor is not { IsActive: true } || !ReferenceEquals( next.Actor, Connection.Local ) ||
				next.Actor.Id == Guid.Empty || route == Route.Retired || read != ReadContext || gate != CanAct ||
				close != Dismissed || AncestorsAndSelf.Any( p => !p.IsValid() || p.IsDeleting ) ) return Retire();

			if ( context == null )
			{
				context = next;
				source = read;
				authority = gate;
				dismiss = close;
				path = AncestorsAndSelf.ToArray();
				actorId = next.Actor.Id;
				readHelp = () => Current() ? context : null;
				keepHelp = Current;
				BindHelp();
			}
			else if ( source != read || authority != gate || dismiss != close || !path.SequenceEqual( AncestorsAndSelf ) ||
				!ReferenceEquals( context.Actor, next.Actor ) || actorId != next.Actor.Id ||
				!ReferenceEquals( context.Scene, next.Scene ) || context.VisitId != next.VisitId ||
				context.Revision != next.Revision ) return Retire();
			return true;
		}
		catch { return Retire(); }
		finally { checking = false; }
	}

	private bool Retire()
	{
		if ( route != Route.Retired ) generation++;
		route = Route.Retired;
		phase = null;
		pending = null;
		retained = null;
		plannerVisit = Guid.Empty;
		focusEstimate = false;
		return false;
	}

	private bool VisibleOwner() => Current() && path.All( p => p.IsVisible );
	private bool Ready( object stamp, Route expected ) => phase == stamp && route == expected &&
		VisibleOwner() && DrnFocus.Has && !Input.EscapePressed && phase == stamp && route == expected;

	private void BindHelp()
	{
		var stamp = phase = new object();
		route = Route.Help;
		allowHelp = () => (restoring && route == Route.Returning && Current()) || Ready( stamp, Route.Help );
		openPlanner = intent => Open( stamp, intent );
		closeHelp = () =>
		{
			if ( !Ready( stamp, Route.Help ) ) return;
			var owner = context;
			Retire();
			dismiss( owner );
		};
		generation++;
	}

	private static void Release( Panel owner )
	{
		var focus = InputFocus.Next ?? InputFocus.Current;
		if ( focus.IsValid() && !focus.IsDeleting && focus.AncestorsAndSelf.Contains( owner ) ) focus.Blur();
	}

	private void Open( object stamp, DrnBuildHelp.PlannerIntent intent )
	{
		if ( !Ready( stamp, Route.Help ) || !Help.IsValid() || Help.IsDeleting ||
			intent == null || intent.Token == Guid.Empty || intent.Bookmark is not { } mark ||
			mark.VisitId != context.VisitId || mark.Revision != context.Revision ||
			!(mark.Section == DrnBuildHelp.HelpSection.Costs ||
				(mark.Section == DrnBuildHelp.HelpSection.Refusals && mark.Refusal == DrnBuildHelp.RefusalReason.PlacementBudget)) ||
			!used.Add( intent.Token ) ) return;

		retained = Help;
		pending = intent;
		plannerVisit = intent.Token;
		var ticket = phase = new object();
		route = Route.Planner;
		allowEstimate = () => phase == ticket && route == Route.Planner && Current() && SameHelp();
		returnHelp = id =>
		{
			if ( !Ready( ticket, Route.Planner ) || id != plannerVisit || !ReferenceEquals( pending, intent ) ||
				!SameHelp() || !Estimate.IsValid() || Estimate.IsDeleting || Estimate.Visit != id ) return;
			route = Route.Returning;
			phase = new object();
			focusEstimate = false;
			generation++;
			Release( Estimate );
		};
		focusEstimate = true;
		generation++;
		Release( Help );
	}

	private bool SameHelp() => retained.IsValid() && !retained.IsDeleting && ReferenceEquals( retained, Help ) &&
		HelpPage.IsValid() && !HelpPage.IsDeleting && ReferenceEquals( retained.Parent, HelpPage );

	internal bool Retired => route == Route.Retired;
	internal bool HasActiveEstimate => route is Route.Planner or Route.Returning;

	// CityOverlay consumes Escape before handing it to the current visit.
	internal bool BackToTopic()
	{
		if ( route == Route.Returning ) return true;
		if ( route != Route.Planner || !SameHelp() || !Estimate.IsValid() || Estimate.IsDeleting ) return false;
		returnHelp?.Invoke( plannerVisit );
		return route == Route.Returning;
	}

	// A collapsed drawer leaves focus on its opener. The same workspace may keep
	// navigation focus while Help restores the bookmark. Its own RestoreFocus
	// cancels the queued anchor when a sibling still holds focus.
	private bool OwnNavigationFocus( Panel focus )
	{
#if !SERVER
		if ( focus is not Button || !focus.IsVisible || Parent?.Parent is not DrnWorkspace shell ||
			!ReferenceEquals( shell.Content, this ) || shell.CurrentPage?.Current != true ) return false;
		var nav = shell.Navigation;
		return nav.IsValid() && !nav.IsDeleting && nav.IsVisible && ReferenceEquals( nav.Parent, shell ) &&
			nav.Model is { Retired: false } visit && ReferenceEquals( visit.Owner, shell ) &&
			ReferenceEquals( visit.Bound, nav ) && focus.AncestorsAndSelf.Contains( nav );
#else
		return false;
#endif
	}

	private void Restore()
	{
		if ( !HelpPage.IsVisible || HelpPage.Box.Rect.Height <= 0 || !Help.IsVisible ||
			(Estimate.IsValid() && !Estimate.IsDeleting) || InputFocus.Next != null || !DrnFocus.Has || Input.Pressed( "Chat" ) ) return;
		var focus = InputFocus.Current;
		if ( focus.IsValid() && !focus.IsDeleting && !focus.AncestorsAndSelf.Contains( Help ) && !OwnNavigationFocus( focus ) ) return;
		var intent = pending;
		if ( intent == null || intent.Token != plannerVisit || !VisibleOwner() ) return;
		pending = null;
		plannerVisit = Guid.Empty;
		restoring = true;
		try
		{
			if ( !retained.RestoreFromPlanner( new DrnBuildHelp.PlannerReturn( intent.Token, intent.Bookmark ) ) ||
				!Current() ) { Retire(); return; }
		}
		finally { restoring = false; }
		retained = null;
		BindHelp();
	}

	public override void Tick()
	{
		base.Tick();
		if ( !Current() ) return;
		var bounds = Box.Rect;
		if ( bounds.Width > 0 && bounds.Height > 0 && ScaleFromScreen > 0 )
			compact = bounds.Width * ScaleFromScreen < 720 || bounds.Height * ScaleFromScreen < 530;
		if ( route == Route.Help ) return;
		if ( !SameHelp() ) { Retire(); return; }
		if ( route == Route.Returning ) { Restore(); return; }
		if ( !focusEstimate || !Estimate.IsValid() || !Estimate.IsVisible || !DrnFocus.Has ||
			path.Any( p => !p.IsVisible ) ) return;
		var focus = InputFocus.Next ?? InputFocus.Current;
		if ( focus.IsValid() && !focus.IsDeleting )
		{
			if ( !focus.AncestorsAndSelf.Contains( Help ) ) focusEstimate = false;
			return;
		}
		var first = Estimate.Descendants.OfType<Button>().FirstOrDefault( p => p.IsVisible && !p.IsDeleting );
		if ( first.IsValid() && first.Box.Rect.Height > 0 ) focusEstimate = !first.Focus();
	}

	protected override int BuildHash()
	{
		Current();
		return HashCode.Combine( generation, compact, DrnTheme.Revision );
	}

	public override void OnDeleted()
	{
		Retire();
		base.OnDeleted();
	}
}
