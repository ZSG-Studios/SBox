using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server-only approval of exact civic proposal wording. Never opens a ballot.</summary>
internal sealed class ProposalApprovals
{
	internal const string Path = "darkrp/proposal-approvals.json";

	private IReadOnlyDictionary<string, Wording> active;

	/// <summary>
	/// Check the current trusted discovery result, never a client-supplied ID or cached ballot.
	/// This approves wording only. Voting, caller permissions and voter eligibility are separate.
	/// </summary>
	internal bool IsAllowed( string id, string question, IReadOnlyList<string> labels ) =>
		active is not null && id is not null && active.TryGetValue( id, out var wording )
			&& wording.Matches( question, labels );

	/// <summary>
	/// On the server game thread, pass a complete successful CivicProposalCatalog discovery.
	/// A failed reload preserves the previous review without approving any changed wording.
	/// </summary>
	internal bool TryReload( IEnumerable<(string Id, string Question, IReadOnlyList<string> Labels)> discovered,
		out string error )
	{
		try
		{
			if ( discovered is null ) throw new InvalidOperationException( "Missing proposal discovery." );
			var data = FileSystem.Data;
			bool present = data.FileExists( Path );
			if ( !present && active is not null )
				throw new InvalidOperationException( "Missing allowlist. Use {} to revoke all approvals." );

			var candidate = present
				? Parse( data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable allowlist." ) )
				: new Dictionary<string, Wording>( StringComparer.Ordinal );
			var ids = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var (id, question, labels) in discovered )
			{
				if ( !NamespacedId.IsValid( id ) || !ids.Add( id ) )
					throw new InvalidOperationException( "Invalid or duplicate discovered proposal ID." );
				if ( candidate.TryGetValue( id, out var review ) && !review.Matches( question, labels ) )
					throw new InvalidOperationException( $"Question or ordered labels changed for {id}." );
			}
			foreach ( var id in candidate.Keys )
				if ( !ids.Contains( id ) ) throw new InvalidOperationException( $"Missing proposal {id}." );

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

	// Keep an independent copy of reviewed text. An ID alone cannot authorize changed content.
	private sealed record Wording( string Question, string[] Labels )
	{
		internal bool Matches( string question, IReadOnlyList<string> labels )
		{
			if ( Question != question || labels is null || Labels.Length != labels.Count ) return false;
			for ( int i = 0; i < Labels.Length; i++ )
				if ( Labels[i] != labels[i] ) return false;
			return true;
		}
	}

	private static Dictionary<string, Wording> Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected an object keyed by proposal ID." );

		var rules = new Dictionary<string, Wording>( StringComparer.Ordinal );
		foreach ( var entry in document.RootElement.EnumerateObject() )
		{
			if ( !NamespacedId.IsValid( entry.Name ) ) throw new JsonException( "Invalid proposal ID." );
			if ( !rules.TryAdd( entry.Name, ReadWording( entry ) ) )
				throw new JsonException( $"Duplicate approval for {entry.Name}." );
		}
		return rules;
	}

	private static Wording ReadWording( JsonProperty entry )
	{
		if ( entry.Value.ValueKind != JsonValueKind.Object )
			throw new JsonException( $"Expected a review object for {entry.Name}." );

		string question = null;
		string[] labels = null;
		foreach ( var field in entry.Value.EnumerateObject() )
		{
			if ( field.Name == "Question" && question is null && field.Value.ValueKind == JsonValueKind.String )
			{
				question = field.Value.GetString();
				if ( string.IsNullOrWhiteSpace( question ) || question.Length > 160 )
					throw new JsonException( $"Invalid question for {entry.Name}." );
			}
			else if ( field.Name == "Labels" && labels is null && field.Value.ValueKind == JsonValueKind.Array )
			{
				int count = field.Value.GetArrayLength();
				if ( count is < 2 or > 6 ) throw new JsonException( $"Expected 2–6 labels for {entry.Name}." );
				labels = new string[count];
				var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
				int i = 0;
				foreach ( var item in field.Value.EnumerateArray() )
				{
					var label = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
					if ( string.IsNullOrWhiteSpace( label ) || label.Length > 48 || !seen.Add( label ) )
						throw new JsonException( $"Invalid or repeated label for {entry.Name}." );
					labels[i++] = label;
				}
			}
			else throw new JsonException( $"Unknown, repeated or invalid field for {entry.Name}." );
		}
		if ( question is null || labels is null ) throw new JsonException( $"Missing Question or Labels for {entry.Name}." );
		return new Wording( question, labels );
	}
}
