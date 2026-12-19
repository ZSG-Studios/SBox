namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Public onboarding copy for one existing job. No actions, permissions or rewards.</summary>
	[AssetType( Name = "City Job Agenda", Extension = "drnbrief", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class JobAgendaResource : GameResource
	{
		public string JobId { get; init; }
		public string Instructions { get; init; }
	}

	/// <summary>Detached plain text for display only. Always recheck current job and policy before use.</summary>
	public sealed class JobAgenda
	{
		public string JobId { get; }
		public string Instructions { get; }

		private JobAgenda( JobAgendaResource resource )
		{
			JobId = resource.JobId;
			Instructions = resource.Instructions;
		}

		internal static bool TryRead( JobAgendaResource resource, out JobAgenda agenda )
		{
			agenda = null;
			if ( resource is null || !AddonMetadata.ValidId( resource.JobId )
				|| !AddonMetadata.Plain( resource.Instructions, 240 ) ) return false;

			agenda = new JobAgenda( resource );
			return true;
		}
	}
}
