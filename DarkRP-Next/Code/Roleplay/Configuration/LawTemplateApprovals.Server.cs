using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Host reviews of exact law suggestions. Grants no authority and activates no laws.</summary>
internal sealed class LawTemplateApprovals
{
	internal const string Path = "darkrp/law-template-approvals.json";

	private IReadOnlyDictionary<string, string> active;

	/// <summary>Supply the current trusted template. Apply LawPolicy and caller permissions separately.</summary>
	internal bool IsAllowed( string id, string suggestedText ) =>
		active is not null && id is not null && active.TryGetValue( id, out var reviewed ) && reviewed == suggestedText;

	/// <summary>On the server game thread, reload against a complete successful LawTemplateCatalog discovery.</summary>
	internal bool TryReload( IEnumerable<(string Id, string SuggestedText)> discovered, out string error )
	{
		try
		{
			if ( discovered is null ) throw new InvalidOperationException( "Missing law template discovery." );
			var data = FileSystem.Data;
			bool present = data.FileExists( Path );
			if ( !present && active is not null )
				throw new InvalidOperationException( "Missing allowlist. Use {} to revoke all approvals." );

			var candidate = present
				? Parse( data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable allowlist." ) )
				: new Dictionary<string, string>( StringComparer.Ordinal );
			var ids = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var (id, text) in discovered )
			{
				if ( !NamespacedId.IsValid( id ) || !ids.Add( id ) || !ValidText( text ) )
					throw new InvalidOperationException( "Invalid or duplicate discovered law template." );
				if ( candidate.TryGetValue( id, out var reviewed ) && reviewed != text )
					throw new InvalidOperationException( $"SuggestedText changed for {id}." );
			}
			foreach ( var id in candidate.Keys )
				if ( !ids.Contains( id ) ) throw new InvalidOperationException( $"Missing law template {id}." );

			if ( present ) active = candidate;
			error = null;
			return true;
		}
		catch ( Exception exception )
		{
			error = $"Cannot load {Path}. {exception.Message}";
			return false;
		}
	}

	private static bool ValidText( string text ) =>
		PolicyValidation.Plain( text, 1, 512 ) && !text.Contains( "  " );

	private static Dictionary<string, string> Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected an object keyed by law template ID." );

		var candidate = new Dictionary<string, string>( StringComparer.Ordinal );
		foreach ( var entry in document.RootElement.EnumerateObject() )
		{
			if ( !NamespacedId.IsValid( entry.Name ) ) throw new JsonException( "Invalid law template ID." );
			if ( entry.Value.ValueKind != JsonValueKind.Object )
				throw new JsonException( $"Expected a review object for {entry.Name}." );

			var fields = entry.Value.EnumerateObject();
			if ( !fields.MoveNext() || fields.Current.Name != "SuggestedText"
				|| fields.Current.Value.ValueKind != JsonValueKind.String )
				throw new JsonException( $"Expected SuggestedText for {entry.Name}." );
			var text = fields.Current.Value.GetString();
			if ( fields.MoveNext() || !ValidText( text ) )
				throw new JsonException( $"Expected only valid SuggestedText for {entry.Name}." );
			if ( !candidate.TryAdd( entry.Name, text ) )
				throw new JsonException( $"Duplicate approval for {entry.Name}." );
		}
		return candidate;
	}
}
