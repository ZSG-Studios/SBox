using System.Text.Json.Nodes;
using DarkRPNext;

namespace DarkRPNext;

/// <summary>
/// Host-only API for addons to add store sites at runtime (Addons wraps it as <c>Rp.Stores</c>). An addon site is never
/// written to the store file. It is validated exactly like a file site; a site in the map's store file with the same id
/// wins; the map's site cap (<see cref="StoreSites.MaxSites"/>) counts file sites first; and nothing spawns while stores
/// are off for the map. Register or unregister respawns the map's stores on the next store tick.
/// </summary>
public static class DrnStoresApi
{
	private static readonly Dictionary<string, (StoreSiteSpec Spec, string Addon)> sites = new( StringComparer.Ordinal );

	/// <summary>Bumped on the host whenever the registered list changes; GameManager respawns its stores when it moves.</summary>
	internal static int Version { get; private set; }

	/// <summary>Addon sites, ordered by id.</summary>
	internal static IReadOnlyList<StoreSiteSpec> Sites => sites.Values.Select( x => x.Spec ).OrderBy( x => x.Id, StringComparer.Ordinal ).ToList();

	/// <summary>Adds or replaces the addon store site <paramref name="id"/> (an area.name id). Products narrows what it sells
	/// (empty: everything its kind sells). Returns null when accepted, else why not.</summary>
	public static string RegisterSite( string addonId, string id, DrnStoreKind kind, string title, Vector3 position, float yaw,
		IReadOnlyList<string> products = null )
	{
		if ( !Networking.IsHost ) return "Stores are registered on the host only.";
		if ( !AddonMetadata.ValidId( addonId ) ) return "addonId must be an area.name id.";
		var node = new JsonObject
		{
			["Id"] = id,
			["Kind"] = StoreSites.KindKey( kind ),
			["Title"] = title ?? "",
			["Position"] = new JsonArray( position.x, position.y, position.z ),
			["Yaw"] = yaw,
		};
		if ( products is { Count: > 0 } ) node["Products"] = new JsonArray( products.Select( x => (JsonNode)x ).ToArray() );
		StoreSiteSpec spec;
		string error;
		try { spec = StoreSites.ReadSite( node, out error ); }
		catch ( Exception ex ) { spec = null; error = ex.Message; }
		if ( spec is null ) return error ?? "The site is not valid.";
		if ( !sites.ContainsKey( id ) && sites.Count >= StoreSites.MaxSites ) return $"At most {StoreSites.MaxSites} addon stores.";
		sites[id] = (spec, addonId);
		Version++;
		return null;
	}

	/// <summary>Removes addon store site <paramref name="id"/>. False when no addon registered it.</summary>
	public static bool UnregisterSite( string id )
	{
		if ( !Networking.IsHost || id is null || !sites.Remove( id ) ) return false;
		Version++;
		return true;
	}

	/// <summary>Removes every site <paramref name="addonId"/> registered (for an addon unloading). Returns how many.</summary>
	public static int UnregisterAddon( string addonId )
	{
		if ( !Networking.IsHost ) return 0;
		var ids = sites.Where( x => x.Value.Addon == addonId ).Select( x => x.Key ).ToList();
		foreach ( var id in ids ) sites.Remove( id );
		if ( ids.Count > 0 ) Version++;
		return ids.Count;
	}
}
