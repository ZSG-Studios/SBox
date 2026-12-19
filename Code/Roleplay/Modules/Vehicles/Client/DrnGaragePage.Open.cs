using System;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>Opening the Garage page of the M menu from outside it, optionally on a tab with a
/// vehicle picked or a search filled in. Opening only shows the page: the host still answers
/// every garage request and decides access.</summary>
public partial class DrnGaragePage
{
	private string wantedId;

#if !SERVER
	// The shell mounts the page a few frames after the open call, so a prefill waits a moment.
	private const float PrefillLife = 3f;

	private sealed record Prefill( string Tab, string VehicleId, string Query );

	private static Prefill prefill;
	private static RealTimeSince prefillAge;

	/// <summary>Open the Garage page. True means the menu began opening from idle.</summary>
	internal static bool TryOpen() => Open( null );

	[ConCmd( "rp_garage", Help = "Open the Garage page of the menu." )]
	private static void OpenFromConsole() => TryOpen();

	/// <summary>Open on Find with this owned vehicle picked once the fleet list arrives.</summary>
	internal static bool TryOpenVehicle( string vehicleId ) =>
		!string.IsNullOrEmpty( vehicleId ) && Open( new Prefill( Find, vehicleId, "" ) );

	/// <summary>Open on Find with the model's readable name in the search.</summary>
	internal static bool TryOpenModel( string modelId ) =>
		!string.IsNullOrEmpty( modelId ) && Open( new Prefill( Find, null, GarageVehicleArt.NameOf( modelId ) ) );

	/// <summary>Open on Borrowed passes, where the player can return what they were lent.</summary>
	internal static bool TryOpenBorrowed() => Open( new Prefill( Borrowed, null, "" ) );

	private static bool Open( Prefill wanted )
	{
		prefill = null;
		if ( !DrnMenu.TryOpenPage( "garage" ) ) return false;
		prefill = wanted;
		prefillAge = 0;
		return true;
	}
#endif

	// Called once from the constructor: take a fresh prefill and forget it.
	private void TakePrefill()
	{
#if !SERVER
		var wanted = prefill;
		prefill = null;
		if ( wanted == null || prefillAge > PrefillLife ) return;
		tab = wanted.Tab;
		query = wanted.Query ?? "";
		wantedId = wanted.VehicleId;
#else
		wantedId = null;
#endif
	}

	// After a fleet reply: pick the wanted vehicle if the host listed it.
	private void PickWanted()
	{
		if ( wantedId == null ) return;
		if ( vehicles.Exists( row => row.Id == wantedId ) ) selectedId = wantedId;
		wantedId = null;
	}
}
