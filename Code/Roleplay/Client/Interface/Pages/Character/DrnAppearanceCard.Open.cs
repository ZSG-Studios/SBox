using System;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>Opening the Character page's Appearance card from outside the menu, optionally with a tint already
/// picked. Picking only marks the choice: nothing changes until the player presses Apply and the host accepts.</summary>
public partial class DrnAppearanceCard
{
	private int? wantedTint { get; set; }

#if !SERVER
	// The shell mounts the page a few frames after the open call, so a prefill waits a moment.
	private const float PrefillLife = 3f;

	private static int? prefill;
	private static RealTimeSince prefillAge;

	/// <summary>Open the Character page. With a tint, that tint is picked once the permitted list arrives
	/// (if the host permits it). True means the menu began opening from idle.</summary>
	internal static bool TryOpen( int? tint = null )
	{
		if ( tint is { } id && !Appearance.Valid( id ) ) return false;
		prefill = null;
		if ( !DrnMenu.TryOpenPage( "character" ) ) return false;
		prefill = tint;
		prefillAge = 0;
		return true;
	}
#endif

	// Called once on the first tick: take a fresh prefill and forget it.
	private void TakePrefill()
	{
#if !SERVER
		var wanted = prefill;
		prefill = null;
		wantedTint = wanted.HasValue && prefillAge <= PrefillLife ? wanted : null;
#else
		wantedTint = null;
#endif
	}
}
