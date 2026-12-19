using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Client side of the staff admin link. Each request gets its own id; a reply is accepted only for a request that
/// is still waiting (a stale or duplicated reply is dropped), and a request with no answer in 6 seconds fails with
/// "No reply from the server." In the editor dev session (<see cref="DrnDevSession.Active"/>) the stand-in
/// <c>DrnStaffAdminDev</c> answers instead; it is never used anywhere else.
/// </summary>
internal static class DrnStaffAdminLink
{
	internal readonly record struct Result( bool Ok, string Message, string Json )
	{
		public T Read<T>() where T : class
		{
			if ( string.IsNullOrEmpty( Json ) ) return null;
			try { return JsonSerializer.Deserialize<T>( Json ); }
			catch ( Exception ) { return null; }
		}
	}

	private sealed record Pending( Action<Result> Done, RealTimeUntil Deadline );

	private static readonly Dictionary<Guid, Pending> pending = new();
	private static bool hooked;

	/// <summary>Ask the host. <paramref name="done"/> runs once: with the reply, or a failure on timeout.</summary>
	internal static Guid Send( string op, Action<Result> done, string first = "", string second = "", int value = 0 )
	{
#if SERVER
		done?.Invoke( new Result( false, "Not connected to a server.", "" ) );
		return Guid.Empty;
#else
		Hook();
		var id = Guid.NewGuid();
		pending[id] = new Pending( done, 6f );
		if ( DrnDevSession.Active )
		{
			// rp_dev_staff_state: "hold" never answers (loading, then the timeout error), "fail" refuses everything but access.
			if ( DrnStaffAdminDev.State == "hold" && op != DrnStaffOp.Access ) return id;
			var r = DrnStaffAdminDev.State == "fail" && op != DrnStaffOp.Access
				? new DrnStaffAdminDev.Answer( false, "Sample failure: the server refused this request.", "" )
				: DrnStaffAdminDev.Handle( op, first ?? "", second ?? "", value );
			DrnStaffAdmin.DevReply( id, r.Ok, r.Message, r.Json );
			return id;
		}
		if ( !DrnStaffAdmin.Send( id, op, first, second, value ) )
		{
			pending.Remove( id );
			done?.Invoke( new Result( false, "Not connected to a server.", "" ) );
			return Guid.Empty;
		}
		return id;
#endif
	}

	/// <summary>Forget a request (its page closed or moved on): a late reply is then ignored.</summary>
	internal static void Cancel( Guid id ) => pending.Remove( id );

	/// <summary>Fail requests past their deadline. Call from a Tick.</summary>
	internal static void Pump()
	{
		if ( pending.Count == 0 ) return;
		List<Guid> expired = null;
		foreach ( var (id, p) in pending )
			if ( p.Deadline <= 0 ) (expired ??= new()).Add( id );
		if ( expired is null ) return;
		foreach ( var id in expired )
		{
			var p = pending[id];
			pending.Remove( id );
			p.Done?.Invoke( new Result( false, "No reply from the server.", "" ) );
		}
	}

	private static void Hook()
	{
		if ( hooked ) return;
		hooked = true;
#if !SERVER
		DrnStaffCamera.Hook();
		DrnStaffOverlay.Hook();
		DrnStaffAdmin.Replied += ( id, ok, message, json ) =>
		{
			if ( !pending.Remove( id, out var p ) ) return;
			p.Done?.Invoke( new Result( ok, message, json ) );
		};
#endif
	}
}
