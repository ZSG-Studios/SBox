namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Globalization;
	using System.Linq;
	using Sandbox;

	/// <summary>Immutable copy of one public question with choices in author order.</summary>
	public sealed class CivicProposal
	{
		public string Id { get; }
		public string Question { get; }
		public IReadOnlyList<string> Labels { get; }

		internal CivicProposal( CivicProposalResource asset )
		{
			Id = asset.ProposalId;
			Question = asset.Question;
			Labels = asset.Labels.ToList().AsReadOnly();
		}
	}

	/// <summary>Build a public metadata snapshot. Approval and ballot state belong to the server.</summary>
	public static class CivicProposalCatalog
	{
		/// <summary>Read the mounted definitions after mounts finish. Does not install a snapshot.</summary>
		public static bool TryDiscover( out IReadOnlyList<CivicProposal> proposals, out string error ) =>
			TryBuild( ResourceLibrary.GetAll<CivicProposalResource>(), out proposals, out error );

		/// <summary>Return all proposals in ordinal ID order or an empty list and a validation error.</summary>
		public static bool TryBuild( IEnumerable<CivicProposalResource> resources,
			out IReadOnlyList<CivicProposal> proposals, out string error )
		{
			proposals = Array.Empty<CivicProposal>();
			error = "Missing proposal resources.";
			if ( resources is null ) return false;
			resources = AddonReplacements.Apply( "proposal", resources, x => x?.ProposalId, x => x?.Replaces, out var replaceError );
			if ( resources is null ) { error = replaceError; return false; }

			var sorted = resources.OrderBy( x => x?.ProposalId, StringComparer.Ordinal ).ToList();
			var candidate = new List<CivicProposal>();
			for ( int i = 0; i < sorted.Count; i++ )
			{
				var asset = sorted[i];
				error = "Expected a proposal ID of the form pack.proposal.";
				if ( asset is null || !AddonMetadata.ValidId( asset.ProposalId ) ) return false;
				var id = asset.ProposalId;
				error = $"Duplicate proposal ID {id}.";
				if ( i + 1 < sorted.Count && sorted[i + 1].ProposalId == id ) return false;

				error = $"Invalid question for {id}.";
				if ( !Plain( asset.Question, 160 ) ) return false;
				error = $"Expected 2 to 6 labels for {id}.";
				if ( asset.Labels is not { Length: >= 2 and <= 6 } ) return false;

				var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
				foreach ( var label in asset.Labels )
				{
					error = $"Invalid label for {id}.";
					if ( !Plain( label, 48 ) ) return false;
					error = $"Duplicate label for {id}.";
					if ( !seen.Add( label ) ) return false;
				}
				candidate.Add( new CivicProposal( asset ) );
			}

			proposals = candidate.AsReadOnly();
			error = null;
			return true;
		}

		private static bool Plain( string text, int limit )
		{
			if ( string.IsNullOrWhiteSpace( text ) || text.Length > limit || text != text.Trim() || text.Contains( "  " ) )
				return false;

			for ( int i = 0; i < text.Length; i++ )
			{
				var c = text[i];
				if ( c is '<' or '>' || (char.IsWhiteSpace( c ) && c != ' ') ) return false;
				if ( char.GetUnicodeCategory( text, i ) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate )
					return false;
				if ( char.IsHighSurrogate( c ) ) i++;
			}
			return text.IsNormalized();
		}
	}
}
