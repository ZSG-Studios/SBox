#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

// Every dropped item from the moment it is dropped until its units are back in a profile, so a restart, a map change or
// a removed pickup never loses them: drn_item_returns/<account>/<0|1>.returns, DRNR1 header, one
// "<drop id> <product> <quantity> <claimant>" line per drop, "-" when there is none. The account is the dropper's (or,
// while a pickup is in hand, also the picker's). The claimant is zero, or the account that is picking the drop up: the
// units are then theirs, not the dropper's.
internal static class DrnItemReturnStore
{
	internal readonly record struct Owed( Guid Drop, string Product, int Quantity, long Claimant = 0 );

	private const string None = "-";
	private static readonly DrnRevisionStore store = new( "drn_item_returns", "DRNR1", ".returns" );

	/// <summary>The account's records; empty when there are none, or when they can't be read (they are left as they are).</summary>
	internal static List<Owed> For( long account ) => TryFor( account, out var owed ) ? owed : new();

	internal static bool TryFor( long account, out List<Owed> owed ) => TryRead( account, out _, out owed );

	internal static bool Add( long account, Owed item ) => Change( account, owed =>
	{
		if ( !owed.Any( x => x.Drop == item.Drop ) ) owed.Add( item );
	} );

	internal static bool Claim( long account, Guid drop, long claimant ) => Change( account, owed =>
	{
		for ( var i = 0; i < owed.Count; i++ )
			if ( owed[i].Drop == drop ) owed[i] = owed[i] with { Claimant = claimant };
	} );

	internal static bool Remove( long account, Guid drop ) => Change( account, owed => owed.RemoveAll( x => x.Drop == drop ) );

	private static bool TryRead( long account, out long revision, out List<Owed> owed )
	{
		owed = new();
		if ( !store.TryRead( account, out revision, out var payload ) ) return false;
		if ( payload is "" or None ) return true;
		foreach ( var line in payload.Split( '\n' ) )
		{
			var fields = line.Split( ' ' );
			if ( fields.Length != 4 || !Guid.TryParseExact( fields[0], "N", out var drop )
				|| !int.TryParse( fields[2], out var quantity ) || quantity <= 0
				|| !long.TryParse( fields[3], out var claimant ) || claimant < 0 ) return false;
			owed.Add( new( drop, fields[1], quantity, claimant ) );
		}
		return true;
	}

	private static bool Change( long account, Action<List<Owed>> change )
	{
		if ( !TryRead( account, out var revision, out var owed ) ) return false;
		change( owed );
		var payload = owed.Count == 0 ? None : string.Join( "\n", owed.Select( x => $"{x.Drop:N} {x.Product} {x.Quantity} {x.Claimant}" ) );
		return store.TryCommit( account, revision, payload, out _ );
	}
}
#endif
