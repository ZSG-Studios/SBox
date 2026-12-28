using System.Text.Json;
using System.Text.Json.Nodes;

namespace DarkRPNext;

/// <summary>
/// One service post on a map: the garage's mechanic, the courier depot's dispatcher, a recipient's door, or a taxi
/// office (a duty site only, no NPC), or a company car's parking bay (van). Business is the service business it belongs to; Title is the NPC's name;
/// Address is the recipient's street address shown in the courier's menu.
/// </summary>
public sealed record ServicePostSpec( string Id, DrnServicePostKind Kind, string Business, string Title, string Address,
	Vector3 Position, float Yaw );

/// <summary>
/// Reads and writes <c>drn_services/posts/&lt;map&gt;.json</c> (read once from <c>darkrp/services/</c>): <c>{ "Posts": [ { "Id", "Kind", "Business", "Title",
/// "Address", "Position": [x, y, z], "Yaw" } ] }</c>. A missing file means the map's built-in posts (<see cref="BuiltIn"/>, none for most maps; admins
/// add more with rp_services_place, which saves them all to the file); a malformed file keeps the last good posts and logs why.
/// </summary>
public static class ServicePosts
{
	public const int MaxPosts = 96;

	/// <summary>Taxi office: a duty site with no NPC.</summary>
	public const DrnServicePostKind Office = DrnServicePostKind.Office;

	/// <summary>Runtime data folder (ruling R-55): <c>drn_services/posts/&lt;map&gt;.json</c>. The old <c>darkrp/services/&lt;map&gt;.json</c> is read once and copied here.</summary>
	internal const string Root = "drn_services/posts", LegacyRoot = "darkrp/services";

	internal static string PathFor( string map ) => $"{Root}/{map}.json";
	internal static string LegacyPathFor( string map ) => $"{LegacyRoot}/{map}.json";

	public static bool ValidId( string id ) => AddonMetadata.ValidId( id );

	/// <summary>The business a post kind belongs to when none is given.</summary>
	public static string DefaultBusiness( DrnServicePostKind kind ) => kind switch
	{
		DrnServicePostKind.Mechanic => "drn.mechanic",
		DrnServicePostKind.Dispatcher or DrnServicePostKind.Recipient => "drn.courier",
		Office => "drn.taxi",
		DrnServicePostKind.Van => "drn.mechanic",
		_ => ""
	};

	public static bool TryKind( string text, out DrnServicePostKind kind )
	{
		kind = text switch
		{
			"mechanic" => DrnServicePostKind.Mechanic,
			"dispatcher" => DrnServicePostKind.Dispatcher,
			"recipient" => DrnServicePostKind.Recipient,
			"office" or "taxi" => Office,
			"van" => DrnServicePostKind.Van,
			_ => 0
		};
		return kind != 0;
	}

	public static string KindText( DrnServicePostKind kind ) => kind switch
	{
		DrnServicePostKind.Mechanic => "mechanic",
		DrnServicePostKind.Dispatcher => "dispatcher",
		DrnServicePostKind.Recipient => "recipient",
		Office => "office",
		DrnServicePostKind.Van => "van",
		_ => "?"
	};

	/// <summary>Parse a posts file. Null and an error for anything malformed; never guesses.</summary>
	public static IReadOnlyList<ServicePostSpec> Parse( string json, out string error )
	{
		error = null;
		try
		{
			if ( JsonNode.Parse( json ) is not JsonObject root ) { error = "expected an object"; return null; }
			if ( root["Posts"] is null ) return Array.Empty<ServicePostSpec>();
			if ( root["Posts"] is not JsonArray array ) { error = "Posts must be an array"; return null; }
			if ( array.Count > MaxPosts ) { error = $"at most {MaxPosts} Posts"; return null; }
			var list = new List<ServicePostSpec>();
			var ids = new HashSet<string>( StringComparer.Ordinal );
			for ( var i = 0; i < array.Count; i++ )
			{
				var post = Read( array[i] as JsonObject, out var why );
				if ( post is null || !ids.Add( post.Id ) ) { error = $"Posts[{i}]: {why ?? "repeated Id"}"; return null; }
				list.Add( post );
			}
			return list;
		}
		catch ( Exception ex ) when ( ex is JsonException or InvalidOperationException or FormatException )
		{
			error = ex.Message;
			return null;
		}
	}

	private static ServicePostSpec Read( JsonObject o, out string error )
	{
		error = "expected an object";
		if ( o is null ) return null;
		var id = o["Id"]?.GetValue<string>();
		if ( !ValidId( id ) ) { error = "Id must look like area.name"; return null; }
		if ( !TryKind( o["Kind"]?.GetValue<string>(), out var kind ) ) { error = "Kind must be mechanic, dispatcher, recipient, office or van"; return null; }
		var business = o["Business"]?.GetValue<string>() ?? DefaultBusiness( kind );
		if ( !BusinessPolicy.ValidId( business ) ) { error = "Business must be a business id such as drn.mechanic"; return null; }
		var title = o["Title"]?.GetValue<string>() ?? "";
		var address = o["Address"]?.GetValue<string>() ?? "";
		if ( !(title.Length == 0 || AddonMetadata.Plain( title, 32 )) || !(address.Length == 0 || AddonMetadata.Plain( address, 48 )) )
		{
			error = "Title is up to 32 and Address up to 48 plain characters";
			return null;
		}
		if ( o["Position"] is not JsonArray p || p.Count != 3 ) { error = "Position must be [x, y, z]"; return null; }
		var position = new Vector3( p[0].GetValue<float>(), p[1].GetValue<float>(), p[2].GetValue<float>() );
		var yaw = o["Yaw"]?.GetValue<float>() ?? 0f;
		if ( !position.IsFinite || !float.IsFinite( yaw ) ) { error = "Position and Yaw must be finite numbers"; return null; }
		error = null;
		return new( id, kind, business, title, address, position, yaw );
	}

	internal static string Write( IEnumerable<ServicePostSpec> posts ) => new JsonObject
	{
		["Posts"] = new JsonArray( posts.Select( p => (JsonNode)new JsonObject
		{
			["Id"] = p.Id,
			["Kind"] = KindText( p.Kind ),
			["Business"] = p.Business,
			["Title"] = p.Title ?? "",
			["Address"] = p.Address ?? "",
			["Position"] = new JsonArray( p.Position.x, p.Position.y, p.Position.z ),
			["Yaw"] = p.Yaw
		} ).ToArray() )
	}.ToJsonString( new JsonSerializerOptions { WriteIndented = true } );

	internal static IReadOnlyList<ServicePostSpec> Load( string map, out string error )
	{
		error = null;
		try
		{
			var path = PathFor( map );
			if ( FileSystem.Data.FileExists( path ) ) return Parse( FileSystem.Data.ReadAllText( path ), out error );
			// Read once from the old folder and copy to drn_services; the old file stays as it was.
			var legacy = LegacyPathFor( map );
			if ( !FileSystem.Data.FileExists( legacy ) ) return BuiltIn( map );
			var posts = Parse( FileSystem.Data.ReadAllText( legacy ), out error );
			if ( posts is null ) return null;
			if ( Save( map, posts, out var why ) ) Log.Info( $"[drn.services] posts for {map} copied from {legacy} to {path}" );
			else Log.Warning( $"[drn.services] posts for {map} not copied to {path}: {why}" );
			return posts;
		}
		catch ( Exception e ) { error = e.Message; return null; }
	}

	/// <summary>
	/// Built-in posts per map, used when the map has neither post file (like Places' DrnNpcPostRules.BuiltIn).
	/// thieves.rpdowntown3t, from Downtown's R1 survey (Docs/Downtown/Sites.md, ad3b2a95): parcel recipients just outside the
	/// surveyed street doors (doors open inward; each stands 90 out and 80 to one side, facing the street), so a courier's
	/// drop is a real person at a real door. R1 found no courier depot or repair yard, so the dispatcher and the mechanic
	/// stand by the garage attendant at the spawn corner (-1450, 900, 0) until Downtown's R9 picks their spots. Both van spots
	/// are Downtown's, measured offline and off the road: the mechanics' van on the paved square north of the corner, the courier's in the alley below it. The taxi office and its two bays are on the west edge of the central square, also measured offline. Every standing spot here is "check" in Sites.md terms.
	/// </summary>
	public static IReadOnlyList<ServicePostSpec> BuiltIn( string map ) => map switch
	{
		"thieves.rpdowntown3t" =>
		[
			Built( "downtown.svc_dispatcher", DrnServicePostKind.Dispatcher, "Dispatcher", "Spawn corner, by the garage", -1330, 900, 0, 90 ),
			Built( "downtown.svc_mechanic", DrnServicePostKind.Mechanic, "Mechanic", "Spawn corner garage", -1570, 900, 0, 90 ),
			Built( "downtown.svc_van", DrnServicePostKind.Van, "Service van", "North of the spawn corner", -728, 2016, 0, 0 ),
			// R-73: the courier company's own van at its depot, by the dispatcher.
			Built( "downtown.svc_courier_van", DrnServicePostKind.Van, "Courier truck", "Courier depot, alley north of the spawn corner", -1032, 1808, 0, 90 ) with { Business = "drn.courier" },
			Built( "downtown.svc_taxi_office", Office, "Taxi office", "Central square, west side", -180, 120, 0, 180 ),
			Built( "downtown.svc_taxi_1", DrnServicePostKind.Van, "Taxi", "Central square, west side", -190, -130, 0, 180 ) with { Business = "drn.taxi" },
			Built( "downtown.svc_taxi_2", DrnServicePostKind.Van, "Taxi", "Central square, west side", -190, 20, 0, 180 ) with { Business = "drn.taxi" },
			Built( "downtown.to_bank", DrnServicePostKind.Recipient, "Ms. Varga", "Bank entrance", 248, -1174, 0, 90 ),
			Built( "downtown.to_hardware", DrnServicePostKind.Recipient, "Mr. Doyle", "Parker Building Materials", -2112, 526, 0, 90 ),
			Built( "downtown.to_corner", DrnServicePostKind.Recipient, "Mrs. Ahmed", "Corner shop", -1064, 534, 0, 90 ),
			Built( "downtown.to_gunshop", DrnServicePostKind.Recipient, "Mr. Kowalski", "Ammonation", -3600, 2474, 0, -90 ),
			Built( "downtown.to_cityhall", DrnServicePostKind.Recipient, "Ms. Laurent", "City Hall steps", 594, -2280, 0, 180 ),
			Built( "downtown.to_clinic", DrnServicePostKind.Recipient, "Dr. Osei", "Clinic entrance", -5864, 1430, 0, 90 ),
			Built( "downtown.to_jobs", DrnServicePostKind.Recipient, "Mr. Brandt", "Jobs office", 392, 1998, 0, 90 )
		],
		_ => Array.Empty<ServicePostSpec>()
	};

	private static ServicePostSpec Built( string id, DrnServicePostKind kind, string title, string address, float x, float y, float z, float yaw ) =>
		new( id, kind, DefaultBusiness( kind ), title, address, new Vector3( x, y, z ), yaw );

	internal static bool Save( string map, IEnumerable<ServicePostSpec> posts, out string error )
	{
		error = null;
		try
		{
			FileSystem.Data.CreateDirectory( Root );
			FileSystem.Data.WriteAllText( PathFor( map ), Write( posts ) );
			return true;
		}
		catch ( Exception e ) { error = e.Message; return false; }
	}
}
