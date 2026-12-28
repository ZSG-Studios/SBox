namespace DarkRPNext
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using Sandbox;

	/// <summary>Immutable suggestion with no reference to the mounted resource.</summary>
	public sealed class LawTemplate
	{
		public string Id { get; }
		public string SuggestedText { get; }

		internal LawTemplate( LawTemplateResource asset )
		{
			Id = asset.TemplateId;
			SuggestedText = asset.SuggestedText;
		}
	}

	/// <summary>Public law suggestions only. Holds no active state or permissions.</summary>
	public static class LawTemplateCatalog
	{
		/// <summary>Rebuild from current mounts. The caller owns the returned snapshot.</summary>
		public static bool TryDiscover( out IReadOnlyList<LawTemplate> templates, out string error ) =>
			TryBuild( ResourceLibrary.GetAll<LawTemplateResource>(), out templates, out error );

		/// <summary>Return every suggestion in ordinal ID order or an empty list and an error.</summary>
		public static bool TryBuild( IEnumerable<LawTemplateResource> resources,
			out IReadOnlyList<LawTemplate> templates, out string error )
		{
			templates = Array.Empty<LawTemplate>();
			error = "Missing law template resources.";
			if ( resources is null ) return false;
			resources = AddonReplacements.Apply( "law", resources, x => x?.TemplateId, x => x?.Replaces, out var replaceError );
			if ( resources is null ) { error = replaceError; return false; }

			var candidate = new List<LawTemplate>();
			string previous = null;
			foreach ( var asset in resources.OrderBy( x => x?.TemplateId, StringComparer.Ordinal ) )
			{
				error = "Expected a law template ID of the form pack.template.";
				if ( asset is null || !AddonMetadata.ValidId( asset.TemplateId ) ) return false;
				var id = asset.TemplateId;
				error = $"Duplicate law template ID {id}.";
				if ( previous == id ) return false;
				error = $"Invalid suggested text for {id}.";
				if ( !AddonMetadata.Plain( asset.SuggestedText, 512 ) ) return false;

				candidate.Add( new LawTemplate( asset ) );
				previous = id;
			}

			templates = candidate.AsReadOnly();
			error = null;
			return true;
		}
	}
}
