// Stand-ins for PropertyDoorBinder (DoorBindingChecks): only what TryBind reads from the catalog and the markers.
namespace DrnDoorProbe
{
	public sealed class GameObject { }
	public sealed class PropertyDoorMarker { public string DoorKey { get; set; } = ""; public GameObject GameObject { get; set; } = new(); }
	public sealed record PropertyGroupDefinition( string MapId, string GroupId, string[] DoorKeys );
	public readonly record struct PropertyDoorBinding( string DoorKey, PropertyGroupDefinition Group );
	public sealed class PropertyGroupCatalog( params PropertyGroupDefinition[] groups )
	{
		public IReadOnlyList<PropertyGroupDefinition> Groups { get; } = groups;
		public PropertyGroupDefinition? FindDoor( string mapId, string doorKey ) =>
			Groups.FirstOrDefault( g => g.MapId == mapId && g.DoorKeys.Contains( doorKey ) );
	}
}
