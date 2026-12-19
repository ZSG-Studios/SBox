namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Identifies a map-authored door for property group lookup. Does not control the door.</summary>
	[Title( "Property Door Marker" ), Category( "DarkRP Next" ), Icon( "door_front" )]
	public sealed class PropertyDoorMarker : Component
	{
		/// <summary>Exact map-local key listed in the property group resource. Set explicitly on each door.</summary>
		[Property] public string DoorKey { get; set; } = string.Empty;
	}
}
