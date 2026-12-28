using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext;

internal sealed partial class NoticeboardPreviewSystem
{
	// Local to the current preview. Never migrate or sync a pending HUD request.
	private sealed record Audience( GameManager Manager, Connection Local, Connection Host, Guid Id );
	private Audience audience;

	partial void CheckSession( ref bool ready )
	{
		var current = GameManager.Current;
		var connection = Connection.Local;
		ready = current != null && current.Scene == Scene && !Scene.IsDestroyed
			&& connection != null && connection.Id != Guid.Empty && ReferenceEquals( Connection.Find( connection.Id ), connection )
			&& Connection.All.Contains( connection );

		// A later submission can start a fresh selection, even within this update.
		if ( ready && audience is { } previous && ReferenceEquals( previous.Manager, current )
			&& ReferenceEquals( previous.Local, connection ) && ReferenceEquals( previous.Host, Connection.Host )
			&& previous.Id == connection.Id ) return;
		submissions.Clear();
		selected = null;
		audience = ready ? new Audience( current, connection, Connection.Host, connection.Id ) : null;
	}

	partial void ReleaseSession() => audience = null;
}
