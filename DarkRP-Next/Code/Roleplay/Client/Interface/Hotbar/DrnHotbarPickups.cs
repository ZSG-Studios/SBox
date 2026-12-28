using System;
using System.Collections.Generic;

namespace DarkRPNext.Client;

/// <summary>
/// Decides which newly carried weapon goes on the hotbar: the first free cell of the active bar. A weapon counts once
/// per session, so one the player takes off the bar stays off, also after a respawn. What is carried when the hotbar
/// is first read, or shortly after, is not a pickup. Pure: the caller sends the assign and the host validates it.
/// </summary>
internal sealed class DrnHotbarPickups
{
	/// <summary>Carried weapons can arrive a moment after the pawn does.</summary>
	internal const double SettleSeconds = 2;

	private readonly HashSet<string> known = new( StringComparer.Ordinal );
	private double settledAt = double.PositiveInfinity;

	internal void Reset()
	{
		known.Clear();
		settledAt = double.PositiveInfinity;
	}

	/// <summary>The next assignment to request, or null. Call <see cref="Sent"/> once the request is on its way.</summary>
	internal (string Key, int Slot)? Next( DrnLayout layout, IEnumerable<string> carried, double now )
	{
		if ( double.IsPositiveInfinity( settledAt ) ) settledAt = now + SettleSeconds;
		foreach ( var key in carried )
		{
			if ( key == "" || known.Contains( key ) ) continue;
			if ( now < settledAt || OnAnyBar( layout, key ) ) { known.Add( key ); continue; }
			for ( var slot = layout.Start; slot < layout.Start + DrnLayout.Width; slot++ )
				if ( layout[slot] == "" ) return (key, slot);
			known.Add( key ); // the active bar is full
		}
		return null;
	}

	internal void Sent( string key ) => known.Add( key );

	private static bool OnAnyBar( DrnLayout layout, string key )
	{
		for ( var slot = 0; slot < DrnLayout.Size; slot++ )
			if ( layout[slot] == key ) return true;
		return false;
	}
}
