using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// One way out for every report and staff-desk request the Reports pages send.
/// <para>On a server the host answers at most one report request per player every 0.25 s and silently drops the
/// rest (GameManager.Reports.Server BeginReportRequest), so pages that asked for counts, room, access and a list in
/// one frame never heard back. Requests here leave one at a time, <see cref="Gap"/> apart.</para>
/// <para>In the editor dev session (DrnDevSession.Active) nobody answers report requests, so each request is answered
/// by the in-memory DrnReportsDev store instead, after a short pause. That part is never compiled with SERVER.</para>
/// A page queues with its own panel as owner; a request whose owner is gone by its turn is skipped, and a newer
/// request with the same owner and key replaces an older one still waiting.
/// </summary>
internal static class DrnReportLink
{
	/// <summary>Seconds between two requests: above the host's 0.25 s pace with room for network jitter.</summary>
	internal const double Gap = 0.4;

#if !SERVER
	/// <summary>Reply pause in the editor stand-in, so loading states still show briefly.</summary>
	internal const double StandInPause = 0.2;

	private sealed record Item( Panel Owner, string Key, Action Live, Action<DrnReportsDev> StandIn );

	private static readonly List<Item> queue = new();
	private static double next;

	/// <summary>True while the editor dev session answers report requests itself.</summary>
	internal static bool Dev => DrnDevSession.Active;

	/// <summary>Queue a request. <paramref name="live"/> runs on a real server, <paramref name="standIn"/> in the editor dev session.</summary>
	internal static void Send( Panel owner, string key, Action live, Action<DrnReportsDev> standIn )
	{
		if ( owner is null || live is null || standIn is null ) return;
		if ( key != null ) queue.RemoveAll( i => ReferenceEquals( i.Owner, owner ) && i.Key == key );
		queue.Add( new Item( owner, key, live, standIn ) );
		retries = 0;
		DrnStaffReplies.BusyTaker ??= TakeBusy;
		Pump();
	}

	/// <summary>Drop everything this owner still has waiting (page closed or reloaded).</summary>
	internal static void Forget( Panel owner ) => queue.RemoveAll( i => ReferenceEquals( i.Owner, owner ) );

	/// <summary>Send the next waiting request when its turn has come. Pages call this every tick.</summary>
	internal static void Pump()
	{
		var now = RealTime.NowDouble;
		while ( queue.Count > 0 && now >= next )
		{
			var item = queue[0];
			queue.RemoveAt( 0 );
			if ( !item.Owner.IsValid() || item.Owner.IsDeleting ) continue;
			var local = Dev;
			next = now + (local ? StandInPause : Gap);
			// Own progress handles busy replies by request GUID. An untagged reply cannot replay it.
			if ( !local ) { last = item.Key == "own-progress" ? null : item; lastSent = now; }
			try
			{
				if ( local ) item.StandIn( DrnReportsDev.Store );
				else item.Live();
			}
			catch ( Exception e )
			{
				Log.Warning( $"Report request '{item.Key}' failed: {e.Message}" );
			}
		}
	}

	/// <summary>The host's reply to a request it paced out (GameManager.ReportBusyReply; kept equal by text).</summary>
	internal const string BusyReply = "Busy. Wait a moment and send again.";

	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void ForgetScene() => last = null;

	private static Item last;
	private static double lastSent;
	private static int retries;

	/// <summary>
	/// True when this reply is the host's "busy" answer and the request it refused was sent again (at the front of the
	/// queue, after one gap; at most three times in a row). A report draft is never resent on its own: the form shows the
	/// reply and the player sends again.
	/// </summary>
	internal static bool TakeBusy( string message )
	{
		if ( message?.Trim() != BusyReply || last is not { } item || item.Key == "draft" ) return false;
		if ( RealTime.NowDouble - lastSent > 3 || !item.Owner.IsValid() || item.Owner.IsDeleting ) return false;
		if ( ++retries > 3 ) { retries = 0; return false; }
		last = null;
		queue.RemoveAll( i => ReferenceEquals( i.Owner, item.Owner ) && i.Key == item.Key );
		queue.Insert( 0, item );
		next = Math.Max( next, RealTime.NowDouble + Gap );
		return true;
	}

	/// <summary>Hand reply text to whichever open page asked for it, the way the host's reply would arrive.</summary>
	internal static void Deliver( Guid reportId, string message )
	{
		if ( string.IsNullOrWhiteSpace( message ) ) return;
		if ( reportId == Guid.Empty && DrnReportsPage.TakeReply( message ) ) return;
		DrnStaffReplies.Take( reportId, message );
	}
#else
	internal static void Forget( Panel owner ) { }
	internal static void Pump() { }
#endif
}
