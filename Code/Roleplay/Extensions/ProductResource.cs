namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Public product metadata. The host supplies shop policy separately.</summary>
	[AssetType( Name = "City Product", Extension = "drngood", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class ProductResource : GameResource
	{
		public int SchemaVersion { get; init; }
		public string ProductId { get; init; }
		public string DisplayName { get; init; }
		public string Description { get; init; }

		/// <summary>Optional: equal to this resource's own ID to replace another mounted addon's entry with that ID, once the server owner approves it in darkrp/addons/replacements.json. Empty otherwise.</summary>
		public string Replaces { get; init; }
	}

	/// <summary>Immutable metadata shared by mounted content and compiled registrations.</summary>
	public readonly record struct ProductDefinition( int SchemaVersion, string Id, string DisplayName, string Description );

	/// <summary>Keep the original saved ID even when its approved definition is unavailable.</summary>
	public readonly record struct ProductReference( string SavedId, ProductDefinition? Definition );
}
