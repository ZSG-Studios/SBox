using System;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// What the host says this player may do in staff admin. <see cref="CanOpen"/> is false for players and while
/// unknown, so nothing staff-only is ever shown to them; the host still checks every action itself.
/// Read again when the host reports a change, on a new connection, and at most every 30 seconds while asked for.
/// When access shrinks, the staff camera and diagnostics overlay close at once.
/// </summary>
public static class DrnStaffAdminAccess
{
	private static DrnStaffAccess current = DrnStaffAccess.None;
	private static Guid request, connection;
	private static RealTimeSince sinceRead = 1000;
	private static bool hooked;

	/// <summary>True when the host granted <c>drn.admin.view</c>. Use it to show the staff desk's "Staff admin" tab.</summary>
	public static bool CanOpen { get { Refresh(); return current.Open; } }

	internal static DrnStaffAccess Current { get { Refresh(); return current; } }

	/// <summary>Bumped on every change, for BuildHash.</summary>
	internal static int Revision { get; private set; }

	internal static bool Has( string capability ) => Current.Has( capability );

	/// <summary>Ask again soon (no-op while a read is waiting or one finished in the last 30 seconds).</summary>
	internal static void Refresh( bool force = false )
	{
		Hook();
		var local = Connection.Local?.Id ?? Guid.Empty;
		if ( local != connection ) { connection = local; Apply( DrnStaffAccess.None ); force = true; }
		if ( local == Guid.Empty && !DrnDevSession.Active ) return;
		if ( request != Guid.Empty || (!force && sinceRead < 30) ) return;
		sinceRead = 0;
		request = DrnStaffAdminLink.Send( DrnStaffOp.Access, r =>
		{
			request = Guid.Empty;
			if ( r.Ok ) Apply( r.Read<DrnStaffAccess>() ?? DrnStaffAccess.None );
		} );
	}

	private static void Apply( DrnStaffAccess next )
	{
		var lost = current.Open && (!next.Open || Array.Exists( current.Capabilities ?? [], c => !next.Has( c ) ));
		var same = current.Open == next.Open && current.Rank == next.Rank && current.Group == next.Group
			&& (current.Capabilities ?? []).AsSpan().SequenceEqual( next.Capabilities ?? [] );
		current = next;
		if ( same ) return;
		Revision++;
#if !SERVER
		if ( !lost ) return;
		if ( !next.Has( DrnStaffCapability.Spectate ) && !next.Has( DrnStaffCapability.FreeCam ) ) DrnStaffCamera.End();
		if ( !next.Has( DrnStaffCapability.Diagnostics ) ) DrnStaffOverlay.Stop();
#endif
	}

	private static void Hook()
	{
		if ( hooked ) return;
		hooked = true;
#if !SERVER
		DrnStaffAdmin.AccessChanged += () => { request = Guid.Empty; Refresh( force: true ); };
#endif
	}
}
