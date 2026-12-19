using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;
#if !SERVER
using H = DarkRPNext.Client.DrnWorkspaceHistory;
#endif
using Nav = DarkRPNext.Client.DrnWorkspaceNav;

namespace DarkRPNext.Client;

public partial class DrnWorkspace
{
	private Nav Header { get; set; }
	private Panel Outlet { get; set; }

#if !SERVER
	public sealed record Entry( H.Route Route, bool Allowed, bool Advanced, Func<Panel, PageVisit, Panel> Mount );

	// Parent snapshots contain browse destinations only. An excluded parent excludes its descendants.
	public sealed class Pages
	{
		internal readonly H.Snapshot Snapshot;
		private readonly Dictionary<Guid, Entry> entries;
		internal Entry Find( Guid key ) => entries[key];

		public Pages( object scope, long revision, IEnumerable<Entry> rows, Nav.Labels labels,
			Func<H.Route, Guid, bool> contains, bool allowLeave, bool allowClose )
		{
			var offered = rows?.Where( e => e is { Allowed: true, Advanced: false, Mount: not null, Route: not null } )
				.ToArray() ?? throw new ArgumentNullException( nameof( rows ) );
			var map = offered.ToDictionary( e => e.Route.Id );
			bool Reachable( Entry entry )
			{
				var area = entry.Route.Area;
				int left = offered.Length;
				while ( entry.Route.Parent is Guid id )
					if ( --left == 0 || !map.TryGetValue( id, out entry ) || entry.Route.Area != area ) return false;
				return true;
			}
			var approved = offered.Where( Reachable ).ToArray();
			entries = approved.ToDictionary( e => e.Route.Id );
			Snapshot = new H.Snapshot( scope, revision, approved.Select( e => e.Route ), labels,
				contains, allowLeave, allowClose );
		}
	}

	public sealed class PageVisit
	{
		private readonly DrnWorkspace shell;
		private readonly Nav.Visit nonce;
		private H.Location location;
		private bool restored;

		internal PageVisit( DrnWorkspace shell, H.Location location )
		{
			this.shell = shell;
			this.location = location;
			nonce = shell.Header.Model;
		}

		public bool Current => location != null && ReferenceEquals( shell.CurrentPage, this ) &&
			(shell.mounting || (shell.Content.IsValid() && !shell.Content.IsDeleting &&
				ReferenceEquals( shell.Content.Parent, shell.Outlet ))) &&
			shell.Live() && ReferenceEquals( shell.Header.Model, nonce ) && !nonce.Retired &&
			ReferenceEquals( shell.Read(), shell.catalog );

		public H.Location Initial => Current ? location : null;
		public Nav.Row Row( Guid id ) => Current ? nonce.Rows.FirstOrDefault( r => r.Id == id.ToString( "N" ) ) : null;
		public bool Open( Nav.Row row ) => Current && shell.history.Open( nonce, row );

		// Publish changes while the page owns the outlet, before a section switch.
		public bool Remember( H.Browsing state )
		{
			if ( !Current || !shell.history.Remember( nonce, state ) ) return false;
			restored = true;
			return true;
		}

		// Called by a child once its exact item has been laid out, never on resize.
		public bool RestoreAnchor( Guid id, Panel scroll, Panel item )
		{
			if ( restored || !Current || location.State.Anchor != id ||
				!scroll.IsValid() || scroll.IsDeleting || !scroll.IsVisible ||
				!item.IsValid() || item.IsDeleting || !item.IsVisible ||
				!scroll.AncestorsAndSelf.Contains( shell.Content ) || !item.AncestorsAndSelf.Contains( scroll ) ||
				scroll.Box.Rect.Height <= 0 || item.Box.Rect.Height <= 0 ) return false;
			restored = true;
			if ( scroll.IsDragScrolling || InputFocus.Next != null ) return false;
			scroll.ScrollIntoView( item.Box.Rect );
			return true;
		}

		internal void Retire() => location = null;
	}

	private Panel owner;
	private H history;
	private Pages catalog;
	private Func<Pages> read;
	private Action<H.Change> exited;
	private Func<Panel> returnTarget;
	private Nav.Area initial;
	private bool retired, updating, mounting;
	public PageVisit CurrentPage { get; private set; }
	public Panel Content { get; private set; }
	public Nav Navigation => Header;

	public DrnWorkspace() => StyleSheet.Load( "/Roleplay/Client/Interface/Theme/DrnWorkspace.razor.scss" );

	public static DrnWorkspace Mount( Panel parent, Nav.Area initial, Func<Pages> read,
		Action<H.Change> exited, Func<Panel> returnTarget = null )
	{
		if ( !parent.IsValid() || parent.IsDeleting || !parent.IsVisible || read == null || exited == null ||
			parent.Children.Any( p => p is DrnWorkspace && !p.IsDeleting ) )
			throw new ArgumentException( "A visible exclusive workspace owner and callbacks are required." );
		var shell = parent.AddChild<DrnWorkspace>();
		shell.owner = parent;
		shell.initial = initial;
		shell.read = read;
		shell.exited = exited;
		shell.returnTarget = returnTarget;
		return shell;
	}

	private bool Live() => !retired && this.IsValid() && !IsDeleting && owner.IsValid() &&
		ReferenceEquals( Parent, owner ) && AncestorsAndSelf.All( p => p.IsValid() && !p.IsDeleting && p.IsVisible ) &&
		Header.IsValid() && !Header.IsDeleting && ReferenceEquals( Header.Parent, this ) &&
		Outlet.IsValid() && !Outlet.IsDeleting && ReferenceEquals( Outlet.Parent, this );

	private Pages Read()
	{
		if ( !Live() ) return null;
		try { return read?.Invoke(); }
		catch { return null; }
	}

	public override void Tick()
	{
		base.Tick();
		if ( retired || updating ) return;
		if ( !Header.IsValid() || !Outlet.IsValid() )
		{
			if ( history != null ) Teardown();
			return;
		}
		var width = Box.Rect.Width * ScaleFromScreen;
		var height = Box.Rect.Height * ScaleFromScreen;
		if ( width > 0 && height > 0 )
			SetClass( "workspace-small", width < 920 || height < 600 );
		var next = Read();
		if ( next == null ) { Teardown(); return; }
		if ( ReferenceEquals( next, catalog ) )
		{
			if ( !Content.IsValid() || Content.IsDeleting || !ReferenceEquals( Content.Parent, Outlet ) ||
				CurrentPage?.Current != true ) Teardown();
			return;
		}
		updating = true;
		try
		{
			catalog = next;
			history ??= new H( Header, initial, () => Read()?.Snapshot, Present );
			if ( !history.Refresh() ) Teardown();
		}
		catch { Teardown(); throw; }
		finally { updating = false; }
	}

	private void Present( H.Change change, H.Location location )
	{
		if ( !Live() || !ReferenceEquals( Read(), catalog ) ) { Teardown(); return; }
		if ( change is H.Change.Close or H.Change.Leave )
		{
			var notify = exited;
			var target = returnTarget;
			var focus = InputFocus.Next ?? InputFocus.Current;
			var mayReturn = focus == null || (focus.IsValid() && focus.AncestorsAndSelf.Contains( this ));
			Teardown();
			notify( change );
			if ( mayReturn && target != null && InputFocus.Next == null &&
				(!InputFocus.Current.IsValid() || InputFocus.Current.IsDeleting || ReferenceEquals( InputFocus.Current, focus )) )
			{
				var destination = target();
				if ( destination.IsValid() && !destination.IsDeleting && destination.IsVisible && InputFocus.Next == null )
					destination.Focus();
			}
			return;
		}

		try
		{
			ClearPage();
			if ( !Live() || !ReferenceEquals( Read(), catalog ) ) { Teardown(); return; }
			var entry = catalog.Find( location.Destination.Id );
			var visit = CurrentPage = new PageVisit( this, location );
			mounting = true;
			Panel child;
			try { child = entry.Mount( Outlet, visit ); }
			finally { mounting = false; }
			Content = child;
			if ( !visit.Current || !child.IsValid() || child.IsDeleting || !ReferenceEquals( child.Parent, Outlet ) ||
				Outlet.Children.Count( p => !p.IsDeleting ) != 1 )
			{
				Teardown();
				return;
			}
		}
		catch { Teardown(); throw; }
	}

	private void ClearPage()
	{
		CurrentPage?.Retire();
		CurrentPage = null;
		Content = null;
		if ( Outlet.IsValid() && !Outlet.IsDeleting ) Outlet.DeleteChildren( true );
	}

	private void Release()
	{
		if ( retired ) return;
		retired = true;
		history?.Dispose();
		history = null;
		read = null;
		exited = null;
		returnTarget = null;
		catalog = null;
		ClearPage();
		owner = null;
	}

	public void Teardown()
	{
		if ( retired ) return;
		Release();
		if ( this.IsValid() && !IsDeleting ) Delete( true );
	}

	public override void OnDeleted()
	{
		Release();
		base.OnDeleted();
	}

	protected override int BuildHash() => DrnTheme.Revision;
#endif
}
