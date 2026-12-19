using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// The server owner's "What's changed" notice for returning players (U4-39), read from <c>darkrp/changes.json</c>:
/// <code>{ "Id": "2026-12-19", "Date": "19 December", "Lines": [ "One plain line", "…" ], "Help": "help" }</code>
/// Id: lowercase letters, digits, '.', '-' or '_', 1 to 32 characters; change it to show the notice again.
/// Date: optional, one plain line up to 32 characters. Lines: 1 to 3, each one plain line of 1 to 160 characters.
/// Help: optional city menu page id for "More in Help" (default "help"). No file means no notice.
/// </summary>
internal sealed record DrnChangesNotice( string Id, string Date, IReadOnlyList<string> Lines, string Help )
{
	internal const string Path = "darkrp/changes.json";
	internal const int MaxLines = 3;
	internal const int MaxLine = 160;

	/// <summary>Read the file. Null with no error when there is no file; null with an error when it is invalid.</summary>
	internal static DrnChangesNotice Read( out string error )
	{
		error = null;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) ) return null;
			return TryParse( data.ReadAllText( Path ), out var notice, out error ) ? notice : null;
		}
		catch ( Exception )
		{
			error = $"Cannot read {Path}.";
			return null;
		}
	}

	internal static bool TryParse( string json, out DrnChangesNotice notice, out string error )
	{
		notice = null;
		error = $"Invalid {Path}. Expected Id, optional Date, 1 to {MaxLines} Lines of plain text up to {MaxLine} characters each, and optional Help.";
		if ( string.IsNullOrWhiteSpace( json ) ) return false;
		try
		{
			using var document = JsonDocument.Parse( json );
			var root = document.RootElement;
			if ( root.ValueKind != JsonValueKind.Object ) return false;

			string id = null, date = "", help = "help";
			var lines = new List<string>();
			var seen = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var field in root.EnumerateObject() )
			{
				if ( !seen.Add( field.Name ) ) return false;
				switch ( field.Name )
				{
					case nameof( Id ):
						if ( field.Value.ValueKind != JsonValueKind.String || !ValidId( id = field.Value.GetString() ) ) return false;
						break;
					case nameof( Date ):
						if ( field.Value.ValueKind != JsonValueKind.String || !PlainLine( date = field.Value.GetString(), 32, true ) ) return false;
						break;
					case nameof( Help ):
						if ( field.Value.ValueKind != JsonValueKind.String || !ValidId( help = field.Value.GetString() ) ) return false;
						break;
					case nameof( Lines ):
						if ( field.Value.ValueKind != JsonValueKind.Array ) return false;
						foreach ( var line in field.Value.EnumerateArray() )
						{
							if ( line.ValueKind != JsonValueKind.String || !PlainLine( line.GetString(), MaxLine, false ) ) return false;
							lines.Add( line.GetString().Trim() );
						}
						break;
					default:
						return false;
				}
			}
			if ( id is null || lines.Count is < 1 or > MaxLines ) return false;
			notice = new DrnChangesNotice( id, date.Trim(), lines.AsReadOnly(), help );
			error = null;
			return true;
		}
		catch ( JsonException )
		{
			return false;
		}
	}

	private static bool ValidId( string id )
	{
		if ( string.IsNullOrEmpty( id ) || id.Length > 32 ) return false;
		foreach ( var c in id )
			if ( c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '-' or '_') ) return false;
		return true;
	}

	private static bool PlainLine( string text, int max, bool allowEmpty )
	{
		if ( text is null ) return false;
		var trimmed = text.Trim();
		if ( trimmed.Length > max || (!allowEmpty && trimmed.Length == 0) ) return false;
		foreach ( var c in trimmed )
			if ( char.IsControl( c ) || c is '<' or '>' or '\u2028' or '\u2029' ) return false;
		return true;
	}
}
