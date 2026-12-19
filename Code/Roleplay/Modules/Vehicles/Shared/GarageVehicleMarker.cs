namespace DarkRPNext;

/// <summary>Public scene identity and optional display metadata. Attach once to the root of an existing FourWheelVehicle.</summary>
[Title( "Garage Vehicle Marker" ), Category( "DarkRP Next" )]
public sealed class GarageVehicleMarker : Component
{
	[Property, Description( "Canonical launch map ID. Must match the map selected by the host." )]
	public string MapId { get; set; } = string.Empty;

	[Property, Description( "Stable key unique on this map, such as harbor.depot_one. Never put an account ID here." )]
	public string VehicleKey { get; set; } = string.Empty;

	[Property, Description( "Optional English name for the owner's driver summary. Up to 32 letters, digits, spaces, hyphens, periods or apostrophes. Scene data is public, never enter account information." )]
	public string OwnerLabel { get; set; } = string.Empty;

	[Property, Description( "Optional French name for the same summary. Up to 32 plain characters. Omit to use the English name." )]
	public string FrenchOwnerLabel { get; set; } = string.Empty;
}
