using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Keeps the Circuit keys chosen in Settings · Controls (<see cref="DrnControlCatalog.Addon"/>);
/// Assets/drn/Shared/DrnCircuitKeys.csx hands them to Circuit. Off, or a key that clashes, turns the binding off.
/// Once the settings are read, this answer stands over a key set inside Circuit, the wire panel's keys included.
/// </summary>
public sealed class DrnAddonKeys : GameObjectSystem<DrnAddonKeys>
{
	private static readonly (DrnControl Control, string Id)[] Keys =
	{
		(DrnControl.CircuitHelp, "help"),
		(DrnControl.CircuitWireKeep, "wire_keep"),
		(DrnControl.CircuitWireNext, "wire_next"),
		(DrnControl.CircuitWireClose, "wire_close"),
	};

	// The guide is off until the player's settings are read, so its own H never opens over our hotbar key.
	private static readonly Dictionary<string, string> chosen = new() { ["help"] = "" };

	/// <summary>The choice for one of Circuit's keys: null says nothing, empty turns it off, otherwise a key name.</summary>
	public static string Get( string id ) => chosen.TryGetValue( id, out var key ) ? key : null;

	public DrnAddonKeys( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, Update, "DarkRP Next add-on keys" );
	}

	private void Update()
	{
		if ( Application.IsDedicatedServer || Scene.IsEditor ) return;
		foreach ( var (control, id) in Keys )
		{
			// Unavailable: no settings yet, or a controller is in use. Keep what was said last.
			var state = DrnControls.State( control );
			if ( state == DrnControlState.Unavailable ) continue;
			chosen[id] = state == DrnControlState.Ready ? DrnControls.Binding( control ).Key.ToLowerInvariant() : "";
		}
	}
}
