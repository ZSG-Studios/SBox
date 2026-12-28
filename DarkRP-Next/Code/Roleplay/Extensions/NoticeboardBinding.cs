namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using Sandbox;

	/// <summary>Stateless lookup for explicit map targets. No scene discovery or interaction dispatch.</summary>
	public static class NoticeboardBinding
	{
		/// <summary>Supply all trusted markers and the latest successful NoticeboardCatalog snapshot for this scene.</summary>
		public static bool TryResolve( Scene scene, GameObject target, IEnumerable<NoticeboardMarker> trustedMarkers,
			IReadOnlyList<NoticeboardDefinition> boards, out NoticeboardDefinition board )
		{
			board = default;
			if ( !scene.IsValid() || !target.IsValid() || !target.Active || !ReferenceEquals( target.Scene, scene )
				|| trustedMarkers is null || boards is null ) return false;

			// Count before resolving the ID. Even a broken second marker makes the target ambiguous.
			NoticeboardMarker match = null;
			foreach ( var marker in trustedMarkers )
			{
				if ( !marker.IsValid() || !marker.Active || !ReferenceEquals( marker.Scene, scene )
					|| !ReferenceEquals( marker.Target, target ) ) continue;
				if ( match is not null ) return false;
				match = marker;
			}
			if ( match is null || string.IsNullOrWhiteSpace( match.BoardId ) ) return false;

			NoticeboardDefinition? found = null;
			foreach ( var definition in boards )
			{
				if ( !string.Equals( definition.Id, match.BoardId, StringComparison.Ordinal ) ) continue;
				if ( found.HasValue ) return false;
				found = definition;
			}
			if ( !found.HasValue ) return false;
			board = found.Value;
			return true;
		}
	}
}
