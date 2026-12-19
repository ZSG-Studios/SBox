using System;
using System.Collections.Generic;

namespace DarkRPNext.Client;

/// <summary>
/// Hands the host's report reply text to the staff page that asked for it, before ReportPanel would show it
/// as a separate overlay. A page registers while it is open; each handler returns true when it took the text.
/// </summary>
internal static class DrnStaffReplies
{
	private static readonly List<Func<Guid, string, bool>> handlers = new();

	internal static IDisposable Listen( Func<Guid, string, bool> handler )
	{
		handlers.Add( handler );
		return new Subscription( handler );
	}

	/// <summary>Set by DrnReportLink once it has sent a request: resends what the host answered "busy" to.</summary>
	internal static Func<string, bool> BusyTaker { get; set; }

	/// <summary>True when this reply is the host's "busy" answer and the refused request was sent again.</summary>
	internal static bool TakeBusy( string message ) => BusyTaker?.Invoke( message ) == true;

	/// <summary>True when an open staff page took this reply.</summary>
	internal static bool Take( Guid reportId, string message )
	{
		if ( string.IsNullOrWhiteSpace( message ) ) return false;
		for ( var i = handlers.Count - 1; i >= 0; i-- )
		{
			if ( i < handlers.Count && handlers[i]( reportId, message ) ) return true;
		}
		return false;
	}

	private sealed class Subscription( Func<Guid, string, bool> handler ) : IDisposable
	{
		public void Dispose() => handlers.Remove( handler );
	}
}
