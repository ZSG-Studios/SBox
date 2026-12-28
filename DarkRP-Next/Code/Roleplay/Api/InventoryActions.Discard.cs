#if !SERVER
using System;
using System.Collections.Generic;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class InventoryActions
{
	/// <summary>Observe one reviewed discard without submitting or retrying it. Bind before the
	/// explicit request. Capture the exact menu visit and draft in isCurrentVisit and dispose on exit.
	/// Use a fresh request ID for each new operation. Keep the same observer for an explicit retry.
	/// Pending may repeat a confirmed partial count. Final receives removed units and remaining
	/// holdings. Neither signal can report less than this observer has already seen.
	/// Only one observer per request can be active in a scene. A reply is not guaranteed.</summary>
	public static bool TryObserveReviewedDiscard( Guid request, string productId, int quantity,
		Func<bool> isCurrentVisit, Action<int> pending, Action<int, int> final, out IDisposable subscription )
	{
		subscription = null;
		if ( request == Guid.Empty || !AddonMetadata.ValidId( productId ) || quantity is < 1 or > 8
			|| isCurrentVisit is null || pending is null || final is null || !Networking.IsActive
			|| Game.IsOnMenu || Connection.Local is not { } local ) return false;
		var audience = new CityOverlay.Audience( GameManager.Current, local, local.Id );
		if ( !audience.IsCurrent ) return false;

		var receipts = Game.ActiveScene.GetSystem<DiscardReceipts>();
		return receipts != null && receipts.TryBind( request, productId, quantity, audience,
			isCurrentVisit, pending, final, out subscription );
	}
}

// The engine disposes scene systems even when a request never receives a final result.
internal sealed class DiscardReceipts : GameObjectSystem
{
	private readonly Dictionary<Guid, Receipt> active = new();
	private bool disposed;
	internal event Action Retiring;
	internal bool IsCurrentScene => !disposed && ReferenceEquals( Scene, Game.ActiveScene );

	public DiscardReceipts( Scene scene ) : base( scene ) { }

	internal bool TryBind( Guid request, string productId, int quantity, CityOverlay.Audience audience,
		Func<bool> visit, Action<int> pending, Action<int, int> final, out IDisposable subscription )
	{
		subscription = null;
		if ( disposed || active.ContainsKey( request ) ) return false;
		var receipt = new Receipt( this, request, productId, quantity, audience, visit, pending, final );
		if ( !receipt.Current() || !active.TryAdd( request, receipt ) ) return false;
		subscription = receipt;
		GameManager.InventoryDiscardPending += receipt.Progress;
		GameManager.InventoryDiscardResult += receipt.Complete;
		return true;
	}

	public override void Dispose()
	{
		disposed = true;
		Retiring?.Invoke();
		Retiring = null;
		foreach ( var receipt in active.Values ) receipt.Dispose();
		active.Clear();
		base.Dispose();
	}

	private sealed class Receipt( DiscardReceipts owner, Guid request, string productId, int quantity,
		CityOverlay.Audience audience, Func<bool> visit, Action<int> pending, Action<int, int> final ) : IDisposable
	{
		private int confirmed;

		private bool Bound => visit != null && owner.IsCurrentScene && Networking.IsActive && !Game.IsOnMenu
			&& audience.IsBound;

		internal bool Current()
		{
			// A visit predicate can close the panel or replace the scene synchronously.
			try { return Bound && visit() && Bound; }
			catch ( Exception ) { return false; }
		}

		private bool Matches( Guid token, string id, int removed )
		{
			if ( !Bound ) { Dispose(); return false; }
			if ( token != request || id != productId || removed < 0 || removed > quantity ) return false;
			// The visit check can re-enter and advance the confirmed count.
			if ( Current() ) return removed >= confirmed;
			Dispose();
			return false;
		}

		internal void Progress( Guid token, string id, int removed )
		{
			if ( removed <= 0 || removed >= quantity || !Matches( token, id, removed ) ) return;
			confirmed = removed;
			try { pending( removed ); }
			catch ( Exception ) { Dispose(); }
		}

		internal void Complete( Guid token, string id, int removed, int remaining )
		{
			if ( !Matches( token, id, removed ) || remaining < 0 ) return;
			var deliver = final;
			Dispose();
			try { deliver( removed, remaining ); }
			catch ( Exception ) { } // Keep the native inventory listener independent.
		}

		public void Dispose()
		{
			if ( visit is null ) return;
			visit = null;
			pending = null;
			final = null;
			GameManager.InventoryDiscardPending -= Progress;
			GameManager.InventoryDiscardResult -= Complete;
			if ( !owner.disposed ) owner.active.Remove( request );
			audience = null;
			owner = null;
		}
	}
}
#endif
