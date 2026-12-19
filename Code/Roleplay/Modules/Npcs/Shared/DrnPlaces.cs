namespace DarkRPNext;

/// <summary>
/// One NPC post for the City page's directory and map (Docs/Places.md). Businesses come from Business's directory
/// (<c>GameManager.RequestBusinessDirectory</c>); this adds the city's own NPC posts that are places in their own right
/// (greeter, bank teller, job center, garage). Join on <see cref="Business"/> for the owner: empty means the city.
/// </summary>
/// <param name="PostId">Stable post id, e.g. <c>downtown.bank</c>.</param>
/// <param name="Name">English name, e.g. "Bank teller".</param>
/// <param name="Kind">What Use on the NPC opens.</param>
/// <param name="Type">Short English type for the row, e.g. "Bank".</param>
/// <param name="Business">Business id the NPC stands in for (e.g. <c>drn.cityhall</c>), or empty for the city.</param>
/// <param name="StaffedBy">Who serves there now. Always "npc" for these posts.</param>
/// <param name="Position">The NPC's feet in world units.</param>
public readonly record struct DrnPlaceRow( string PostId, string Name, DrnNpcPostKind Kind, string Type, string Business,
	string StaffedBy, Vector3 Position );

/// <summary>Client and host: the NPC posts and city ATMs standing in a scene, read from the networked objects themselves (no request).</summary>
public static class DrnPlaces
{
	/// <summary>Short English type for a post kind.</summary>
	public static string Type( DrnNpcPostKind kind ) => kind switch
	{
		DrnNpcPostKind.Greeter => "City Hall",
		DrnNpcPostKind.Teller => "Bank",
		DrnNpcPostKind.JobsClerk => "Job center",
		DrnNpcPostKind.GarageAttendant => "Garage",
		DrnNpcPostKind.Permits => "City Hall",
		_ => "City"
	};

	/// <summary>Type for a post of <paramref name="business"/>: a permit desk of the police department reads "Police".</summary>
	public static string Type( DrnNpcPostKind kind, string business ) =>
		kind == DrnNpcPostKind.Permits && business == "drn.police" ? "Police" : Type( kind );

	/// <summary>Every NPC post standing in <paramref name="scene"/>, ordered by name. Empty before the host has placed any.</summary>
	public static IReadOnlyList<DrnPlaceRow> Posts( Scene scene ) =>
		DrnNpcPost.In( scene ).Where( x => !string.IsNullOrEmpty( x.PostId ) && DrnNpcPostRules.ValidKind( (byte)x.Kind ) )
			.Select( x => new DrnPlaceRow( x.PostId,
				string.IsNullOrWhiteSpace( x.DisplayName ) ? DrnNpcPostRules.DefaultName( x.Kind ) : x.DisplayName,
				x.Kind, Type( x.Kind, x.Business ), x.Business ?? "", "npc", x.WorldPosition ) )
			.OrderBy( x => x.Name, StringComparer.Ordinal ).ThenBy( x => x.PostId, StringComparer.Ordinal ).ToList();

	/// <summary>
	/// Every city ATM standing in <paramref name="scene"/>, ordered by name. The bank teller's desk ATM is left out:
	/// the teller is listed by <see cref="Posts"/> as the Bank.
	/// </summary>
	public static IReadOnlyList<DrnAtmPlace> Atms( Scene scene ) =>
		DrnAtm.In( scene ).Where( x => x.GameObject.Parent?.Components.Get<DrnNpcPost>() is null )
			.Select( x => new DrnAtmPlace( x.AtmId, string.IsNullOrWhiteSpace( x.Label ) ? "ATM" : x.Label, x.WorldPosition ) )
			.OrderBy( x => x.Name, StringComparer.Ordinal ).ThenBy( x => x.Id ).ToList();

#if !SERVER
	/// <summary>
	/// For server owners placing posts: prints a post line for <c>darkrp/npcs/&lt;map&gt;.json</c> at your feet, facing
	/// where you look. Local only: it reads your own position and changes nothing.
	/// </summary>
	[ConCmd( "rp_npcpost_here", Help = "Print an NPC post line at your feet for darkrp/npcs/<map>.json: rp_npcpost_here <greeter|teller|jobs|garage|permits> <area.name>" )]
	public static void PrintPostHere( string kind = "jobs", string id = "area.name" )
	{
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) { Log.Info( "rp_npcpost_here: no local player" ); return; }
		if ( kind is not ("greeter" or "teller" or "jobs" or "garage" or "permits") ) { Log.Info( "rp_npcpost_here: kind is greeter, teller, jobs, garage or permits" ); return; }
		if ( !DrnNpcPostRules.ValidId( id ) ) { Log.Info( "rp_npcpost_here: id looks like area.name (lower case)" ); return; }
		var at = pawn.WorldPosition;
		// Stand on the NPC's spot and look toward where customers will stand: the NPC faces that way.
		var yaw = MathF.Round( pawn.EyeTransform.Rotation.Yaw() );
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		Log.Info( string.Format( inv, "{{ \"Id\": \"{0}\", \"Kind\": \"{1}\", \"Position\": [{2:0}, {3:0}, {4:0}], \"Yaw\": {5:0} }}",
			id, kind, at.x, at.y, at.z, yaw ) );
	}
#endif
}

/// <summary>One city ATM for the City directory and map. ATMs are city objects: no owner, nobody on duty.</summary>
/// <param name="Id">The ATM's object id (what an ATM request names).</param>
/// <param name="Name">Its label, or "ATM".</param>
/// <param name="Position">Where it stands, in world units.</param>
public readonly record struct DrnAtmPlace( Guid Id, string Name, Vector3 Position );
