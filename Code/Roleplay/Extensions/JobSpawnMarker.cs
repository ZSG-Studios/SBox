namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Map-authored candidate position and facing for one job.
	/// Marks a candidate point for a canonical job ID. Does not move players or approve jobs.</summary>
	[Title( "Job Spawn Marker" ), Category( "DarkRP Next" ), Icon( "person_pin_circle" )]
	public sealed class JobSpawnMarker : Component
	{
		[Property, Description( "Exact job ID, such as drn.courier or harbor.dock_clerk." )]
		public string JobId { get; set; } = string.Empty;

		[Property, Description( "Stable point ID unique under the map root, such as harbor.pier_east." )]
		public string PointId { get; set; } = string.Empty;
	}
}
