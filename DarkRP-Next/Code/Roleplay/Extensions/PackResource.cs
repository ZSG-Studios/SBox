namespace DarkRPNext
{
	using Sandbox;

	/// <summary>
	/// Optional: what a mounted pack needs. Ship one <c>.drnpack</c> in a pack that only works beside others. The host
	/// checks every mounted declaration together (MountedPacks); packs without one are not affected.
	/// </summary>
	[AssetType( Name = "City Addon Pack", Extension = "drnpack", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class PackResource : GameResource
	{
		public int SchemaVersion { get; set; } = 1;
		public string PackId { get; set; }
		/// <summary>Pack IDs that must also be mounted.</summary>
		public string[] Dependencies { get; set; }
	}
}
