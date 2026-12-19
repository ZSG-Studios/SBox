using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>Single-threaded session roster. The caller owns session IDs and policy loading.</summary>
internal sealed class NeedsRoster
{
	private readonly Dictionary<Guid, NeedsController> players = new();
	internal NeedsPolicy Policy { get; private set; } = NeedsPolicy.Defaults;

	internal int Count => players.Count;

	internal bool TryJoin( Guid session, out NeedsController controller )
	{
		controller = null;
		if ( session == Guid.Empty || players.ContainsKey( session ) ) return false;

		controller = new NeedsController();
		controller.ApplyPolicy( Policy );
		players.Add( session, controller );
		return true;
	}

	internal bool TryGet( Guid session, out NeedsController controller ) =>
		players.TryGetValue( session, out controller );

	internal bool IsCurrent( Guid session, NeedsController expected ) =>
		players.TryGetValue( session, out var current ) && ReferenceEquals( current, expected );

	internal bool Advance( Guid session, NeedsController expected, double now, bool active ) =>
		IsCurrent( session, expected ) && expected.Advance( now, active );

	/// <summary>Return the available fullness gain without consuming or restoring anything.</summary>
	internal int Preview( Guid session, NeedsController expected, int points ) =>
		IsCurrent( session, expected ) ? expected.PreviewRestore( points ) : 0;

	// A delayed leave must not remove a new player using the same ID.
	internal bool Leave( Guid session, NeedsController expected )
	{
		if ( !IsCurrent( session, expected ) ) return false;

		players.Remove( session );
		expected.ApplyPolicy( NeedsPolicy.Retired );
		return true;
	}

	/// <summary>Retire all sessions. Future joins still use the last applied policy.</summary>
	internal void Clear()
	{
		foreach ( var controller in players.Values )
			controller.ApplyPolicy( NeedsPolicy.Retired );
		players.Clear();
	}

	internal bool ApplyPolicy( NeedsPolicy snapshot )
	{
		if ( snapshot is null ) return false;
		Policy = snapshot;
		foreach ( var controller in players.Values )
			controller.ApplyPolicy( snapshot );
		return true;
	}
}
