using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Inventory page side of dropping items into the world: one place that sends
/// GameManager.RequestItemDrop, waits for ItemDropResult, turns the refusal code into a short English line and
/// re-reads the inventory. The host decides everything (ownership, amount, room, pace, despawn); this only asks.
/// </summary>
internal static class DrnItemDrops
{
	/// <summary>Whether a row may offer Drop: the same rule the host applies (Discard action, no lock, unequipped units).</summary>
	internal static bool Droppable( DrnInventoryRow row ) =>
		row != null && (row.Actions & DrnItemActions.Discard) != 0
		&& (row.Flags & (DrnItemFlags.Protected | DrnItemFlags.ServerProtected)) == 0
		&& row.Quantity > row.Equipped;

	/// <summary>Most units one request may take from this row.</summary>
	internal static int Most( DrnInventoryRow row ) =>
		row == null ? 0 : Math.Clamp( row.Quantity - row.Equipped, 0, GameManager.ItemDropMaxQuantity );

	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void ForgetScene() => waiting.Clear();

	private static readonly Dictionary<Guid, (string Product, Action<bool> Done, double Deadline)> waiting = new();


	/// <summary>Ask to drop. The player is told the outcome; <paramref name="done"/> gets whether it dropped, once: the
	/// host's answer, or a timeout.</summary>
	internal static bool Send( DrnInventoryRow row, int quantity, Action<bool> done )
	{
		if ( !Droppable( row ) ) return Unavailable();
		quantity = Math.Clamp( quantity, 1, Math.Max( 1, Most( row ) ) );
		Subscribe();
		Expire();
		var request = Guid.NewGuid();
		// Record before sending: a local host answers inside the call.
		waiting[request] = (row.Id, done, RealTime.NowDouble + 8);
		if ( GameManager.RequestItemDrop( request, row.Id, quantity ) ) return true;
		waiting.Remove( request );
		return Unavailable();
	}

	private static bool Unavailable()
	{
		Tell( DrnNotifyKind.Warning, "Dropping is unavailable right now." );
		return false;
	}

	private static void Tell( DrnNotifyKind kind, string line ) => DrnNotify.Show( kind, line, key: "inventory-drop" );

	/// <summary>Call every frame from a page that sent a drop: answers a lost request with a timeout line.</summary>
	internal static void Expire()
	{
		if ( waiting.Count == 0 ) return;
		List<Guid> late = null;
		foreach ( var (request, entry) in waiting )
			if ( RealTime.NowDouble > entry.Deadline ) (late ??= new()).Add( request );
		if ( late == null ) return;
		foreach ( var request in late )
		{
			var entry = waiting[request];
			waiting.Remove( request );
			Tell( DrnNotifyKind.Error, "No answer from the server. Try again." );
			entry.Done?.Invoke( false );
		}
	}

	internal static string Reason( DrnItemDropRefusal code ) => code switch
	{
		DrnItemDropRefusal.Disabled => "Dropping items is off on this server.",
		DrnItemDropRefusal.NotOwned => "You don't have that many to drop.",
		DrnItemDropRefusal.NotDroppable => "This item can't be dropped.",
		DrnItemDropRefusal.Busy => "Too fast. Wait a moment.",
		DrnItemDropRefusal.TooMany => "Too many of your items are on the ground.",
		DrnItemDropRefusal.NoRoom => "There's no room in front of you.",
		DrnItemDropRefusal.Gone => "That item is gone.",
		DrnItemDropRefusal.InventoryFull => "Your inventory is full.",
		_ => "Dropping is unavailable right now.",
	};

#if !SERVER
	private static bool subscribed;

	private static void Subscribe()
	{
		if ( subscribed ) return;
		subscribed = true;
		GameManager.ItemDropResult += Answered;
	}

	private static void Answered( Guid request, DrnItemDropRefusal code, string product, int dropped )
	{
		if ( !waiting.TryGetValue( request, out var entry ) || entry.Product != product ) return;
		waiting.Remove( request );
		var ok = code == DrnItemDropRefusal.None && dropped > 0;
		Tell( ok ? DrnNotifyKind.Success : DrnNotifyKind.Warning, ok ? $"Dropped {dropped} in front of you." : Reason( code ) );
		entry.Done?.Invoke( ok );
		DrnInventoryBrowser.Reload();
	}
#else
	private static void Subscribe() { }
#endif
}
