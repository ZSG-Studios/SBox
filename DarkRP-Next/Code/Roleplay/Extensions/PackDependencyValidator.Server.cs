#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

/// <summary>Internal candidate data only. Dependencies name direct prerequisites.</summary>
internal readonly record struct PackDependencyRecord( int SchemaVersion, string PackId, IReadOnlyList<string> Dependencies );

internal static class PackDependencyValidator
{
	internal const int MaxPacks = 128;
	internal const int MaxEdges = 1024;

	/// <summary>Return detached IDs, prerequisites first, with ordinal ties. Never activate a partial plan.</summary>
	internal static bool TryOrder( IEnumerable<PackDependencyRecord> records,
		out IReadOnlyList<string> order, out string error )
	{
		order = Array.Empty<string>();
		if ( records is null ) return Fail( "Missing pack records.", out error );

		var packs = records.Take( MaxPacks + 1 ).ToList();
		if ( packs.Count > MaxPacks ) return Fail( $"Pack count exceeds {MaxPacks}.", out error );
		if ( packs.Any( pack => !AddonMetadata.ValidId( pack.PackId ) ) ) return Fail( "Invalid pack ID.", out error );
		packs.Sort( ( a, b ) => string.CompareOrdinal( a.PackId, b.PackId ) );

		var dependents = new Dictionary<string, List<string>>( StringComparer.Ordinal );
		foreach ( var pack in packs )
		{
			if ( !dependents.TryAdd( pack.PackId, new() ) ) return Fail( $"Duplicate pack ID {pack.PackId}.", out error );
		}

		var pending = new Dictionary<string, int>( StringComparer.Ordinal );
		var ready = new SortedSet<string>( StringComparer.Ordinal );
		int remaining = MaxEdges;
		foreach ( var pack in packs )
		{
			var id = pack.PackId;
			if ( pack.SchemaVersion != 1 ) return Fail( $"Unsupported schema for {id}. Expected version 1.", out error );
			if ( pack.Dependencies is null ) return Fail( $"Missing dependency list for {id}.", out error );

			int count = pack.Dependencies.Count;
			if ( count < 0 || count > remaining ) return Fail( $"Dependency count exceeds {MaxEdges}.", out error );
			remaining -= count;

			var dependencies = new List<string>( count );
			for ( int i = 0; i < count; i++ )
			{
				var dependency = pack.Dependencies[i];
				if ( !AddonMetadata.ValidId( dependency ) ) return Fail( $"Invalid dependency ID for {id}.", out error );
				dependencies.Add( dependency );
			}

			dependencies.Sort( StringComparer.Ordinal );
			string previous = null;
			foreach ( var dependency in dependencies )
			{
				if ( dependency == previous ) return Fail( $"Duplicate dependency {dependency} for {id}.", out error );
				if ( dependency == id ) return Fail( $"Pack {id} depends on itself.", out error );
				if ( !dependents.TryGetValue( dependency, out var consumers ) ) return Fail( $"Missing dependency {dependency} for {id}.", out error );
				consumers.Add( id );
				previous = dependency;
			}

			pending.Add( id, count );
			if ( count == 0 ) ready.Add( id );
		}

		var result = new List<string>( packs.Count );
		while ( ready.Count > 0 )
		{
			var id = ready.Min;
			ready.Remove( id );
			result.Add( id );
			foreach ( var consumer in dependents[id] )
				if ( --pending[consumer] == 0 ) ready.Add( consumer );
		}

		if ( result.Count != packs.Count )
		{
			var blocked = packs.First( pack => pending[pack.PackId] > 0 );
			error = $"Dependency cycle blocks {blocked.PackId}.";
			return false;
		}

		order = result.AsReadOnly();
		error = null;
		return true;
	}

	private static bool Fail( string diagnostic, out string error )
	{
		error = diagnostic;
		return false;
	}
}
#endif
