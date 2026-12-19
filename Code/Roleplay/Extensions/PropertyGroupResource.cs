namespace DarkRPNext
{
	using System.Collections.Generic;
	using Sandbox;

	/// <summary>Public map bindings. Keep stable IDs independent of the displayed title.</summary>
	[AssetType( Name = "City Property Group", Extension = "drnprop", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class PropertyGroupResource : GameResource
	{
		public string GroupId { get; init; }
		public string MapId { get; init; }
		public string Title { get; init; }
		public string[] DoorKeys { get; init; }
	}

	/// <summary>Catalog entries contain a read-only copy of the door keys.</summary>
	public sealed record PropertyGroupDefinition( string GroupId, string MapId, string Title, IReadOnlyList<string> DoorKeys );

	/// <summary>Saved identity survives missing groups and moved doors. A null door means the entire group.</summary>
	public readonly record struct PropertyGroupReference( string MapId, string GroupId, string DoorKey, PropertyGroupDefinition Definition );
}
