using Sandbox;
using System;
using System.Collections.Generic;

namespace DarkRPNext;

public static partial class RpConfig
{
	/// <summary>Raised on the game thread after every accepted load, reload or map selection, once <see cref="Current"/> is the new snapshot.
	/// Use it to respawn ATMs or re-read other map-bound settings. A throwing handler is logged and does not undo the reload.</summary>
	public static event Action Applied;

	/// <summary>ATMs for the selected map: the map file's "Atms" list, else the built-in list for the map. Empty while no map is selected.</summary>
	public static IReadOnlyList<AtmSite> AtmSites =>
		ActiveMapSettings is { } settings ? AtmDefaults.Resolve( settings, selectedMap ) : Array.Empty<AtmSite>();

	private static void RaiseApplied()
	{
		var handlers = Applied;
		if ( handlers is null ) return;
		foreach ( Action handler in handlers.GetInvocationList() )
		{
			try { handler(); }
			catch ( Exception error ) { Log.Warning( $"A settings reload listener failed: {error.GetType().Name}." ); }
		}
	}
}
