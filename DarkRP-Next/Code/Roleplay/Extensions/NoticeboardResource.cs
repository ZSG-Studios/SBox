namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Public text for one read interaction. Selecting Prompt opens Heading and Message.</summary>
	[AssetType( Name = "City Noticeboard", Extension = "drnboard", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class NoticeboardResource : GameResource
	{
		public int SchemaVersion { get; set; }
		public string BoardId { get; set; }
		public string Prompt { get; set; }
		public string Heading { get; set; }
		public string Message { get; set; }

		/// <summary>Optional: equal to this resource's own ID to replace another mounted addon's entry with that ID, once the server owner approves it in darkrp/addons/replacements.json. Empty otherwise.</summary>
		public string Replaces { get; set; }
	}
}
