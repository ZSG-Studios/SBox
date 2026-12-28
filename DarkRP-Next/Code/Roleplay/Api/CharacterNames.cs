using System;
using System.Collections.Generic;

namespace DarkRPNext.Api;

/// <summary>Local character name ideas. Only the host can accept a name for a session.</summary>
public static class CivilianNames
{
	private const int MaxNames = 64;
	private const int MaxInspected = 128;
	private static readonly SortedDictionary<string, Contribution> sources = new( StringComparer.Ordinal );

	/// <summary>On the local game thread, register a snapshot under a unique pack.source ID.
	/// Dispose on unload before reusing the ID. No session name or picker slot is reserved.</summary>
	public static bool TryRegister( string sourceId, IEnumerable<string> names, out IDisposable registration )
	{
		registration = null;
		if ( !AddonMetadata.ValidId( sourceId ) || names is null || sources.ContainsKey( sourceId ) ) return false;

		var candidates = Starters();
		int first = candidates.Count;
		if ( !TryAppend( candidates, names ) || candidates.Count == first ) return false;

		// Enumeration can run addon code, so check the registry again before publishing.
		if ( sources.Count >= MaxNames - first || sources.ContainsKey( sourceId ) ) return false;
		var entry = new Contribution( sourceId, candidates.GetRange( first, candidates.Count - first ) );
		sources.Add( sourceId, entry );
		registration = entry;
		return true;
	}

	private sealed class Contribution( string id, List<string> names ) : IDisposable
	{
		internal readonly List<string> Names = names;

		public void Dispose()
		{
			if ( sources.TryGetValue( id, out var current ) && ReferenceEquals( current, this ) )
				sources.Remove( id );
		}
	}

	/// <summary>Return a fresh local snapshot in starter order, then ordinal source ID and input order.</summary>
	public static IReadOnlyList<string> GetAll() => GetAll( null );

	/// <summary>Filter the current local suggestions in picker order. An empty list means
	/// no local matches. This does not check host policy or name availability.</summary>
	public static IReadOnlyList<string> GetMultipleWordSuggestions()
	{
		var matches = new List<string>();
		foreach ( var name in GetAll() )
		{
			// IsValidLabel already requires a letter on each side of every separator.
			if ( IsValidLabel( name ) && name.Contains( ' ' ) ) matches.Add( name );
		}
		return matches.AsReadOnly();
	}

	/// <summary>Append valid local suggestions in input order, keeping the first spelling.
	/// Inspect at most 128 entries and return at most 64 names including starters.
	/// Null or a failed enumeration leaves the registered snapshot intact.</summary>
	public static IReadOnlyList<string> GetAll( IEnumerable<string> additional )
	{
		var names = Starters();
		if ( sources.Count > 0 )
		{
			var seen = new HashSet<string>( names, StringComparer.OrdinalIgnoreCase );
			foreach ( var entry in sources.Values )
				foreach ( var name in entry.Names )
					if ( seen.Add( name ) )
					{
						names.Add( name );
						if ( names.Count == MaxNames ) return names.AsReadOnly();
					}
		}
		if ( additional is not null && !TryAppend( names, additional ) ) return GetAll();
		return names.AsReadOnly();
	}

	private static bool TryAppend( List<string> names, IEnumerable<string> additional )
	{
		var seen = new HashSet<string>( names, StringComparer.OrdinalIgnoreCase );
		int inspected = 0;
		try
		{
			foreach ( var name in additional )
			{
				if ( IsValidLabel( name ) && seen.Add( name ) ) names.Add( name );
				if ( ++inspected == MaxInspected || names.Count == MaxNames ) break;
			}
		}
		catch ( Exception )
		{
			// An optional source must not leave a partially populated picker.
			return false;
		}
		return true;
	}

	internal static bool IsValidLabel( string name )
	{
		if ( name is null || name.Length is < 3 or > 32 ) return false;
		bool previousLetter = false;
		foreach ( char c in name )
		{
			if ( c is ' ' or '-' or '\'' )
			{
				if ( !previousLetter ) return false;
				previousLetter = false;
				continue;
			}
			// Mirror the host's Latin ranges for suggestions. The host still validates every request.
			if ( c is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z'
				or >= '\u00C0' and <= '\u024F' or >= '\u1E00' and <= '\u1EFF') || !char.IsLetter( c ) )
				return false;
			previousLetter = true;
		}
		return previousLetter && name.IsNormalized();
	}

	private static List<string> Starters() => new()
	{
		"Éloïse Marot", "Malik Rivers", "Anaïs Leclerc", "Theo Okafor",
		"Rosa Delgado", "Luc Bélanger", "Mina Park", "Jules O'Neil",
		"Samira Haddad", "Noé Caron", "Priya Mehta", "Evan Brooks",
		"Camille Roy", "Nico Silva", "Léa Morel", "Andre Tan",
		"Mae Chen", "Jean-Luc Gagnon", "Inès Duarte", "Caleb Singh",
		"Amélie Fortin", "Omar Bell", "Nadia Laurent", "Gabriel Ortiz"
	};
}
