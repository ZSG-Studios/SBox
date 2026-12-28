using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server-only rules for roleplay display names and plain chat text.</summary>
internal sealed class RoleplayChatPolicy
{
	internal static RoleplayChatPolicy Defaults { get; } = new();

	private RoleplayChatPolicy() { }

	internal int MinNameLength { get; private set; } = 3;
	internal int MaxNameLength { get; private set; } = 32;
	internal int MaxMessageLength { get; private set; } = 256;
	internal int MaxChatPauseMinutes { get; private set; } = 60;

	internal int ProximityRange { get; private set; } = 600;
	internal int TeamRange { get; private set; }
	internal int WhisperRange { get; private set; }
	internal int YellRange { get; private set; }
	internal int YellCooldownSeconds { get; private set; } = 10;
	internal bool AllowAsides { get; private set; }
	internal int AsideReceptionSeconds { get; private set; }
	internal bool AllowLocalActions { get; private set; }
	internal bool AllowSceneDescriptions { get; private set; }
	internal int MessageCooldownMilliseconds { get; private set; } = 1000;

	/// <summary>Compare a server-measured distance in world units, inclusive of the boundary.</summary>
	internal bool InRange( double distance ) => distance >= 0 && distance <= ProximityRange;

	/// <summary>Compare elapsed server time since the last accepted message in milliseconds.</summary>
	internal bool CooldownElapsed( double elapsedMilliseconds ) =>
		double.IsFinite( elapsedMilliseconds ) && elapsedMilliseconds >= MessageCooldownMilliseconds;

	/// <summary>Check the exact proposed name. Lengths use UTF-16 code units.</summary>
	internal bool IsValidName( string text )
	{
		if ( !PolicyValidation.Plain( text, MinNameLength, MaxNameLength ) || text.Contains( "  " ) ) return false;
		for ( int i = 0; i < text.Length; i++ )
			if ( char.IsLetter( text, i ) ) return true;
		return false;
	}

	/// <summary>Check one plain line without trimming or silently truncating the sender's text.</summary>
	internal bool IsValidMessage( string text ) => PolicyValidation.Plain( text, 1, MaxMessageLength );

	private static bool ReadBoolean( JsonProperty field )
	{
		if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
			throw new JsonException( $"{field.Name} must be a boolean." );
		return field.Value.GetBoolean();
	}

	internal static RoleplayChatPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a roleplay chat policy object." );

		var candidate = new RoleplayChatPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException( "Duplicate chat policy field." );
			switch ( field.Name )
			{
				case nameof( MinNameLength ): candidate.MinNameLength = PolicyValidation.Integer( field, 1, 64 ); break;
				case nameof( MaxNameLength ): candidate.MaxNameLength = PolicyValidation.Integer( field, 1, 64 ); break;
				case nameof( MaxMessageLength ): candidate.MaxMessageLength = PolicyValidation.Integer( field, 1, 512 ); break;
				case nameof( MaxChatPauseMinutes ): candidate.MaxChatPauseMinutes = PolicyValidation.Integer( field, 1, 60 ); break;
				case nameof( ProximityRange ): candidate.ProximityRange = PolicyValidation.Integer( field, 1, 5000 ); break;
				case nameof( TeamRange ): candidate.TeamRange = PolicyValidation.Integer( field, 0, 5000 ); break;
				case nameof( WhisperRange ): candidate.WhisperRange = PolicyValidation.Integer( field, 0, 5000 ); break;
				case nameof( YellRange ): candidate.YellRange = PolicyValidation.Integer( field, 0, 5000 ); break;
				case nameof( YellCooldownSeconds ): candidate.YellCooldownSeconds = PolicyValidation.Integer( field, 1, 120 ); break;
				case nameof( AsideReceptionSeconds ):
					candidate.AsideReceptionSeconds = PolicyValidation.Integer( field, 0, 3600 );
					if ( candidate.AsideReceptionSeconds is > 0 and < 30 )
						throw new JsonException( "AsideReceptionSeconds must be zero or 30 to 3600." );
					break;
				case nameof( AllowAsides ): candidate.AllowAsides = ReadBoolean( field ); break;
				case nameof( AllowLocalActions ): candidate.AllowLocalActions = ReadBoolean( field ); break;
				case nameof( AllowSceneDescriptions ): candidate.AllowSceneDescriptions = ReadBoolean( field ); break;
				case nameof( MessageCooldownMilliseconds ): candidate.MessageCooldownMilliseconds = PolicyValidation.Integer( field, 100, 60000 ); break;

				default: throw new JsonException( "Unknown chat policy field." );
			}
		}
		if ( candidate.MinNameLength > candidate.MaxNameLength )
			throw new JsonException( "MinNameLength cannot exceed MaxNameLength." );
		if ( candidate.WhisperRange > candidate.ProximityRange )
			throw new JsonException( "WhisperRange cannot exceed ProximityRange." );
		if ( candidate.YellRange != 0 && candidate.YellRange <= candidate.ProximityRange )
			throw new JsonException( "YellRange must be zero or greater than ProximityRange." );
		if ( candidate.AsideReceptionSeconds > 0 && !candidate.AllowAsides )
			throw new JsonException( "Timed reception requires AllowAsides." );
		return candidate;
	}
}

/// <summary>Dedicated operator timeouts. Only a fully validated file replaces the last accepted list.</summary>
internal sealed class ChatTimeoutConfig
{
	internal const string Path = "darkrp/chat-timeouts.json";
	private const int MaxEntries = 1024;
	private Dictionary<long, DateTimeOffset> expiries;
	private readonly Dictionary<long, DateTimeOffset> temporary = new();

	internal enum FileState { NotLoaded, Absent, Loaded, Failed, Retained }
	internal FileState SnapshotState { get; private set; }

	internal (DateTimeOffset? File, DateTimeOffset? Temporary, DateTimeOffset? Effective) Inspect( long account, DateTimeOffset now )
	{
		DateTimeOffset? file = expiries is not null && expiries.TryGetValue( account, out var expiry ) && expiry > now ? expiry : null;
		DateTimeOffset? local = temporary.TryGetValue( account, out var pause ) && pause > now ? pause : null;
		return (file, local, file is null || local > file ? local : file);
	}

	internal DateTimeOffset? ActiveUntil( long account, DateTimeOffset now ) => Inspect( account, now ).Effective;

	internal bool IsTimedOut( long account, DateTimeOffset now ) => ActiveUntil( account, now ).HasValue;

	// Prune only on operator edits. Recipient filters stay read-only and constant time.
	private void PruneTemporary( DateTimeOffset now )
	{
		List<long> expired = null;
		foreach ( var pair in temporary )
			if ( pair.Value <= now ) (expired ??= new List<long>()).Add( pair.Key );
		if ( expired is not null )
			foreach ( var key in expired ) temporary.Remove( key );
	}

	internal bool TryPause( long account, int minutes, DateTimeOffset now )
	{
		if ( minutes is < 1 or > 60 ) return false;
		PruneTemporary( now );
		var deadline = now.AddMinutes( minutes );
		if ( temporary.TryGetValue( account, out var prior ) )
		{
			if ( prior >= deadline ) return true;
		}
		else if ( temporary.Count >= MaxEntries ) return false;
		temporary[account] = deadline;
		return true;
	}

	internal bool TryShorten( long account, int minutes, DateTimeOffset now )
	{
		if ( minutes is < 1 or > 60 || !temporary.TryGetValue( account, out var prior ) || prior <= now ) return false;
		if ( prior - now <= TimeSpan.FromMinutes( minutes ) ) return false;
		temporary[account] = now.AddMinutes( minutes );
		return true;
	}

	internal bool Resume( long account, DateTimeOffset now )
	{
		PruneTemporary( now );
		return temporary.Remove( account );
	}

	internal bool TryReload( out string error )
	{
		var loaded = TryLoadFile( out error );
		SnapshotState = loaded
			? expiries is null ? FileState.Absent : FileState.Loaded
			: expiries is null ? FileState.Failed : FileState.Retained;
		return loaded;
	}

	internal string Preview( DateTimeOffset now )
	{
		Dictionary<long, DateTimeOffset> candidate;
		try { candidate = ReadCandidate(); }
		catch ( JsonException ) { return $"Invalid {Path}. Check unique individual account IDs, UTC expiries and limits. No changes applied."; }
		catch ( Exception ) { return $"Cannot read {Path}. No changes applied."; }
		if ( candidate is null )
			return expiries is null ? $"Missing {Path}. No file timeouts would apply."
				: $"Missing {Path}. Reload would retain the accepted list. Use {{}} to clear.";

		var added = 0;
		var changed = 0;
		var removed = 0;
		var expired = 0;
		foreach ( var (account, deadline) in candidate )
		{
			if ( deadline <= now ) expired++;
			else if ( expiries is null || !expiries.TryGetValue( account, out var prior ) || prior <= now ) added++;
			else if ( deadline != prior ) changed++;
		}
		if ( expiries is not null )
			foreach ( var (account, prior) in expiries )
				if ( prior > now && (!candidate.TryGetValue( account, out var deadline ) || deadline <= now) ) removed++;

		return $"Active file timeouts · Added = {added} · Changed = {changed} · Removed = {removed}"
			+ $" · Expired in candidate = {expired}. Temporary pauses excluded. No changes applied.";
	}

	private static Dictionary<long, DateTimeOffset> ReadCandidate()
	{
		var data = FileSystem.Data;
		if ( !data.FileExists( Path ) ) return null;
		var json = data.ReadAllText( Path ) ?? throw new InvalidOperationException();
		if ( json.Length > 65_536 ) throw new JsonException();
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object ) throw new JsonException();
		var candidate = new Dictionary<long, DateTimeOffset>();
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( candidate.Count >= MaxEntries || field.Value.ValueKind != JsonValueKind.String ) throw new JsonException();
			var account = ModerationRoles.ReadIndividualAccount( field.Name );
			var text = field.Value.GetString();
			if ( text.Length != 20 || text[10] != 'T' || text[19] != 'Z'
				|| !field.Value.TryGetDateTimeOffset( out var expiry ) || !candidate.TryAdd( account, expiry ) ) throw new JsonException();
		}
		return candidate;
	}

	private bool TryLoadFile( out string error )
	{
		error = $"Cannot load {Path}. Check file access, unique individual account IDs and UTC expiries. Use {{}} to clear.";
		try
		{
			var candidate = ReadCandidate();
			if ( candidate is null && expiries is not null ) return false;
			expiries = candidate;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			// Never log account keys or exception text from this private file.
			return false;
		}
	}
}

/// <summary>Game-thread policy store. No transport, player data, timers or disk writes.</summary>
internal sealed class RoleplayChatConfig
{
	internal const string Path = "darkrp/roleplay-chat.json";

	/// <summary>Always usable, including before the first successful load.</summary>
	internal RoleplayChatPolicy Current { get; private set; } = RoleplayChatPolicy.Defaults;

	/// <summary>Validate a fresh candidate. A failed read or validation never replaces Current.</summary>
	internal bool TryReload( out string error )
	{
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != RoleplayChatPolicy.Defaults )
					throw new InvalidOperationException( "Missing policy file. Use {} to restore defaults." );
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable policy file." );
			var candidate = RoleplayChatPolicy.Parse( json );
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
