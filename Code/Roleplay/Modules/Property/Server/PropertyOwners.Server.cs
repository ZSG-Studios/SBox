#if SERVER
namespace DarkRPNext;

internal sealed partial class PropertyTitleLookup
{
	/// <summary>
	/// Owner SteamID64 of a group bound on this map; 0 when no player owns it (vacant or city property). False when the
	/// group is not bound here, has no title yet, or titles are unavailable. A read only: never authority to act.
	/// </summary>
	internal bool TryGetOwner( string mapId, string groupId, out long owner )
	{
		owner = 0;
		if ( !Available || string.IsNullOrEmpty( mapId ) || PropertyBindings.Get( Scene ) is not { } bindings ) return false;
		var key = new PropertyKey( mapId.Trim().ToLowerInvariant(), groupId );
		if ( !key.Valid || !bindings.IsBound( key ) || journal.Find( key ) is not { } title ) return false;
		owner = title.Owner ?? 0;
		return true;
	}
}
#endif
