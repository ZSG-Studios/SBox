using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Client read model of the public wanted list (R-47), for the Scoreboard, nameplates and the HUD. Filled from every
/// government status the host sends (pushed to everyone when a warrant changes; call
/// <c>GameManager.RequestGovernmentStatus</c> once on open to fill it after joining). Display only: the host decides
/// who is wanted. Empty on the host and outside a game.
/// </summary>
public static class DrnWanted
{
	private static IReadOnlyList<DrnWarrantRow> rows = Array.Empty<DrnWarrantRow>();

	/// <summary>Goes up by one each time the list changes; compare it to know when to rebuild.</summary>
	public static int Revision { get; private set; }

	/// <summary>Every active warrant, soonest expiry first.</summary>
	public static IReadOnlyList<DrnWarrantRow> All => rows;

	/// <summary>The warrant on <paramref name="account"/> (SteamID64), if it has not expired.</summary>
	public static DrnWarrantRow? Find( long account )
	{
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		foreach ( var row in rows )
			if ( row.Account == account && row.ExpiresUnix > now ) return row;
		return null;
	}

	public static bool IsWanted( long account ) => Find( account ) is not null;

	/// <summary>Same, for a connection id (as the Scoreboard keys its rows).</summary>
	public static bool IsWanted( Guid connection ) => Connection.Find( connection ) is { } c && IsWanted( c.SteamId.Value );

	/// <summary>Seconds left on <paramref name="account"/>'s warrant, 0 when not wanted.</summary>
	public static int SecondsLeft( long account ) =>
		Find( account ) is { } w ? (int)Math.Max( 0, w.ExpiresUnix - DateTimeOffset.UtcNow.ToUnixTimeSeconds() ) : 0;

	internal static void Update( IReadOnlyList<DrnWarrantRow> next )
	{
		next ??= Array.Empty<DrnWarrantRow>();
		if ( next.SequenceEqual( rows ) ) return;
		rows = next.ToArray();
		Revision++;
	}
}
