namespace DarkRPNext
{
	using Sandbox;

	/// <summary>Map-authored reference to a public notice. Does not handle input or grant access.</summary>
	[Title( "Noticeboard Marker" ), Category( "DarkRP Next" ), Icon( "article" )]
	public sealed class NoticeboardMarker : Component
	{
		/// <summary>Exact scene object to match. There is no implicit owner or parent fallback.</summary>
		[Property] public GameObject Target { get; set; }

		/// <summary>Exact namespaced ID of the mounted or compiled notice.</summary>
		[Property] public string BoardId { get; set; } = string.Empty;
	}
}
