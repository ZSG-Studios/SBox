using System;
using System.Collections.Generic;

namespace DarkRPNext;

// One instance per host roster. The caller verifies the current session before use.
internal sealed class CharacterNames
{
	// Every successful name change replaces the entry, even at the same time or with the same label.
	private sealed record Entry( string Name, double ChangedAt )
	{
		internal Guid Review;
		internal object Admission;
		internal double IssuedAt;
	}

	private readonly Dictionary<Guid, Entry> entries = new();

	internal Guid ReviewClear( Guid session, object admission, double now, bool eligible )
	{
		if ( !entries.TryGetValue( session, out var entry ) || entry.Name is null ) return Guid.Empty;
		entry.Review = Guid.Empty;
		entry.Admission = null;
		if ( !eligible || admission is null || !double.IsFinite( now ) || now < entry.ChangedAt || now + 10 <= now )
			return Guid.Empty;
		entry.IssuedAt = now;
		entry.Admission = admission;
		entry.Review = Guid.NewGuid();
		return entry.Review;
	}

	internal bool MatchesClearReview( Guid session, object admission, Guid version, double now, bool consume = false )
	{
		if ( version == Guid.Empty || !entries.TryGetValue( session, out var entry )
			|| entry.Review != version || !ReferenceEquals( entry.Admission, admission ) ) return false;
		var valid = double.IsFinite( now ) && now >= entry.IssuedAt && now < entry.IssuedAt + 10;
		if ( !valid || consume )
		{
			entry.Review = Guid.Empty;
			entry.Admission = null;
		}
		return valid;
	}

	internal string Get( Guid session ) => entries.TryGetValue( session, out var entry ) ? entry.Name : null;

	internal void Leave( Guid session ) => entries.Remove( session );

	private static bool ValidRequest( Guid session, double now, int cooldownSeconds ) =>
		session != Guid.Empty && double.IsFinite( now ) && now >= 0 && cooldownSeconds >= 0
		&& (cooldownSeconds == 0 || now + cooldownSeconds > now);

	internal int? RemainingSeconds( Guid session, double now, int cooldownSeconds )
	{
		if ( !ValidRequest( session, now, cooldownSeconds ) ) return null;
		if ( !entries.TryGetValue( session, out var current ) ) return 0;
		if ( now < current.ChangedAt ) return null;

		// Clearing a name keeps the same change timestamp until this admission ends.
		var remaining = current.ChangedAt + cooldownSeconds - now;
		if ( !double.IsFinite( remaining ) || remaining > int.MaxValue ) return null;
		return remaining <= 0 ? 0 : (int)Math.Ceiling( remaining );
	}

	internal bool TryOperatorReset( Guid session, string expected )
	{
		if ( session == Guid.Empty || string.IsNullOrEmpty( expected )
			|| !entries.TryGetValue( session, out var current )
			|| !string.Equals( current.Name, expected, StringComparison.Ordinal ) ) return false;

		// Release only the label. The last player change still determines the rename deadline.
		entries[session] = new Entry( null, current.ChangedAt );
		return true;
	}

	internal bool TryClear( Guid session, double now, int cooldownSeconds, out string error )
	{
		error = "Character names are unavailable.";
		if ( !ValidRequest( session, now, cooldownSeconds ) ) return false;

		error = "You have no character name to clear.";
		if ( !entries.TryGetValue( session, out var current ) || current.Name is null ) return false;
		error = "Please wait before changing your character name.";
		if ( now < current.ChangedAt + cooldownSeconds ) return false;

		// Release the name while keeping this session's rename cooldown until Leave.
		entries[session] = new Entry( null, now );
		error = null;
		return true;
	}

	internal enum DraftStatus { Invalid, Unchanged, Taken, Available, NeedsWords }
	internal const string WordRule = "Use at least two words separated by a space.";

	internal DraftStatus CheckDraft( Guid session, string name, bool requireMultipleWords = false )
	{
		if ( session == Guid.Empty || !CharacterNameConfig.ValidLabel( name ) ) return DraftStatus.Invalid;
		if ( requireMultipleWords && !CharacterNameConfig.HasMultipleWords( name ) ) return DraftStatus.NeedsWords;
		if ( string.Equals( Get( session ), name, StringComparison.Ordinal ) ) return DraftStatus.Unchanged;
		foreach ( var pair in entries )
		{
			if ( pair.Key != session && string.Equals( pair.Value.Name, name, StringComparison.OrdinalIgnoreCase ) )
				return DraftStatus.Taken;
		}
		return DraftStatus.Available;
	}

	internal bool TrySet( Guid session, string name, double now, int cooldownSeconds, out string error, bool requireMultipleWords = false )
	{
		error = "Character names are unavailable.";
		if ( !ValidRequest( session, now, cooldownSeconds ) ) return false;

		error = "Use 3–32 Latin letters with optional spaces, hyphens or apostrophes between letters.";
		var status = CheckDraft( session, name, requireMultipleWords );
		if ( status == DraftStatus.NeedsWords )
		{
			error = WordRule;
			return false;
		}
		if ( status == DraftStatus.Invalid ) return false;

		if ( entries.TryGetValue( session, out var current ) )
		{
			error = "Please wait before changing your character name.";
			if ( now < current.ChangedAt + cooldownSeconds ) return false;
		}

		if ( status == DraftStatus.Taken )
		{
			error = "That character name is already taken.";
			return false;
		}

		entries[session] = new Entry( name, now );
		error = null;
		return true;
	}
}
