#nullable enable
namespace DarkRPNext;

/// <summary>Canonical catalog IDs. Storage identity never depends on a door name or scene instance.</summary>
internal readonly record struct PropertyKey( string MapId, string GroupId )
{
	internal bool Valid => ValidMap( MapId ) && GroupId is { Length: <= 65 }
		&& GroupId.Split( '.' ) is [var pack, var group] && Segment( pack ) && Segment( group );

	private static bool Segment( string part ) => part.Length is >= 1 and <= 32
		&& part[0] is >= 'a' and <= 'z'
		&& part.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' );

	private static bool ValidMap( string map )
	{
		if ( string.IsNullOrEmpty( map ) || map.Length > 127 ) return false;
		if ( map.All( c => c is >= '0' and <= '9' ) ) return map[0] != '0' && ulong.TryParse( map, out _ );
		var parts = map.Split( '.' );
		if ( parts.Length != 2 || !parts.All( part => part.Length is >= 2 and <= 63
			&& part.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' ) ) ) return false;
		var org = parts[0];
		return org is not ("con" or "prn" or "aux" or "nul")
			&& !(org.Length == 4 && org[3] is >= '0' and <= '9' && org.Substring( 0, 3 ) is "com" or "lpt");
	}
}

internal readonly record struct PropertyGrant( long Account, PropertyAction Action );

/// <summary>Immutable title and access state for one revision. No connection or staff authority is stored.</summary>
internal sealed class PropertySnapshot
{
	internal PropertyKey Key { get; }
	internal long Revision { get; }
	internal long? Owner { get; }
	internal bool IsWorld { get; }
	internal IReadOnlyList<PropertyGrant> Grants { get; }

	internal PropertySnapshot( PropertyKey key, long revision, long? owner, bool world, IEnumerable<PropertyGrant> grants )
	{
		if ( !key.Valid || revision <= 0 || owner is <= 0 || (world && owner.HasValue) )
			throw new InvalidOperationException( "Invalid property title." );

		var sorted = grants.OrderBy( x => x.Account ).ThenBy( x => x.Action ).ToArray();
		for ( int i = 0; i < sorted.Length; i++ )
		{
			var grant = sorted[i];
			if ( owner is null || grant.Account <= 0 || grant.Account == owner
				|| grant.Action is not (PropertyAction.Use or PropertyAction.Lock)
				|| (i > 0 && sorted[i - 1] == grant) )
				throw new InvalidOperationException( "Invalid property grant." );
		}
		Key = key;
		Revision = revision;
		Owner = owner;
		IsWorld = world;
		Grants = Array.AsReadOnly( sorted );
	}

	/// <summary>Only a transaction-bearing acquisition may advance a vacant title.</summary>
	internal bool Follows( PropertySnapshot? previous, bool acquisition = false )
	{
		if ( acquisition )
			return previous is { Owner: null, IsWorld: false } && previous.Key == Key
				&& previous.Revision == Revision - 1 && Owner.HasValue && Grants.Count == 0;
		// RowVersion distinguishes a first vacancy from legacy owner/world initialization.
		if ( previous is null ) return Revision == 1 && Grants.Count == 0;
		if ( previous.Key != Key || previous.Revision != Revision - 1 || previous.Owner is null || IsWorld ) return false;
		if ( Owner != previous.Owner ) return Grants.Count == 0;
		if ( Math.Abs( Grants.Count - previous.Grants.Count ) != 1 ) return false;
		var changes = previous.Grants.ToHashSet();
		changes.SymmetricExceptWith( Grants );
		return changes.Count == 1;
	}
}
