using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>The one client copy of the caller's room rentals, shared by the Property page's Rooms tab and the door card.
/// Sends one request at a time, spaced for the host's pace, and keeps the view the last reply carried.</summary>
internal static class DrnTenancyClient
{
	private const double Pace = 0.6, Timeout = 6, ShownFor = 60;

	private sealed record Ask( DrnTenancyAction Action, string Target, long Player, int Amount, long Interval, string Text,
		Action<DrnTenancyResult> Done );

	private static DrnTenancyView view;
	private static GameManager session;
	private static Guid recipient, token;
	private static Ask sent, queued;
	private static double sentAt = -100, readAt = -100;
	private static bool failed;
#if !SERVER
	private static bool subscribed;
#endif

	/// <summary>Goes up whenever the view or the request state changes.</summary>
	internal static int Revision { get; private set; }

	/// <summary>The last view read in the past minute, or null.</summary>
	internal static DrnTenancyView View => Bound && view != null && RealTime.NowDouble - readAt < ShownFor ? view : null;

	/// <summary>The last request got no usable answer.</summary>
	internal static bool Failed => failed;

	/// <summary>A change (not a plain read) is waiting for its answer.</summary>
	internal static bool Busy => (sent != null && sent.Action != DrnTenancyAction.List) || queued != null;

	private static bool Bound => ReferenceEquals( session, GameManager.Current ) && recipient == (Connection.Local?.Id ?? Guid.Empty);

	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void Forget()
	{
		session = null;
		view = null;
		sent = queued = null;
		token = Guid.Empty;
		Revision++;
	}

	private static void Bind()
	{
#if !SERVER
		if ( !subscribed )
		{
			subscribed = true;
			GameManager.TenancyReply += Receive;
		}
#endif
		if ( Bound ) return;
		session = GameManager.Current;
		recipient = Connection.Local?.Id ?? Guid.Empty;
		view = null;
		sent = queued = null;
		token = Guid.Empty;
		sentAt = readAt = -100;
		failed = false;
		Revision++;
	}

	/// <summary>Per frame while something shows rentals: times out a lost request and sends a waiting one.</summary>
	internal static void Tick()
	{
		Bind();
		if ( sent != null && RealTime.NowDouble - sentAt > Timeout ) Finish( DrnTenancyResult.Unavailable, null );
		if ( sent == null && queued != null && RealTime.NowDouble - sentAt >= Pace )
		{
			var next = queued;
			queued = null;
			Send( next );
		}
	}

	/// <summary>Read again unless something was asked in the last <paramref name="maxAge"/> seconds.</summary>
	internal static void Refresh( double maxAge )
	{
		Bind();
		if ( session == null || sent != null || queued != null || RealTime.NowDouble - sentAt < Math.Max( maxAge, Pace ) ) return;
		Send( new( DrnTenancyAction.List, "", 0, 0, 0, "", null ) );
	}

	/// <summary>One change. False when another is still out; <paramref name="done"/> may run before this returns.</summary>
	internal static bool Request( DrnTenancyAction action, string target, long player, int amount, long interval, string text,
		Action<DrnTenancyResult> done )
	{
		Bind();
		if ( session == null || Busy ) return false;
		var ask = new Ask( action, target ?? "", player, amount, interval, text ?? "", done );
		if ( sent != null || RealTime.NowDouble - sentAt < Pace ) queued = ask;
		else Send( ask );
		Revision++;
		return true;
	}

	private static void Send( Ask ask )
	{
		sent = ask;
		token = Guid.NewGuid();
		sentAt = RealTime.NowDouble;
#if !SERVER
		// The editor dev session has no host checks to answer: it runs the rules in memory.
		if ( session.TryDevTenancy( token, ask.Action, ask.Target, ask.Player, ask.Amount, ask.Interval, ask.Text ) ) return;
#endif
		GameManager.RequestTenancy( token, ask.Action, ask.Target, ask.Player, ask.Amount, ask.Interval, ask.Text );
	}

	private static void Receive( Guid request, DrnTenancyResult result, DrnTenancyView next )
	{
		if ( !Bound || request == Guid.Empty || request != token ) return;
		Finish( result, next );
	}

	private static void Finish( DrnTenancyResult result, DrnTenancyView next )
	{
		var done = sent?.Done;
		sent = null;
		token = Guid.Empty;
		failed = next == null;
		if ( next != null )
		{
			view = next;
			readAt = RealTime.NowDouble;
		}
		Revision++;
		done?.Invoke( result );
	}

	internal static long Me => (long)(Connection.Local?.SteamId.Value ?? 0);

	/// <summary>Everyone else online, for offers and rights.</summary>
	internal static List<(long Id, string Name)> Players()
	{
		var players = Connection.All.Where( c => c is { IsActive: true } && c != Connection.Local && (long)c.SteamId.Value != 0 )
			.Select( c => ((long)c.SteamId.Value, c.DisplayName) ).ToList();
#if !SERVER
		if ( GameManager.Current is { } manager ) players.AddRange( manager.TenancyDevPlayers() );
#endif
		return players.OrderBy( p => p.Item2, StringComparer.OrdinalIgnoreCase ).ToList();
	}

	internal static string Every( long seconds ) => seconds switch
	{
		3600 => "every hour",
		86400 => "every day",
		> 0 when seconds % 86400 == 0 => $"every {seconds / 86400} days",
		> 0 when seconds % 3600 == 0 => $"every {seconds / 3600} hours",
		_ => $"every {DrnFormat.Duration( seconds )}",
	};

	internal static string Terms( int rent, long interval ) => rent <= 0 ? "Free" : $"{DrnFormat.Money( rent )} {Every( interval )}";

	/// <summary>What a lease costs now: overdue, ending, or when the next payment falls.</summary>
	internal static string Due( DrnTenancyRoom room )
	{
		var left = Math.Max( 0, room.PaidUntil - DateTimeOffset.UtcNow.ToUnixTimeSeconds() );
		if ( room.Overdue ) return room.Ending ? "overdue, ending" : "overdue";
		if ( room.Ending ) return left > 0 ? $"ends in {DrnFormat.Duration( left )}" : "ending";
		if ( room.Rent <= 0 ) return "nothing due";
		return left > 0 ? $"due in {DrnFormat.Duration( left )}" : "due now";
	}
}
