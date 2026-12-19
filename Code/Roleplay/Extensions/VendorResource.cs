namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Public display data for a map vendor. Product references grant no purchase rights.</summary>
	[AssetType( Name = "City Map Vendor", Extension = "drnvend", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class VendorResource : GameResource
	{
		public string VendorId { get; init; }
		public string DisplayName { get; init; }
		public string[] ProductIds { get; init; }
	}
}
