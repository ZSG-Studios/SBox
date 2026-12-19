namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Public vehicle label and model reference, plus an optional drivable prefab.</summary>
	[AssetType( Name = "City Vehicle Model", Extension = "drnveh", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class VehicleModelResource : GameResource
	{
		public string VehicleId { get; init; }
		public string DisplayName { get; init; }
		public Model Model { get; init; }

		/// <summary>Optional: the drivable car prefab the garage spawns for an owned vehicle, as a relative
		/// <c>.prefab</c> resource path (for example <c>prefabs/millhaven/market_cart.prefab</c>). Empty for metadata only.</summary>
		public string Prefab { get; init; }

		/// <summary>Optional: equal to this resource's own ID to replace another mounted addon's entry with that ID, once the server owner approves it in darkrp/addons/replacements.json. Empty otherwise.</summary>
		public string Replaces { get; init; }
	}
}
