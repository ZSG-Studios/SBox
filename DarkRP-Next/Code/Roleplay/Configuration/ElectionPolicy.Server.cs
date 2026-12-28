using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Temporary office rules only. No ballot state, office assignment or automatic privileges.</summary>
internal sealed class ElectionPolicy
{
	internal static ElectionPolicy Defaults { get; } = new();

	private ElectionPolicy() { }

	internal bool Enabled { get; private set; } = true;
	internal int NominationSeconds { get; private set; } = 60;
	internal int TermSeconds { get; private set; } = 1800;
	internal int MinimumCandidates { get; private set; } = 2;
	internal int MaxCandidates { get; private set; } = 6;
	internal int MinimumElectorate { get; private set; } = 3;

	/// <summary>
	/// Supply distinct server-validated counts. Use this same Voting snapshot for duration and quorum.
	/// Authority, eligibility and ballot availability remain the caller's responsibility.
	/// </summary>
	internal bool CanOpenBallot( RpSettings settings, int eligibleAccounts, int candidates ) =>
		Enabled && settings?.Enabled( "Voting" ) == true && eligibleAccounts >= MinimumElectorate
		&& candidates >= MinimumCandidates && candidates <= MaxCandidates;

	internal static ElectionPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected an election policy object." );

		var candidate = new ElectionPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate election policy field." );
			switch ( field.Name )
			{
				case nameof( Enabled ):
					if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
						throw new JsonException( "Enabled must be a boolean." );
					candidate.Enabled = field.Value.GetBoolean();
					break;
				case nameof( NominationSeconds ): candidate.NominationSeconds = PolicyValidation.Integer( field, 10, 600 ); break;
				case nameof( TermSeconds ): candidate.TermSeconds = PolicyValidation.Integer( field, 60, 86400 ); break;
				case nameof( MinimumCandidates ): candidate.MinimumCandidates = PolicyValidation.Integer( field, 2, 6 ); break;
				case nameof( MaxCandidates ): candidate.MaxCandidates = PolicyValidation.Integer( field, 2, 6 ); break;
				case nameof( MinimumElectorate ): candidate.MinimumElectorate = PolicyValidation.Integer( field, 2, 64 ); break;
				default: throw new JsonException( "Unknown election policy field." );
			}
		}
		if ( candidate.MinimumCandidates > candidate.MaxCandidates )
			throw new JsonException( "MinimumCandidates cannot exceed MaxCandidates." );
		return candidate;
	}
}

/// <summary>Game-thread server policy store. Does not change active terms or confer authority.</summary>
internal sealed class ElectionConfig
{
	internal const string Path = "darkrp/election-policy.json";

	internal ElectionPolicy Current { get; private set; } = ElectionPolicy.Defaults;

	/// <summary>Replace the full snapshot only after successful validation. Use {} to reset.</summary>
	internal bool TryReload( out string error )
	{
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != ElectionPolicy.Defaults )
					throw new InvalidOperationException( "Missing election policy file. Use {} to restore defaults." );
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable election policy file." );
			var candidate = ElectionPolicy.Parse( json );
			Current = candidate;
			error = null;
			return true;
		}
		catch ( Exception exception )
		{
			error = $"Cannot load {Path}. {exception.Message}";
			return false;
		}
	}
}
