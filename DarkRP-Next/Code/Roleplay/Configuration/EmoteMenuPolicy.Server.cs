using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Operator-defined text only. Resolve a selection by its exact ID against the current menu.</summary>
internal sealed class EmoteMenuConfig
{
	internal const string Path = "darkrp/emote-menu.json";
	private const int MaxChoices = 12;
	private const int PageSize = 2;

	internal sealed record Choice( string Id, string Label, string Action, string FrenchLabel, string FrenchAction )
	{
		internal string GetLabel( bool french ) => french ? FrenchLabel ?? Label : Label;
		internal string GetAction( bool french ) => french ? FrenchAction ?? Action : Action;
	}

	// Null means no file has yet been accepted. Disabled files publish an empty menu.
	private sealed record Snapshot( IReadOnlyList<Choice> Choices, string Introduction, string FrenchIntroduction );
	private Snapshot current;
	internal IReadOnlyList<Choice> Choices => current?.Choices ?? Array.Empty<Choice>();
	internal bool Enabled => Choices.Count > 0;

	internal int PageCount => CountPages( Choices.Count );

	private static int CountPages( int count ) => (count + PageSize - 1) / PageSize;

	internal IReadOnlyList<Choice> GetPage( int page )
	{
		var choices = Choices;
		if ( page < 1 || page > CountPages( choices.Count ) ) return Array.Empty<Choice>();

		int start = (page - 1) * PageSize;
		int end = Math.Min( start + PageSize, choices.Count );
		var result = new List<Choice>( end - start );
		for ( int i = start; i < end; i++ ) result.Add( choices[i] );
		return result.AsReadOnly();
	}

	internal string GetIntroduction( bool french )
	{
		var menu = current;
		if ( menu is null || menu.Choices.Count == 0 ) return null;
		return french ? menu.FrenchIntroduction ?? menu.Introduction : menu.Introduction;
	}

	internal Choice GetAt( int index )
	{
		var choices = Choices;
		return index >= 1 && index <= choices.Count ? choices[index - 1] : null;
	}

	internal Choice Get( string id )
	{
		foreach ( var choice in Choices )
			if ( choice.Id == id ) return choice;
		return null;
	}

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( current is not null )
				{
					error = $"Missing {Path}. Restore it or use {{}} to disable the menu.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use boolean Enabled and Choices keyed by unique pack.item IDs. An enabled menu requires 1 to {MaxChoices} choices. Optional Introduction and FrenchIntroduction must be plain lines of 1–80 characters. FrenchIntroduction requires Introduction.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			string introduction = null, frenchIntroduction = null;
			JsonElement choices = default;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						enabled = field.Value.GetBoolean();
						break;
					case "Introduction" when introduction is null:
						introduction = ReadIntroduction( field );
						break;
					case "FrenchIntroduction" when frenchIntroduction is null:
						frenchIntroduction = ReadIntroduction( field );
						break;
					case nameof( Choices ) when choices.ValueKind == JsonValueKind.Undefined:
						if ( field.Value.ValueKind != JsonValueKind.Object ) return false;
						choices = field.Value;
						break;
					default:
						return false;
				}
			}

			if ( frenchIntroduction is not null && introduction is null ) return false;
			var menu = new List<Choice>();
			if ( choices.ValueKind == JsonValueKind.Object )
			{
				var ids = new HashSet<string>( StringComparer.Ordinal );
				foreach ( var entry in choices.EnumerateObject() )
				{
					if ( menu.Count >= MaxChoices || !AddonMetadata.ValidId( entry.Name ) || !ids.Add( entry.Name ) ) return false;
					var choice = ReadChoice( entry );
					if ( choice is null )
					{
						error = $"Invalid choice in {Path}. Use plain Label (1–32) and Action (1–80). Supply FrenchLabel and FrenchAction together with the same limits.";
						return false;
					}
					menu.Add( choice );
				}
			}

			if ( enabled == true && menu.Count == 0 ) return false;
			current = enabled == true
				? new Snapshot( menu.AsReadOnly(), introduction ?? string.Empty, frenchIntroduction )
				: new Snapshot( Array.Empty<Choice>(), null, null );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

	private static string ReadIntroduction( JsonProperty field )
	{
		var text = field.Value.GetString();
		if ( !PolicyValidation.Plain( text, 1, 80 ) || text[0] == '/' )
			throw new JsonException( "Invalid emote menu introduction." );
		return text;
	}

	private static Choice ReadChoice( JsonProperty entry )
	{
		if ( entry.Value.ValueKind != JsonValueKind.Object ) return null;
		string label = null, action = null, frenchLabel = null, frenchAction = null;
		foreach ( var field in entry.Value.EnumerateObject() )
		{
			if ( field.Value.ValueKind != JsonValueKind.String ) return null;
			var text = field.Value.GetString();
			if ( !PolicyValidation.Plain( text, 1, field.Name is "Label" or "FrenchLabel" ? 32 : 80 )
				|| text[0] == '/' ) return null;
			switch ( field.Name )
			{
				case "Label" when label is null: label = text; break;
				case "Action" when action is null: action = text; break;
				case "FrenchLabel" when frenchLabel is null: frenchLabel = text; break;
				case "FrenchAction" when frenchAction is null: frenchAction = text; break;
				default: return null;
			}
		}
		if ( label is null || action is null || (frenchLabel is null) != (frenchAction is null) ) return null;
		return new Choice( entry.Name, label, action, frenchLabel, frenchAction );
	}
}
