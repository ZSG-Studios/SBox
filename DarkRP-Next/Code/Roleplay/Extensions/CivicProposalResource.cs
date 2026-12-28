namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Public poll wording only. Mounting this asset does not open a ballot.</summary>
	[AssetType( Name = "City Civic Proposal", Extension = "drnpoll", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class CivicProposalResource : GameResource
	{
		public string ProposalId { get; init; }
		public string Question { get; init; }
		public string[] Labels { get; init; }

		/// <summary>Optional: equal to this resource's own ID to replace another mounted addon's entry with that ID, once the server owner approves it in darkrp/addons/replacements.json. Empty otherwise.</summary>
		public string Replaces { get; init; }
	}
}
