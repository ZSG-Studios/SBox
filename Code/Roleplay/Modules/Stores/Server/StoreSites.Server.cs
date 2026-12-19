using System.Text.Json;
using System.Text.Json.Nodes;

namespace DarkRPNext;

/// <summary>One configured store: stable id, kind, display name, counter position and facing (the clerk stands
/// <see cref="StoreSites.ClerkBehind"/> units behind it), the property group that is its building (optional) and an
/// optional exact product list that replaces the kind's categories, and the shelves staff placed for it.</summary>
public sealed record StoreSiteSpec( string Id, DrnStoreKind Kind, string Title, Vector3 Position, float Yaw,
	string Group, IReadOnlyList<string> Products, IReadOnlyList<StoreShelfSpec> Shelves = null, StoreLotSpec Lot = null, bool MapCounter = false );

/// <summary>A car store's lot: the centre of a row of parking bays (110 × 220 units each, side by side), the direction
/// the bays face (the street) and how many fit. A lot sign stands at its centre; cars bought still go to the garage.</summary>
public sealed record StoreLotSpec( Vector3 Position, float Yaw, int Bays );

/// <summary>A shelf staff placed for a store: the product it shows, where it stands and which way it faces.</summary>
public sealed record StoreShelfSpec( string Product, Vector3 Position, float Yaw );

/// <summary>Store settings for one map, read from <c>darkrp/stores/&lt;map&gt;.json</c>.</summary>
public sealed record StoreMapConfig( bool Enabled, int GraceSeconds, string ClerkPrefab, string CounterModel,
	IReadOnlyList<StoreSiteSpec> Sites, int StaffMaxMarkup = DrnStoreRules.DefaultStaffMaxMarkup,
	IReadOnlyDictionary<string, int> CarPrices = null, bool GunPermit = false,
	int TradeSeconds = StoreSites.DefaultTradeSeconds, int TradeDistance = StoreSites.DefaultTradeDistance,
	IReadOnlyList<string> DisabledProducts = null )
{
	/// <summary>Base prices of the cars car stores sell, by OwnedVehicleModels id. A model without a price isn't sold.</summary>
	public IReadOnlyDictionary<string, int> Cars => CarPrices ?? StoreSites.DefaultCarPrices;

	/// <summary>Product and car ids no store sells on this map, whatever the Shop or CarPrices list.</summary>
	public bool Disabled( string id ) => DisabledProducts is { Count: > 0 } list && list.Contains( id, StringComparer.Ordinal );
}

/// <summary>
/// Reads and writes the per-map store file. A missing file means the built-in list for the map; a malformed file keeps
/// the last good config (or the built-in one) and logs why. Staff site editing (<c>rp_store_*</c>) rewrites the file.
/// </summary>
public static class StoreSites
{
	public const int MaxSites = 48;
	/// <summary>Shelves per store.</summary>
	public const int MaxShelves = 12;
	/// <summary>Sale by trade: how long an offer lasts and how close buyer and seller stand (TradeSeconds, TradeDistance).</summary>
	public const int DefaultTradeSeconds = 60, DefaultTradeDistance = 200;
	public const int MaxDisabled = 256;
	/// <summary>Car base prices used while the store file names none.</summary>
	public static readonly IReadOnlyDictionary<string, int> DefaultCarPrices = new Dictionary<string, int>( StringComparer.Ordinal )
	{
		["drn.buggy"] = 2500
	};
	// The counter model's origin is its back edge on the staff side (front face at +24 toward the customer), so the clerk
	// stands just behind it.
	public const float ClerkBehind = 20f;
	/// <summary>Assets' idle clerk (bbe9ca0): kinematic, no NPC behaviour. Server's DrnBusinessNpc can replace it later.</summary>
	public const string DefaultClerkPrefab = "prefabs/drn/npc/outfit_clerk.prefab";

	/// <summary>Built-in sites per map, used while the map has no store file. Positions come from editor surveys
	/// (Modules/Stores/README.md); staff can add more with rp_store_add.</summary>
	private static readonly Dictionary<string, StoreSiteSpec[]> builtIn = new( StringComparer.Ordinal )
	{
		// Downtown R1 scouting (ad3b2a95, Docs/Downtown/Sites.md): the counter's back edge on the floor, yaw toward the customer.
		// Parker's and the corner shop already have the map's own counter, so ours is only the invisible Use target there.
		["thieves.rpdowntown3t"] = new[]
		{
			new StoreSiteSpec( "downtown.gun_1", DrnStoreKind.Gun, "Ammonation", new Vector3( -3600, 2790, 0 ), -90, "", Array.Empty<string>() ),
			new StoreSiteSpec( "downtown.hardware_1", DrnStoreKind.Hardware, "Parker Building Materials", new Vector3( -1860, 120, 0 ), 180, "",
				Array.Empty<string>(), MapCounter: true ),
			new StoreSiteSpec( "downtown.general_1", DrnStoreKind.General, "Corner Shop", new Vector3( -984, 250, 0 ), 90, "",
				Array.Empty<string>(), MapCounter: true ),
		}
	};

	internal static string PathFor( string map ) => $"darkrp/stores/{map}.json";

	/// <summary>The default config for a map: enabled, 60 s grace, the built-in sites.</summary>
	public static StoreMapConfig Default( string map ) => new( true, DrnStoreRules.DefaultGraceSeconds, DefaultClerkPrefab,
		DrnStoreSite.DefaultCounterModel, map is not null && builtIn.TryGetValue( map, out var list ) ? list : Array.Empty<StoreSiteSpec>() );

	/// <summary>Valid site ids look like product ids: <c>area.name</c>, lower case.</summary>
	public static bool ValidSiteId( string id ) => AddonMetadata.ValidId( id );

	/// <summary>Parse a store file. Returns null and an error for anything malformed; never guesses.</summary>
	public static StoreMapConfig Parse( string json, string map, out string error )
	{
		error = null;
		try
		{
			var root = JsonNode.Parse( json ) as JsonObject;
			if ( root is null ) { error = "expected an object"; return null; }
			var fallback = Default( map );
			var enabled = root["Enabled"] is { } e ? e.GetValue<bool>() : true;
			var grace = root["GraceSeconds"] is { } g ? g.GetValue<int>() : DrnStoreRules.DefaultGraceSeconds;
			if ( grace is < 0 or > 3600 ) { error = "GraceSeconds must be 0-3600"; return null; }
			var prefab = root["ClerkPrefab"] is { } p ? p.GetValue<string>() ?? "" : DefaultClerkPrefab;
			var counter = root["CounterModel"] is { } c ? c.GetValue<string>() ?? "" : DrnStoreSite.DefaultCounterModel;
			var staffMax = root["StaffMaxMarkup"] is { } sm ? sm.GetValue<int>() : DrnStoreRules.DefaultStaffMaxMarkup;
			if ( staffMax is < 0 or > DrnStoreRules.MaxMarkup ) { error = $"StaffMaxMarkup must be 0-{DrnStoreRules.MaxMarkup}"; return null; }
			// Off by default: when on, gun stores sell only to buyers holding Government's "gun" permit.
			var gunPermit = root["GunPermit"] is { } gp && gp.GetValue<bool>();
			var tradeSeconds = root["TradeSeconds"] is { } ts ? ts.GetValue<int>() : DefaultTradeSeconds;
			var tradeDistance = root["TradeDistance"] is { } td ? td.GetValue<int>() : DefaultTradeDistance;
			if ( tradeSeconds is < 10 or > 600 ) { error = "TradeSeconds must be 10-600"; return null; }
			if ( tradeDistance is < 50 or > 600 ) { error = "TradeDistance must be 50-600"; return null; }
			List<string> disabled = null;
			if ( root["DisabledProducts"] is JsonArray off )
			{
				disabled = new List<string>();
				foreach ( var node in off )
				{
					var pid = node?.GetValue<string>();
					if ( !AddonMetadata.ValidId( pid ) || disabled.Count >= MaxDisabled )
					{
						error = $"DisabledProducts is a list of up to {MaxDisabled} product or car ids";
						return null;
					}
					if ( !disabled.Contains( pid ) ) disabled.Add( pid );
				}
			}
			else if ( root["DisabledProducts"] is not null ) { error = "DisabledProducts must be an array"; return null; }
			if ( prefab.Length > 128 || counter.Length > 128 ) { error = "ClerkPrefab and CounterModel are paths up to 128 characters"; return null; }

			IReadOnlyList<StoreSiteSpec> sites = fallback.Sites;
			if ( root["Sites"] is JsonArray array )
			{
				if ( array.Count > MaxSites ) { error = $"at most {MaxSites} Sites"; return null; }
				var list = new List<StoreSiteSpec>();
				var ids = new HashSet<string>( StringComparer.Ordinal );
				for ( var i = 0; i < array.Count; i++ )
				{
					var site = ReadSite( array[i] as JsonObject, out var why );
					if ( site is null || !ids.Add( site.Id ) ) { error = $"Sites[{i}]: {why ?? "repeated Id"}"; return null; }
					list.Add( site );
				}
				sites = list;
			}
			else if ( root["Sites"] is not null ) { error = "Sites must be an array"; return null; }
			Dictionary<string, int> cars = null;
			if ( root["CarPrices"] is JsonObject carNode )
			{
				cars = new Dictionary<string, int>( StringComparer.Ordinal );
				foreach ( var (model, priceNode) in carNode )
				{
					var price = priceNode?.GetValue<int>() ?? 0;
					if ( !AddonMetadata.ValidId( model ) || price is <= 0 or > 10_000_000 || cars.Count >= DrnStoreRules.MaxRows )
					{
						error = $"CarPrices maps up to {DrnStoreRules.MaxRows} car model ids to prices from 1 to 10000000";
						return null;
					}
					cars[model] = price;
				}
			}
			else if ( root["CarPrices"] is not null ) { error = "CarPrices must be an object"; return null; }
			return new StoreMapConfig( enabled, grace, prefab, counter, sites, staffMax, cars, gunPermit, tradeSeconds, tradeDistance, disabled );
		}
		catch ( Exception ex ) when ( ex is JsonException or InvalidOperationException or FormatException )
		{
			error = ex.Message;
			return null;
		}
	}

	internal static StoreSiteSpec ReadSite( JsonObject o, out string error )
	{
		error = "expected an object";
		if ( o is null ) return null;
		var id = o["Id"]?.GetValue<string>();
		error = "Id must look like area.name (lower case)";
		if ( !ValidSiteId( id ) ) return null;
		error = "Kind must be general, gun, hardware, armour or car";
		if ( !TryKind( o["Kind"]?.GetValue<string>(), out var kind ) ) return null;
		var title = o["Title"]?.GetValue<string>() ?? "";
		error = "Title is up to 48 plain characters";
		if ( title.Length > 48 || (title.Length > 0 && !AddonMetadata.Plain( title, 48 )) ) return null;
		error = "Position must be [x, y, z]";
		if ( o["Position"] is not JsonArray pos || pos.Count != 3 ) return null;
		var v = new Vector3( pos[0].GetValue<float>(), pos[1].GetValue<float>(), pos[2].GetValue<float>() );
		if ( !float.IsFinite( v.x ) || !float.IsFinite( v.y ) || !float.IsFinite( v.z ) ) return null;
		var yaw = o["Yaw"] is { } y ? y.GetValue<float>() : 0f;
		error = "Yaw must be a number";
		if ( !float.IsFinite( yaw ) ) return null;
		var group = o["Group"]?.GetValue<string>() ?? "";
		error = "Group must be a property group id";
		if ( group.Length > 0 && !NamespacedId.IsValid( group ) ) return null;
		var products = new List<string>();
		if ( o["Products"] is JsonArray items )
		{
			error = $"Products is up to {DrnStoreRules.MaxRows} unique product ids";
			if ( items.Count > DrnStoreRules.MaxRows ) return null;
			foreach ( var item in items )
			{
				var pid = item?.GetValue<string>();
				if ( !AddonMetadata.ValidId( pid ) || products.Contains( pid ) ) return null;
				products.Add( pid );
			}
		}
		var shelves = new List<StoreShelfSpec>();
		error = $"Shelves is an array of up to {MaxShelves} objects with Product, Position [x, y, z] within {DrnStoreRules.StaffServeDistance} units of the counter, and Yaw";
		if ( o["Shelves"] is JsonArray rows )
		{
			if ( rows.Count > MaxShelves ) return null;
			foreach ( var row in rows )
			{
				if ( row is not JsonObject r || r["Position"] is not JsonArray at || at.Count != 3 ) return null;
				var product = r["Product"]?.GetValue<string>();
				var place = new Vector3( at[0].GetValue<float>(), at[1].GetValue<float>(), at[2].GetValue<float>() );
				var facing = r["Yaw"] is { } f ? f.GetValue<float>() : 0f;
				if ( !AddonMetadata.ValidId( product ) || !float.IsFinite( place.x ) || !float.IsFinite( place.y ) || !float.IsFinite( place.z )
					|| !float.IsFinite( facing ) || !(place.Distance( v ) <= DrnStoreRules.StaffServeDistance) ) return null;
				shelves.Add( new StoreShelfSpec( product, place, facing ) );
			}
		}
		else if ( o["Shelves"] is not null ) return null;
		StoreLotSpec lot = null;
		error = "Lot is an object with Position [x, y, z] within 2000 units of the counter, Yaw and Bays (1-12), on car stores only";
		if ( o["Lot"] is JsonObject lotNode )
		{
			if ( kind != DrnStoreKind.Car || lotNode["Position"] is not JsonArray lp || lp.Count != 3 ) return null;
			var centre = new Vector3( lp[0].GetValue<float>(), lp[1].GetValue<float>(), lp[2].GetValue<float>() );
			var lotYaw = lotNode["Yaw"] is { } ly ? ly.GetValue<float>() : 0f;
			var bays = lotNode["Bays"] is { } lb ? lb.GetValue<int>() : 1;
			if ( !float.IsFinite( centre.x ) || !float.IsFinite( centre.y ) || !float.IsFinite( centre.z ) || !float.IsFinite( lotYaw )
				|| bays is < 1 or > 12 || !(centre.Distance( v ) <= 2000f) ) return null;
			lot = new StoreLotSpec( centre, lotYaw, bays );
		}
		else if ( o["Lot"] is not null ) return null;
		error = "MapCounter must be true or false";
		var mapCounter = o["MapCounter"] is { } mc && mc.GetValue<bool>();
		error = null;
		return new StoreSiteSpec( id, kind, title, v, yaw, group, products, shelves, lot, mapCounter );
	}

	public static bool TryKind( string text, out DrnStoreKind kind )
	{
		kind = default;
		switch ( text?.Trim().ToLowerInvariant() )
		{
			case "general": case "food": kind = DrnStoreKind.General; return true;
			case "gun": case "guns": kind = DrnStoreKind.Gun; return true;
			case "hardware": kind = DrnStoreKind.Hardware; return true;
			case "armour": case "armor": kind = DrnStoreKind.Armour; return true;
			case "car": case "cars": kind = DrnStoreKind.Car; return true;
			default: return false;
		}
	}

	public static string KindKey( DrnStoreKind kind ) => kind switch
	{
		DrnStoreKind.Gun => "gun",
		DrnStoreKind.Hardware => "hardware",
		DrnStoreKind.Armour => "armour",
		DrnStoreKind.Car => "car",
		_ => "general"
	};

	/// <summary>Serialize a config in the same shape <see cref="Parse"/> reads.</summary>
	public static string Write( StoreMapConfig config )
	{
		var sites = new JsonArray();
		foreach ( var s in config.Sites )
		{
			var o = new JsonObject
			{
				["Id"] = s.Id,
				["Kind"] = KindKey( s.Kind ),
				["Title"] = s.Title ?? "",
				["Position"] = new JsonArray( MathF.Round( s.Position.x, 1 ), MathF.Round( s.Position.y, 1 ), MathF.Round( s.Position.z, 1 ) ),
				["Yaw"] = MathF.Round( s.Yaw, 1 ),
			};
			if ( !string.IsNullOrEmpty( s.Group ) ) o["Group"] = s.Group;
			if ( s.MapCounter ) o["MapCounter"] = true;
			if ( s.Products is { Count: > 0 } ) o["Products"] = new JsonArray( s.Products.Select( x => (JsonNode)x ).ToArray() );
			if ( s.Lot is { } lot )
				o["Lot"] = new JsonObject
				{
					["Position"] = new JsonArray( MathF.Round( lot.Position.x, 1 ), MathF.Round( lot.Position.y, 1 ), MathF.Round( lot.Position.z, 1 ) ),
					["Yaw"] = MathF.Round( lot.Yaw, 1 ),
					["Bays"] = lot.Bays,
				};
			if ( s.Shelves is { Count: > 0 } )
				o["Shelves"] = new JsonArray( s.Shelves.Select( x => (JsonNode)new JsonObject
				{
					["Product"] = x.Product,
					["Position"] = new JsonArray( MathF.Round( x.Position.x, 1 ), MathF.Round( x.Position.y, 1 ), MathF.Round( x.Position.z, 1 ) ),
					["Yaw"] = MathF.Round( x.Yaw, 1 ),
				} ).ToArray() );
			sites.Add( o );
		}
		var root = new JsonObject
		{
			["Enabled"] = config.Enabled,
			["GraceSeconds"] = config.GraceSeconds,
			["StaffMaxMarkup"] = config.StaffMaxMarkup,
			["GunPermit"] = config.GunPermit,
			["TradeSeconds"] = config.TradeSeconds,
			["TradeDistance"] = config.TradeDistance,
			["ClerkPrefab"] = config.ClerkPrefab ?? "",
			["CounterModel"] = config.CounterModel ?? "",
			["Sites"] = sites,
		};
		if ( config.DisabledProducts is { Count: > 0 } off )
			root["DisabledProducts"] = new JsonArray( off.OrderBy( x => x, StringComparer.Ordinal ).Select( x => (JsonNode)x ).ToArray() );
		if ( config.CarPrices is { } cars )
		{
			var node = new JsonObject();
			foreach ( var (model, price) in cars.OrderBy( x => x.Key, StringComparer.Ordinal ) ) node[model] = price;
			root["CarPrices"] = node;
		}
		return root.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );
	}

	/// <summary>Host: load the map's store file, or the default when there is none. A bad file returns null.</summary>
	internal static StoreMapConfig Load( string map, out string error )
	{
		error = null;
		var path = PathFor( map );
		try
		{
			if ( !FileSystem.Data.FileExists( path ) ) return Default( map );
			return Parse( FileSystem.Data.ReadAllText( path ) ?? "", map, out error );
		}
		catch ( Exception ex )
		{
			error = ex.Message;
			return null;
		}
	}

	/// <summary>Host: save the map's store file (staff site editing).</summary>
	internal static bool Save( string map, StoreMapConfig config, out string error )
	{
		error = null;
		try
		{
			FileSystem.Data.CreateDirectory( "darkrp/stores" );
			FileSystem.Data.WriteAllText( PathFor( map ), Write( config ) );
			return true;
		}
		catch ( Exception ex )
		{
			error = ex.Message;
			return false;
		}
	}
}
