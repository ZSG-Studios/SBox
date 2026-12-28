using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server-only prices for one map. No ownership, payment or title operations.</summary>
internal sealed class PropertyPrices
{
	private sealed record Snapshot( string Map, IReadOnlyDictionary<string, int?> Rules );
	private Snapshot active;
	private object latestReload;

	/// <summary>
	/// Prices used when the map has no darkrp/property-prices file. thieves.rpdowntown3t: the downtown groups (Downtown,
	/// provisional until the editor survey); one-door fronts 4,000, two or three doors 6,500, the two-floor building 9,000,
	/// the warehouse and garage pairs 12,000.
	/// </summary>
	internal static readonly IReadOnlyDictionary<string, string> BuiltIn = new Dictionary<string, string>( StringComparer.Ordinal )
	{
		["thieves.rpdowntown3t"] = DowntownDefaultPrices()
	};

	private static bool RetiredHatch( string groupId ) => groupId is "downtown.trade_manhole001" or "downtown.trade_manhole002";

	private const string DowntownBuildingPrices = "{ \"downtown.bldg_001\": { \"Price\": 4000 }, \"downtown.bldg_013\": { \"Price\": 6500 }, "
		+ "\"downtown.bldg_033\": { \"Price\": 6500 }, \"downtown.bldg_054\": { \"Price\": 6500 }, \"downtown.bldg_021\": { \"Price\": 9000 }, "
		+ "\"downtown.bldg_p410\": { \"Price\": 12000 }, \"downtown.bldg_p373\": { \"Price\": 12000 } }";

#if SANDBOX
	private static string DowntownDefaultPrices() => DowntownBuildingPrices[..^2] + ", "
			+ string.Join( ", ", DowntownBuildings.TradeGroups.Where( group => !RetiredHatch( group.GroupId ) ).Select( group =>
				$"\"{group.GroupId}\": {{ \"Price\": {DowntownBuildings.TradePrice( group.GroupId )} }}" ) ) + " }";
#else
	private static string DowntownDefaultPrices() => DowntownBuildingPrices;
#endif

	/// <summary>
	/// Resolve a complete map price file against a trusted catalog on the server game thread.
	/// A failed same-map refresh retains its previous rules. Changing maps invalidates them first.
	/// </summary>
	internal bool TryReload( string mapId, IEnumerable<(string MapId, string GroupId)> trustedGroups, out string error )
	{
		// A nested reload during storage or catalog discovery supersedes this attempt.
		var attempt = new object();
		latestReload = attempt;
		var map = RpConfig.NormalizeMapId( mapId );
		if ( active?.Map != map ) active = null;
		if ( map.Length == 0 )
		{
			error = "Invalid property map ID.";
			return false;
		}

		var path = $"darkrp/property-prices/{map}.json";
		const string catalogError = "Check the mounted property catalog for invalid or duplicate groups.";
		error = catalogError;
		if ( trustedGroups is null ) return false;

		// Set the diagnostic before each operation. File and catalog errors may include private data.
		try
		{
			error = $"Cannot read {path}. Check server read access.";
			// No file for the map: use the built-in prices, if any. A file always replaces them completely.
			var json = !FileSystem.Data.FileExists( path ) && BuiltIn.TryGetValue( map, out var builtIn ) ? builtIn : FileSystem.Data.ReadAllText( path );
			if ( json is null ) return false;

			error = $"Invalid {path}. Check JSON, unique group IDs and one positive integer Price or Purchasable false per entry.";
			var rules = PurchasePriceRules.Parse( json, "property group", "pack.group" );

			error = catalogError;
			var bindings = new Dictionary<string, string>( StringComparer.Ordinal );
			foreach ( var group in trustedGroups )
			{
				var groupMap = RpConfig.NormalizeMapId( group.MapId );
				if ( groupMap.Length == 0 || !NamespacedId.IsValid( group.GroupId )
					|| !bindings.TryAdd( group.GroupId, groupMap ) ) return false;
			}

			// Downtown regroups its fitted doors into units, which retires downtown.trade_ ids that operator files still name.
			// Skip those, after their syntax was validated, so one old line cannot stop every door binding. The two ladder
			// hatches are never for sale. Any other unknown group still rejects the file.
			if ( map == "thieves.rpdowntown3t" )
			{
				var retired = rules.Keys.Where( id => RetiredHatch( id )
					|| id.StartsWith( "downtown.trade_", StringComparison.Ordinal ) && !bindings.ContainsKey( id ) ).ToArray();
				var named0 = rules;
				if ( retired.Length > 0 )
				{
					rules = rules.Where( rule => !retired.Contains( rule.Key ) ).ToDictionary( rule => rule.Key, rule => rule.Value, StringComparer.Ordinal );
					var named = retired.Where( id => !RetiredHatch( id ) ).ToArray();
					if ( named.Length > 0 )
						Log.Warning( $"{path}: ignored retired groups {string.Join( ", ", named )}. Update or remove these entries." );
				}
#if SANDBOX
				// A file written before whole buildings names their units: the building costs those units together. A unit
				// blocked in the file blocks the building. A building the file names no unit of stays unsold, as before.
				foreach ( var building in DowntownBuildings.Retired.GroupBy( unit => unit.Building, StringComparer.Ordinal ) )
				{
					if ( rules.ContainsKey( building.Key ) || !bindings.ContainsKey( building.Key )
						|| !building.Any( unit => named0.ContainsKey( unit.Id ) ) ) continue;
					rules[building.Key] = building.Any( unit => named0.TryGetValue( unit.Id, out var blocked ) && blocked is null )
						? null : building.Sum( unit => named0.TryGetValue( unit.Id, out var own ) ? own.Value : unit.Price );
				}
#endif
			}

			error = $"Check that every group in {path}, including blocked groups, belongs to this map.";
			foreach ( var id in rules.Keys )
				if ( !bindings.TryGetValue( id, out var boundMap ) || boundMap != map ) return false;

			if ( !ReferenceEquals( latestReload, attempt ) )
			{
				error = "A newer property price reload superseded this request.";
				return false;
			}

			active = new Snapshot( map, rules );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

	/// <summary>Only an approved exact group on the loaded map can return a positive price.</summary>
	internal bool TryGetPrice( string mapId, string groupId, out int price )
	{
		price = 0;
		var snapshot = active;
		if ( snapshot is null || groupId is null || snapshot.Map != RpConfig.NormalizeMapId( mapId )
			|| (snapshot.Map == "thieves.rpdowntown3t" && RetiredHatch( groupId ))
			|| !snapshot.Rules.TryGetValue( groupId, out var amount ) || amount is null ) return false;

		price = amount.Value;
		return true;
	}
}
