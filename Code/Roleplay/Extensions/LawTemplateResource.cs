namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Public suggested wording. Mounting this resource never enacts a law.</summary>
	[AssetType( Name = "City Law Template", Extension = "drnlaw", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class LawTemplateResource : GameResource
	{
		public string TemplateId { get; init; }
		public string SuggestedText { get; init; }

		/// <summary>Optional: equal to this resource's own ID to replace another mounted addon's entry with that ID, once the server owner approves it in darkrp/addons/replacements.json. Empty otherwise.</summary>
		public string Replaces { get; init; }
	}
}
