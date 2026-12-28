using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server limits and enactment announcement preference. No proposal, voting or enactment permissions.</summary>
internal sealed class LawPolicy
{
	internal static LawPolicy Defaults { get; } = new();

	private LawPolicy() { }

	internal bool AnnounceEnactment { get; private set; } = true;
	internal int MaxActiveLaws { get; private set; } = 12;
	internal int MaxTextLength { get; private set; } = 256;
	internal int ProposalCooldownSeconds { get; private set; } = 60;

	/// <summary>Validate a single line of law text without changing its wording.</summary>
	internal bool IsValidText( string text ) => PolicyValidation.Plain( text, 1, MaxTextLength );

	internal bool HasRoom( int activeCount ) => activeCount >= 0 && activeCount < MaxActiveLaws;

	internal bool CooldownElapsed( double elapsedSeconds ) =>
		double.IsFinite( elapsedSeconds ) && elapsedSeconds >= ProposalCooldownSeconds;

	internal static LawPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a law policy object." );

		var candidate = new LawPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate law policy field." );
			switch ( field.Name )
			{
				case nameof( AnnounceEnactment ):
					if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
						throw new JsonException( "AnnounceEnactment must be a boolean." );
					candidate.AnnounceEnactment = field.Value.GetBoolean();
					break;
				case nameof( MaxActiveLaws ): candidate.MaxActiveLaws = PolicyValidation.Integer( field, 1, 64 ); break;
				case nameof( MaxTextLength ): candidate.MaxTextLength = PolicyValidation.Integer( field, 1, 512 ); break;
				case nameof( ProposalCooldownSeconds ): candidate.ProposalCooldownSeconds = PolicyValidation.Integer( field, 1, 86400 ); break;
				default: throw new JsonException( "Unknown law policy field." );
			}
		}
		return candidate;
	}
}

/// <summary>Game-thread server policy store. Does not change active laws or confer authority.</summary>
internal sealed class LawConfig
{
	internal const string Path = "darkrp/law-policy.json";

	internal LawPolicy Current { get; private set; } = LawPolicy.Defaults;

	// Keep the accepted baseline for the missing-file rule without publishing the preview candidate.
	internal LawConfig ForPreview() => new() { Current = this.Current };

	/// <summary>Replace the full snapshot only after successful validation. Use {} to reset.</summary>
	internal bool TryReload( out string error )
	{
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != LawPolicy.Defaults )
					throw new InvalidOperationException( "Missing law policy file. Use {} to restore defaults." );
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable law policy file." );
			var candidate = LawPolicy.Parse( json );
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
