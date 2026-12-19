#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;
using Nav = DarkRPNext.Client.DrnWorkspaceNav;

namespace DarkRPNext.Client;

/// <summary>One in-memory browsing session. Only the parent publishes authorized routes.</summary>
public sealed class DrnWorkspaceHistory : IDisposable
{
	public sealed record Route( Nav.Area Area, Guid Id, string Title, Guid? Parent = null );
	public sealed record Browsing( int Page = 1, string Query = "", string Filter = "",
		Guid? Selection = null, Guid? Anchor = null );
	public sealed record Location( Route Destination, Browsing State );
	public enum Change { Open, Back, Refresh, Leave, Close }

	public sealed class Snapshot
	{
		public object Scope { get; }
		public long Revision { get; }
		public IReadOnlyList<Route> Routes { get; }
		public Nav.Labels Words { get; }
		public bool AllowLeave { get; }
		public bool AllowClose { get; }
		internal readonly Func<Route, Guid, bool> Contains;

		public Snapshot( object scope, long revision, IEnumerable<Route> routes, Nav.Labels words,
			Func<Route, Guid, bool> contains, bool allowLeave, bool allowClose )
		{
			Scope = scope ?? throw new ArgumentNullException( nameof( scope ) );
			Revision = revision > 0 ? revision : throw new ArgumentOutOfRangeException( nameof( revision ) );
			Words = words ?? throw new ArgumentNullException( nameof( words ) );
			Contains = contains ?? throw new ArgumentNullException( nameof( contains ) );
			AllowLeave = allowLeave;
			AllowClose = allowClose;
			var copy = routes?.ToArray() ?? throw new ArgumentNullException( nameof( routes ) );
			if ( copy.Length == 0 || copy.Any( r => r == null || r.Id == Guid.Empty ||
				r.Area is not (Nav.Area.City or Nav.Area.Build) || string.IsNullOrWhiteSpace( r.Title ) ) ||
				copy.Select( r => r.Id ).Distinct().Count() != copy.Length ||
				copy.GroupBy( r => r.Area ).Any( g => g.Count( r => r.Parent == null ) != 1 ) )
				throw new ArgumentException( nameof( routes ) );

			var index = copy.ToDictionary( r => r.Id );
			foreach ( var route in copy )
			{
				var node = route;
				var remaining = copy.Length;
				while ( node.Parent is Guid parent )
					if ( --remaining == 0 || !index.TryGetValue( parent, out node ) || node.Area != route.Area )
						throw new ArgumentException( nameof( routes ) );
			}
			Routes = Array.AsReadOnly( copy );
		}

		internal Route Find( Guid id ) => Routes.FirstOrDefault( r => r.Id == id );
		internal Route Root( Nav.Area area ) => Routes.FirstOrDefault( r => r.Area == area && r.Parent == null );
		internal Browsing Trim( Route route, Browsing value )
		{
			Guid? Live( Guid? key ) => key is Guid id && id != Guid.Empty && Contains( route, id ) ? id : null;
			return value with { Selection = Live( value.Selection ), Anchor = Live( value.Anchor ) };
		}
	}

	private readonly Nav header;
	private readonly Panel owner;
	private Func<Snapshot> read;
	private Action<Change, Location> changed;
	private readonly Dictionary<Nav.Area, Location> locations = new();
	private Snapshot shown;
	private Nav.Visit nonce;
	private Nav.Area area;
	private bool busy, closed;

	public DrnWorkspaceHistory( Nav header, Nav.Area initial, Func<Snapshot> read, Action<Change, Location> changed )
	{
		if ( !header.IsValid() || header.IsDeleting || !header.Parent.IsValid() || header.Model != null )
			throw new ArgumentException( nameof( header ) );
		this.header = header;
		owner = header.Parent;
		area = initial;
		this.read = read ?? throw new ArgumentNullException( nameof( read ) );
		this.changed = changed ?? throw new ArgumentNullException( nameof( changed ) );
	}

	private Snapshot Authorized()
	{
		if ( closed ) return null;
		if ( header.IsValid() && !header.IsDeleting && owner.IsValid() && !owner.IsDeleting &&
			header.AncestorsAndSelf.All( p => p.IsValid() && !p.IsDeleting && p.IsVisible ) &&
			ReferenceEquals( header.Parent, owner ) &&
			ReferenceEquals( header.Model, nonce ) )
		{
			Snapshot next;
			try { next = read(); }
			catch { Dispose(); throw; }
			if ( !closed && next != null && (shown == null || ReferenceEquals( next, shown ) ||
				(ReferenceEquals( next.Scope, shown.Scope ) && next.Revision > shown.Revision)) ) return next;
		}
		Dispose();
		return null;
	}

	// Refresh after the parent publishes a changed catalog. Never select a neighbor by title or index.
	public bool Refresh()
	{
		if ( busy || closed ) return false;
		busy = true;
		try
		{
			var next = Authorized();
			if ( next == null ) return false;
			if ( ReferenceEquals( next, shown ) && nonce != null && !nonce.Retired ) return true;
			foreach ( var kind in new[] { Nav.Area.City, Nav.Area.Build } )
			{
				var root = next.Root( kind );
				if ( root == null ) { locations.Remove( kind ); continue; }
				locations.TryGetValue( kind, out var prior );
				var node = prior?.Destination;
				Route found = null;
				while ( node != null )
				{
					var candidate = next.Find( node.Id );
					if ( candidate != null && candidate.Area == kind ) { found = candidate; break; }
					node = node.Parent is Guid parent ? shown.Find( parent ) : null;
				}
				locations[kind] = found != null && prior?.Destination.Id == found.Id
					? new Location( found, next.Trim( found, prior.State ) )
					: new Location( found ?? root, new Browsing() );
			}
			if ( !locations.ContainsKey( area ) ) area = next.Routes[0].Area;
			shown = next;
			Bind( Change.Refresh );
			return !closed;
		}
		catch { Dispose(); throw; }
		finally { busy = false; }
	}

	private void Bind( Change reason )
	{
		var location = locations[area];
		var rows = shown.Routes.Select( r => new Nav.Row( r.Area, r.Id.ToString( "N" ), r.Title,
			locations[r.Area].Destination.Id == r.Id ) );
		nonce = new Nav.Visit( owner, area, rows, shown.Words,
			location.Destination.Parent.HasValue || shown.AllowLeave, shown.AllowClose, Owns, Receive );
		header.Model = nonce;
		changed( reason, location );
	}

	private bool Owns( Nav.Visit visit ) => !closed && visit != null && ReferenceEquals( visit, nonce ) &&
		ReferenceEquals( visit.Owner, owner ) && Authorized() is { } live && ReferenceEquals( live, shown );

	public bool Remember( Nav.Visit visit, Browsing state )
	{
		if ( busy || state == null || state.Page < 1 || state.Query == null || state.Filter == null ||
			!Owns( visit ) || visit.Retired ) return false;
		busy = true;
		try
		{
			var route = locations[area].Destination;
			locations[area] = new Location( route, shown.Trim( route, state ) );
			return true;
		}
		catch { Dispose(); throw; }
		finally { busy = false; }
	}

	// A parent destination control must capture the current visit AND its exact displayed row.
	public bool Open( Nav.Visit visit, Nav.Row row ) =>
		Move( visit, new Nav.Request( Nav.Intent.Open, row ), false );

	private void Receive( Nav.Visit visit, Nav.Request request ) => Move( visit, request, true );

	private bool Move( Nav.Visit visit, Nav.Request request, bool fromHeader )
	{
		// Nav.Send retires its visit immediately before Notify. A direct open must still be live.
		if ( busy || closed || request == null || !Owns( visit ) || visit.Retired != fromHeader ) return false;
		busy = true;
		try
		{
			var here = locations[area].Destination;
			Route target;
			Change reason;
			if ( request.Operation == Nav.Intent.Open )
			{
				var row = request.Target;
				if ( row == null || !visit.Rows.Any( r => ReferenceEquals( row, r ) ) ) return false;
				target = shown.Routes.FirstOrDefault( r => r.Area == row.Area && r.Id.ToString( "N" ) == row.Id );
				if ( target == null || target.Area != row.Area || target.Id == here.Id ||
					(fromHeader && target.Area != area && !row.Selected) ) return false;
				reason = Change.Open;
			}
			else if ( request.Target != null ) return false;
			else if ( request.Operation == Nav.Intent.Back && visit.AllowBack && here.Parent is Guid parent )
			{
				target = shown.Find( parent );
				if ( target == null || target.Area != area ) return false;
				reason = Change.Back;
			}
			else
			{
				var close = request.Operation == Nav.Intent.Close && visit.AllowClose;
				if ( !close && !(request.Operation == Nav.Intent.Back && visit.AllowBack && shown.AllowLeave) ) return false;
				var notify = changed;
				Dispose();
				notify( close ? Change.Close : Change.Leave, null );
				return true;
			}
			area = target.Area;
			if ( locations[area].Destination.Id != target.Id )
				locations[area] = new Location( target, new Browsing() );
			Bind( reason );
			return true;
		}
		catch { Dispose(); throw; }
		finally { busy = false; }
	}

	public void Dispose()
	{
		if ( closed ) return;
		closed = true;
		locations.Clear();
		read = null;
		changed = null;
		shown = null;
		if ( header.IsValid() && !header.IsDeleting && ReferenceEquals( header.Model, nonce ) ) header.Model = null;
		nonce = null;
	}
}
#endif
