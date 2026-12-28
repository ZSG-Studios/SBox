#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;
using static DarkRPNext.Client.DrnPieceCatalogue;

namespace DarkRPNext.Client;

/// <summary>One parent-owned construction visit. No input listener or placement authority.</summary>
public sealed class DrnPieceBrowser
{
	public enum State { Missing, Empty, Ready, Unavailable, Revoked, Retired }
	// Actor is the parent's exact authenticated session object, never a name or account number.
	public sealed record Source( object Actor, Guid Visit, Snapshot Approval );
	public sealed record Review( object Actor, Guid Visit, Snapshot Approval, BuilderCatalog.Piece Piece );

	private readonly DrnConstruction panel;
	private readonly Panel parent;
	private readonly object actor;
	private readonly Guid visit;
	private readonly Func<Source> read;
	private readonly Action<Review> review;
	private readonly DrnPieceCatalogue catalogue;
	private Snapshot sampled;
	private Projection shown;
	private Func<bool> gate;
	private Action<string> select;
	private Review outstanding;
	private bool reading, sending, received;
	private State state;

	/// <summary>Attach to an already parented, unbound child. Call Refresh before showing it.</summary>
	public DrnPieceBrowser( DrnConstruction panel, object actor, Guid visit, Func<Source> read, Action<Review> review )
	{
		this.panel = panel;
		this.actor = actor;
		this.visit = visit;
		this.read = read;
		this.review = review;
		if ( actor == null || visit == Guid.Empty || read == null || !panel.IsValid() || panel.IsDeleting ||
			!panel.Parent.IsValid() || panel.Visit != Guid.Empty || panel.CanAct != null ||
			panel.Selected != null || panel.Entries != null )
		{
			state = State.Retired;
			return;
		}
		parent = panel.Parent;
		catalogue = new DrnPieceCatalogue( visit, () => sampled, Deliver );
		panel.Visit = visit;
	}

	private bool Bound() => panel.IsValid() && !panel.IsDeleting && parent.IsValid() && !parent.IsDeleting &&
		ReferenceEquals( panel.Parent, parent ) && panel.Visit == visit &&
		ReferenceEquals( panel.Entries, shown?.Entries ) && ReferenceEquals( panel.CanAct, gate ) &&
		ReferenceEquals( panel.Selected, select );

	public State Refresh()
	{
		if ( state == State.Retired ) return state;
		if ( reading || !Bound() ) return Retire();
		reading = true;
		try
		{
			var source = read();
			if ( state == State.Retired || !Bound() || source == null || source.Visit != visit ||
				!ReferenceEquals( actor, source.Actor ) ) return Retire();

			sampled = source.Approval;
			var projection = catalogue.Read();
			if ( !ReferenceEquals( shown, projection ) ) Bind( projection );
			if ( sampled == null ) return state = received ? State.Revoked : State.Missing;
			received = true;
			if ( projection == null ) return state = sampled.Visit == visit && !sampled.ModeAvailable
				? State.Unavailable : State.Revoked;
			if ( projection.Entries.Count > 0 ) return state = State.Ready;
			return state = sampled.Rows.Count == 0 ? State.Empty : State.Revoked;
		}
		catch { return Retire(); }
		finally { reading = false; }
	}

	private void Bind( Projection projection )
	{
		outstanding = null;
		shown = projection;
		gate = null;
		select = null;
		if ( projection != null )
		{
			gate = () => IsShown( projection );
			if ( review != null ) select = id => Choose( projection, id );
		}
		panel.Entries = projection?.Entries;
		panel.CanAct = gate;
		panel.Selected = select;
	}

	private bool IsShown( Projection projection )
	{
		if ( projection == null || !ReferenceEquals( shown, projection ) || reading ) return false;
		var status = Refresh();
		return (status == State.Ready || status == State.Empty) && ReferenceEquals( shown, projection ) &&
			projection.CanAct();
	}

	private void Choose( Projection projection, string id )
	{
		if ( sending || reading || outstanding != null || string.IsNullOrEmpty( id ) ) return;
		sending = true;
		try
		{
			if ( !IsShown( projection ) || !panel.IsVisible || !parent.IsVisible ) return;
			// The projection admits only unique, permitted, explicitly available IDs.
			projection.Selected( id );
		}
		finally { sending = false; }
	}

	private void Deliver( Snapshot approval, BuilderCatalog.Piece piece )
	{
		if ( !sending || piece == null || !ReferenceEquals( BuilderCatalog.Find( piece.Id ), piece ) ||
			!IsShown( shown ) || !ReferenceEquals( sampled, approval ) ||
			!panel.IsVisible || !parent.IsVisible || outstanding != null ) return;
		var ticket = new Review( actor, visit, approval, piece );
		outstanding = ticket;
		try { review( ticket ); }
		finally
		{
			// A synchronous close or replacement must never reinstall an old binding.
			if ( state != State.Retired ) Refresh();
		}
	}

	public bool IsCurrent( Review ticket ) => ticket != null && ReferenceEquals( outstanding, ticket ) &&
		IsShown( shown ) && ReferenceEquals( outstanding, ticket ) && ReferenceEquals( sampled, ticket.Approval ) &&
		ReferenceEquals( BuilderCatalog.Find( ticket.Piece.Id ), ticket.Piece );

	/// <summary>Release only the exact outstanding review when the parent returns to the grid.</summary>
	public void EndReview( Review ticket )
	{
		if ( IsCurrent( ticket ) ) outstanding = null;
	}

	public State Retire()
	{
		if ( state == State.Retired ) return state;
		state = State.Retired;
		if ( Bound() )
		{
			Bind( null );
			panel.Visit = Guid.Empty;
		}
		outstanding = null;
		sampled = null;
		shown = null;
		gate = null;
		select = null;
		return state;
	}
}
#endif
