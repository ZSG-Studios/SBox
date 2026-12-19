namespace DarkRPNext
{
	using Sandbox;

	public enum CustodyPointPurpose
	{
		Unspecified = 0,
		Detention = 1,
		Release = 2
	}

	/// <summary>Map-authored position and facing for one explicit purpose.
	/// Labels a detention or release point for host discovery. Adds no gameplay behavior.</summary>
	[Title( "Custody Point Marker" ), Category( "DarkRP Next" ), Icon( "place" )]
	public sealed class CustodyPointMarker : Component
	{
		[Property, Description( "Stable point ID unique across both purposes, such as harbor.reception." )]
		public string PointId { get; set; } = string.Empty;

		[Property, Description( "Select Detention or Release. Unspecified points invalidate discovery." )]
		public CustodyPointPurpose Purpose { get; set; }
	}
}
