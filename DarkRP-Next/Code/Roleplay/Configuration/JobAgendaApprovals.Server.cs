using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Host approval of exact onboarding text. No job admission, commands or rewards.</summary>
internal sealed class JobAgendaApprovals
{
	internal const string Path = "darkrp/job-agenda-approvals.json";

	private sealed record Review( string Instructions, string FrenchInstructions );
	private IReadOnlyDictionary<string, Review> active;

	/// <summary>Supply only the current trusted agenda for the active, server-resolved job.</summary>
	internal bool IsAllowed( string jobId, string instructions ) =>
		GetApprovedText( jobId, instructions, false ) is not null;

	internal string GetApprovedText( string jobId, string instructions, bool french )
	{
		if ( active is null || jobId is null || !active.TryGetValue( jobId, out var reviewed )
			|| reviewed.Instructions != instructions ) return null;
		return french ? reviewed.FrenchInstructions ?? reviewed.Instructions : reviewed.Instructions;
	}

	/// <summary>Use a complete successful JobAgendaCatalog discovery against current active job IDs.</summary>
	internal bool TryReload( IEnumerable<(string JobId, string Instructions)> discovered, out string error )
	{
		error = "Check discovered job agendas for invalid or repeated job IDs and invalid instructions.";
		if ( discovered is null ) return false;
		try
		{
			var current = new Dictionary<string, string>( StringComparer.Ordinal );
			foreach ( var (id, text) in discovered )
			{
				if ( !NamespacedId.IsValid( id ) || !PolicyValidation.Plain( text, 1, 240 )
					|| text.Contains( "  " ) || !current.TryAdd( id, text ) ) return false;
			}

			error = $"Cannot read {Path}. Check server read access.";
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( active is not null )
				{
					error = $"Missing {Path}. Restore the file or use {{}} to clear approvals.";
					return false;
				}
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use unique active agenda IDs and exact reviewed Instructions with optional plain FrenchInstructions (1–240 characters, single spaces).";
			active = Parse( json, current );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

	private static Dictionary<string, Review> Parse( string json, Dictionary<string, string> current )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected an object keyed by job ID." );

		var candidate = new Dictionary<string, Review>( StringComparer.Ordinal );
		foreach ( var entry in document.RootElement.EnumerateObject() )
		{
			if ( !current.TryGetValue( entry.Name, out var text ) )
				throw new JsonException( "No active agenda for a reviewed job." );
			if ( entry.Value.ValueKind != JsonValueKind.Object )
				throw new JsonException( $"Expected a review object for {entry.Name}." );

			bool matched = false;
			string french = null;
			foreach ( var field in entry.Value.EnumerateObject() )
			{
				if ( field.Value.ValueKind != JsonValueKind.String )
					throw new JsonException( "Expected agenda text." );
				switch ( field.Name )
				{
					case nameof( Review.Instructions ) when !matched && field.Value.GetString() == text:
						matched = true;
						break;
					case nameof( Review.FrenchInstructions ) when french is null:
						french = field.Value.GetString();
						if ( !PolicyValidation.Plain( french, 1, 240 ) || french.Contains( "  " ) )
							throw new JsonException( "Invalid FrenchInstructions." );
						break;
					default:
						throw new JsonException( "Unexpected, repeated or mismatched agenda field." );
				}
			}
			if ( !matched ) throw new JsonException( "Missing reviewed Instructions." );
			if ( !candidate.TryAdd( entry.Name, new Review( text, french ) ) )
				throw new JsonException( $"Duplicate approval for {entry.Name}." );
		}
		return candidate;
	}
}
