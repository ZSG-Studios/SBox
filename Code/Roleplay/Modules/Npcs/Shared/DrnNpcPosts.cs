using System.Text.Json.Nodes;

namespace DarkRPNext;

/// <summary>What an NPC post does on Use. Each kind opens an existing screen; the byte values are on the wire.</summary>
public enum DrnNpcPostKind : byte
{
	/// <summary>City greeter at spawn: opens the M menu's City page (directory and map).</summary>
	Greeter = 1,
	/// <summary>Bank teller: opens Banking's ATM screen through the teller's own desk ATM.</summary>
	Teller = 2,
	/// <summary>Job-center clerk: opens the Jobs page (open positions and job changes).</summary>
	JobsClerk = 3,
	/// <summary>Garage attendant: opens the Garage page (stored vehicles). Repairs are Services' mechanic.</summary>
	GarageAttendant = 4,
	// 5 is reserved: the courier dispatcher and the mechanic are Services' own posts (DrnServicePost).
	/// <summary>Permit desk (City Hall, police front desk): opens the City page's Permits tab. Government re-checks every permit action.</summary>
	Permits = 6
}

/// <summary>Why the host refused Use on an NPC post. Byte values are on the wire.</summary>
public enum DrnNpcPostRefusal : byte
{
	None = 0,
	Busy = 1,
	NotAlive = 2,
	/// <summary>Out of reach, or something solid between the player's eye and the NPC.</summary>
	TooFar = 3,
	/// <summary>The post no longer exists.</summary>
	Gone = 4
}

/// <summary>One NPC post: where a business NPC stands, which way it faces, whose it is and what it opens.</summary>
/// <param name="Id">Stable lower-case id, <c>area.name</c> (e.g. <c>downtown.greeter</c>).</param>
/// <param name="Kind">What Use opens.</param>
/// <param name="Position">Floor point in world units.</param>
/// <param name="Yaw">World yaw in degrees, or NaN to face the nearest player spawn.</param>
/// <param name="Business">Business id it stands in for (Business module), empty for the city.</param>
/// <param name="Role">Business role and outfit id (BusinessPolicy NpcOutfit), e.g. <c>teller</c>.</param>
/// <param name="Prefab">Outfit prefab (Assets: <c>prefabs/drn/npc/outfit_&lt;role&gt;.prefab</c>).</param>
/// <param name="Name">Short English name shown in the Use tooltip and the City directory.</param>
public sealed record DrnNpcPostSpec( string Id, DrnNpcPostKind Kind, Vector3 Position, float Yaw, string Business,
	string Role, string Prefab, string Name )
{
	// File-defined tellers keep the standard offset. A built-in can account for a deeper window.
	internal float DeskForward { get; init; } = 70f;
}

/// <summary>
/// Pure rules for NPC posts (no scene access): the built-in posts per map, the post file format
/// (<c>darkrp/npcs/&lt;map&gt;.json</c>, read by the host), what each kind opens, and the reach used by the host check.
/// </summary>
public static class DrnNpcPostRules
{
	/// <summary>Farthest the player's eye may be from the NPC's chest, in world units.</summary>
	public const float UseDistance = 160f;

	/// <summary>Height of the point the host traces to, above the NPC's feet.</summary>
	public const float ChestHeight = 48f;

	/// <summary>A second sight height, for a counter or window rail that hides the chest.</summary>
	public const float FaceHeight = 64f;

	/// <summary>
	/// Sideways steps from the NPC's middle that the sight test also traces to, as seen by the player. One centre line
	/// is not enough behind window bars (the bank teller): chest and face share it, so a bar in line hides both.
	/// </summary>
	public static readonly float[] SightOffsets = { 0f, -6f, 6f, -10f, 10f };

	/// <summary>Most posts one map may have.</summary>
	public const int MaxPosts = 64;

	/// <summary>Seconds between two Use requests from one player.</summary>
	public const double RequestInterval = 0.4;

	/// <summary>Tag on every spawned post NPC (never saved, removed when its post goes).</summary>
	public const string Tag = "drn_npc_post";

	/// <summary>Default outfit prefab for a role. The permit desk has its own role but wears the greeter's outfit.</summary>
	public static string PrefabFor( string role ) => $"prefabs/drn/npc/outfit_{(role == "permits" ? "greeter" : role)}.prefab";

	/// <summary>The M-menu rail id a kind opens (the M menu's rail ids, DrnMenu.PageIds), or null for the teller (ATM screen).</summary>
	public static string Page( DrnNpcPostKind kind ) => kind switch
	{
		DrnNpcPostKind.Greeter => "city",
		DrnNpcPostKind.JobsClerk => "jobs",
		DrnNpcPostKind.GarageAttendant => "garage",
		DrnNpcPostKind.Permits => "city",
		_ => null
	};

	/// <summary>Default role (outfit) for a kind.</summary>
	public static string DefaultRole( DrnNpcPostKind kind ) => kind switch
	{
		DrnNpcPostKind.Greeter => "greeter",
		DrnNpcPostKind.Teller => "teller",
		DrnNpcPostKind.JobsClerk => "clerk",
		DrnNpcPostKind.GarageAttendant => "mechanic",
		DrnNpcPostKind.Permits => "permits",
		_ => "clerk"
	};

	/// <summary>Default English name for a kind.</summary>
	public static string DefaultName( DrnNpcPostKind kind ) => kind switch
	{
		DrnNpcPostKind.Greeter => "City greeter",
		DrnNpcPostKind.Teller => "Bank teller",
		DrnNpcPostKind.JobsClerk => "Job center clerk",
		DrnNpcPostKind.GarageAttendant => "Garage attendant",
		DrnNpcPostKind.Permits => "City Hall desk",
		_ => "City staff"
	};

	/// <summary>One-line hint under the name in the Use tooltip.</summary>
	public static string Hint( DrnNpcPostKind kind ) => kind switch
	{
		DrnNpcPostKind.Greeter => "Find places in the city",
		DrnNpcPostKind.Teller => "Deposit, withdraw or transfer",
		DrnNpcPostKind.JobsClerk => "Browse jobs and open positions",
		DrnNpcPostKind.GarageAttendant => "Your vehicles",
		DrnNpcPostKind.Permits => "Permits and licences",
		_ => ""
	};

	/// <summary>Material icon for the Use tooltip.</summary>
	public static string Icon( DrnNpcPostKind kind ) => kind switch
	{
		DrnNpcPostKind.Greeter => "waving_hand",
		DrnNpcPostKind.Teller => "account_balance",
		DrnNpcPostKind.JobsClerk => "work",
		DrnNpcPostKind.GarageAttendant => "garage",
		DrnNpcPostKind.Permits => "badge",
		_ => "person"
	};

	public static bool ValidKind( byte value ) => value is (>= 1 and <= 4) or 6;

	/// <summary>Valid post ids: lower-case <c>area.name</c>, letters, digits, '_' and '-', up to 64 characters.</summary>
	public static bool ValidId( string id )
	{
		if ( string.IsNullOrEmpty( id ) || id.Length > 64 ) return false;
		var dot = id.IndexOf( '.' );
		if ( dot <= 0 || dot == id.Length - 1 || id.IndexOf( '.', dot + 1 ) >= 0 ) return false;
		foreach ( var c in id )
			if ( !(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-') ) return false;
		return true;
	}

	private static bool ValidWord( string s, int max ) =>
		s is not null && s.Length <= max && s.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.' );

	private static bool ValidPrefab( string s ) =>
		!string.IsNullOrEmpty( s ) && s.Length <= 128 && s.EndsWith( ".prefab", StringComparison.Ordinal )
		&& !s.Contains( ".." ) && s.All( c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.' or '/' );

	private static bool ValidName( string s ) =>
		!string.IsNullOrWhiteSpace( s ) && s.Length <= 32 && s.All( c => !char.IsControl( c ) );

	/// <summary>
	/// Built-in posts per map, used when the map has no post file. thieves.rpdowntown3t: the greeter at the old City
	/// guide point and the garage attendant at the old Garage point (kept by Downtown's survey); the teller behind the bank's
	/// left teller window (between two of its bars, so Use and the name plate are not blocked), the job-center clerk in the jobs office and the City Hall permits desk in its lobby, at the
	/// positions in Docs/Downtown/Sites.md (R1 and accept130). The police front desk stands inside the courthouse (its
	/// steps are custody release points); it was placed from the saved collision mesh and still needs one look in game.
	/// The courier dispatcher and mechanic are Services' posts.
	/// </summary>
	public static IReadOnlyList<DrnNpcPostSpec> BuiltIn( string map ) => map switch
	{
		"thieves.rpdowntown3t" =>
		[
			Make( "downtown.greeter", DrnNpcPostKind.Greeter, new Vector3( -1620, 1180, 32 ), "drn.cityhall" ),
			Make( "downtown.jobcenter", DrnNpcPostKind.JobsClerk, new Vector3( 420, 1700, 0 ), "drn.cityhall", 90f ),
			Make( "downtown.garage", DrnNpcPostKind.GarageAttendant, new Vector3( -1450, 900, 0 ), "" ),
			Make( "downtown.bank", DrnNpcPostKind.Teller, new Vector3( 381.5f, -2186, 0 ), "", 90f ) with { DeskForward = 96f },
			Make( "downtown.cityhall_desk", DrnNpcPostKind.Permits, new Vector3( 800, -2202, 0 ), "drn.cityhall", 180f ),
			// In the courthouse's wide hall, back to the east wall, well inside the entrance and away from the cells.
			Make( "downtown.police_desk", DrnNpcPostKind.Permits, new Vector3( -660, -1590, 16 ), "drn.police", 180f )
				with { Role = "police_officer", Prefab = PrefabFor( "police_officer" ), Name = "Police front desk" }
		],
		_ => Array.Empty<DrnNpcPostSpec>()
	};

	private static DrnNpcPostSpec Make( string id, DrnNpcPostKind kind, Vector3 at, string business, float yaw = float.NaN )
	{
		var role = DefaultRole( kind );
		return new DrnNpcPostSpec( id, kind, at, yaw, business, role, PrefabFor( role ), DefaultName( kind ) );
	}

	/// <summary>
	/// Parse a post file: <c>{ "Posts": [ { "Id", "Kind", "Position": [x,y,z], "Yaw"?, "Business"?, "Role"?,
	/// "Prefab"?, "Name"? } ] }</c>. Kind is greeter, teller, jobs, garage or permits. Returns null and an error for
	/// anything malformed or duplicated; never guesses.
	/// </summary>
	public static IReadOnlyList<DrnNpcPostSpec> Parse( string json, out string error )
	{
		error = null;
		try
		{
			if ( JsonNode.Parse( json ?? "" ) is not JsonObject root ) { error = "expected an object"; return null; }
			if ( root["Posts"] is not JsonArray posts ) { error = "Posts must be an array"; return null; }
			if ( posts.Count > MaxPosts ) { error = $"at most {MaxPosts} posts"; return null; }
			var list = new List<DrnNpcPostSpec>();
			var ids = new HashSet<string>( StringComparer.Ordinal );
			for ( var i = 0; i < posts.Count; i++ )
			{
				if ( posts[i] is not JsonObject p ) { error = $"post {i}: expected an object"; return null; }
				var id = p["Id"]?.GetValue<string>();
				if ( !ValidId( id ) ) { error = $"post {i}: Id must look like area.name"; return null; }
				if ( !ids.Add( id ) ) { error = $"post {id}: duplicate Id"; return null; }
				DrnNpcPostKind? kind = p["Kind"]?.GetValue<string>() switch
				{
					"greeter" => DrnNpcPostKind.Greeter,
					"teller" => DrnNpcPostKind.Teller,
					"jobs" => DrnNpcPostKind.JobsClerk,
					"garage" => DrnNpcPostKind.GarageAttendant,
					"permits" => DrnNpcPostKind.Permits,
					_ => null
				};
				if ( kind is not { } k ) { error = $"post {id}: Kind must be greeter, teller, jobs, garage or permits"; return null; }
				if ( p["Position"] is not JsonArray pos || pos.Count != 3 ) { error = $"post {id}: Position must be [x, y, z]"; return null; }
				var at = new Vector3( pos[0]!.GetValue<float>(), pos[1]!.GetValue<float>(), pos[2]!.GetValue<float>() );
				if ( !float.IsFinite( at.x ) || !float.IsFinite( at.y ) || !float.IsFinite( at.z ) || at.Length > 65536f )
				{ error = $"post {id}: Position out of range"; return null; }
				var yaw = p["Yaw"] is { } y ? y.GetValue<float>() : float.NaN;
				if ( float.IsInfinity( yaw ) || (float.IsFinite( yaw ) && Math.Abs( yaw ) > 360f ) )
				{ error = $"post {id}: Yaw must be -360..360 or left out"; return null; }
				var business = p["Business"]?.GetValue<string>() ?? "";
				if ( !ValidWord( business, 64 ) ) { error = $"post {id}: Business must be a lower-case id"; return null; }
				var role = p["Role"]?.GetValue<string>() ?? DefaultRole( k );
				if ( role.Length == 0 || !ValidWord( role, 32 ) ) { error = $"post {id}: Role must be a lower-case id"; return null; }
				var prefab = p["Prefab"]?.GetValue<string>() ?? PrefabFor( role );
				if ( !ValidPrefab( prefab ) ) { error = $"post {id}: Prefab must be a lower-case .prefab path"; return null; }
				var name = p["Name"]?.GetValue<string>() ?? DefaultName( k );
				if ( !ValidName( name ) ) { error = $"post {id}: Name must be 1-32 printable characters"; return null; }
				list.Add( new DrnNpcPostSpec( id, k, at, yaw, business, role, prefab, name.Trim() ) );
			}
			return list;
		}
		catch ( Exception e ) when ( e is System.Text.Json.JsonException or InvalidOperationException or FormatException )
		{
			error = e.Message;
			return null;
		}
	}

	/// <summary>Host reach check: in range of the NPC's chest. Line of sight is traced separately by the host.</summary>
	public static bool InReach( Vector3 eye, Vector3 npcFeet ) =>
		eye.DistanceSquared( npcFeet + Vector3.Up * ChestHeight ) <= UseDistance * UseDistance;
}
