namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using Sandbox;

	/// <summary>One immutable, plain-text notice contributed by a resource or compiled module.</summary>
	public readonly record struct NoticeboardDefinition( int SchemaVersion, string Id, string Prompt, string Heading, string Message );

	/// <summary>Build a complete candidate without changing the active game.</summary>
	public static class NoticeboardCatalog
	{
		/// <summary>Combine mounted assets with compiled registrations after mounts complete.</summary>
		public static bool TryDiscover( IEnumerable<NoticeboardDefinition> registrations,
			out IReadOnlyList<NoticeboardDefinition> boards, out string error )
		{
			IEnumerable<NoticeboardResource> mounted;
			try
			{
				mounted = ResourceLibrary.GetAll<NoticeboardResource>();
				if ( mounted is not null )
				{
					mounted = AddonReplacements.Apply( "noticeboard", mounted, x => x?.BoardId, x => x?.Replaces, out var replaceError );
					if ( mounted is null ) { boards = Array.Empty<NoticeboardDefinition>(); error = replaceError; return false; }
				}
			}
			catch ( Exception )
			{
				boards = Array.Empty<NoticeboardDefinition>();
				error = "Noticeboard discovery failed.";
				return false;
			}
			var assets = mounted?.Select( x => x is null ? default :
				new NoticeboardDefinition( x.SchemaVersion, x.BoardId, x.Prompt, x.Heading, x.Message ) );
			return TryBuild( assets is null || registrations is null ? null : assets.Concat( registrations ), out boards, out error );
		}

		/// <summary>Sort by ordinal ID. Any collision or invalid entry rejects the entire set.</summary>
		public static bool TryBuild( IEnumerable<NoticeboardDefinition> definitions,
			out IReadOnlyList<NoticeboardDefinition> boards, out string error )
		{
			boards = Array.Empty<NoticeboardDefinition>();
			error = "Missing noticeboard definitions.";
			if ( definitions is null ) return false;

			List<NoticeboardDefinition> candidate;
			try { candidate = definitions.OrderBy( x => x.Id, StringComparer.Ordinal ).ToList(); }
			catch ( Exception )
			{
				error = "Noticeboard discovery failed.";
				return false;
			}
			for ( var i = 0; i < candidate.Count; i++ )
			{
				var board = candidate[i];
				error = "Expected a noticeboard ID of the form pack.board.";
				if ( !AddonMetadata.ValidId( board.Id ) ) return false;

				error = $"Duplicate noticeboard ID {board.Id}.";
				if ( i + 1 < candidate.Count && candidate[i + 1].Id == board.Id ) return false;

				error = $"Unsupported schema for {board.Id}. Expected version 1.";
				if ( board.SchemaVersion != 1 ) return false;

				error = $"Invalid prompt, heading or message for {board.Id}.";
				if ( !Plain( board.Prompt, 48 ) || !Plain( board.Heading, 80 ) || !Plain( board.Message, 512 ) )
					return false;
			}

			boards = candidate.AsReadOnly();
			error = null;
			return true;
		}

		/// <summary>Scan current mounts once. A second asset invalidates only its own ID.</summary>
		internal static void DiscoverPreviews( Dictionary<string, NoticeboardResource> requests,
			List<NoticeboardDefinition> available )
		{
			var mounted = ResourceLibrary.GetAll<NoticeboardResource>();
			if ( mounted is null ) return;

			foreach ( var asset in mounted )
			{
				if ( asset?.BoardId is not string id || !requests.TryGetValue( id, out var previous ) ) continue;
				if ( previous is null ) requests[id] = asset;
				else requests.Remove( id );
			}

			// The engine replaces this cached snapshot when the resource index changes.
			if ( !ReferenceEquals( mounted, ResourceLibrary.GetAll<NoticeboardResource>() ) ) return;

			foreach ( var match in requests.Values )
			{
				if ( match is null || match.SchemaVersion != 1 || !Plain( match.Prompt, 48 )
					|| !Plain( match.Heading, 32 ) || !Plain( match.Message, 96 ) ) continue;
				available.Add( new NoticeboardDefinition( 1, match.BoardId, match.Prompt, match.Heading, match.Message ) );
			}
		}

		internal static bool Plain( string text, int limit ) =>
			!string.IsNullOrWhiteSpace( text ) && text.Length <= limit && text == text.Trim()
			&& !text.Any( c => char.IsControl( c ) || c is '<' or '>' or '\u2028' or '\u2029' );

	}
}
