namespace DarkRPNext;

/// <summary>What a player reads on a business NPC up close: its name, and its role when that adds something.</summary>
/// <param name="Name">The NPC's own name: the post, store, service or clinic title, or the role title when it has none.</param>
/// <param name="Role">The role title (e.g. "Clerk", "Doctor"), or "" when it would repeat <paramref name="Name"/>.</param>
public readonly record struct DrnNpcLabel( string Name, string Role );

/// <summary>
/// Client and host: the label for any business NPC (<see cref="DrnBusinessNpc"/>), whoever placed it: Places' posts,
/// Stores' clerks, Services' posts and Medical's staff. Reads only networked values. Scoreboard's nameplates use it.
/// </summary>
public static class DrnNpcLabels
{
	/// <summary>English title for a role (outfit) id.</summary>
	public static string RoleTitle( string role ) => role switch
	{
		"greeter" => "City greeter",
		"teller" => "Bank teller",
		"permits" => "Permit clerk",
		"clerk" => "Clerk",
		"mechanic" => "Mechanic",
		"dispatcher" => "Dispatcher",
		"doctor" => "Doctor",
		"nurse" => "Nurse",
		"paramedic" => "Paramedic",
		"police_officer" => "Police officer",
		"taxi_driver" => "Taxi driver",
		"resident" => "Resident",
		_ => "Staff"
	};

	/// <summary>The business NPC on <paramref name="go"/>'s root, or null when it isn't one.</summary>
	public static DrnBusinessNpc NpcOf( GameObject go ) =>
		go.IsValid() ? go.Root.Components.Get<DrnBusinessNpc>( FindMode.EnabledInSelfAndDescendants ) : null;

	/// <summary>The label for the business NPC on <paramref name="go"/>'s root, or null when it isn't one.</summary>
	public static DrnNpcLabel? For( GameObject go )
	{
		var npc = NpcOf( go );
		if ( npc is null ) return null;
		var root = npc.GameObject.Root;
		var role = RoleTitle( npc.Role );
		var name = Clean( root.Components.Get<DrnNpcPost>( FindMode.EnabledInSelfAndDescendants )?.DisplayName )
			?? Clean( root.Components.Get<DrnServicePost>( FindMode.EnabledInSelfAndDescendants )?.Title )
			?? Clean( root.Components.Get<DrnMedicalNpcUse>( FindMode.EnabledInSelfAndDescendants )?.Title )
			?? StoreTitle( root );
		if ( name is null ) return new DrnNpcLabel( role, "" );
		return new DrnNpcLabel( name, string.Equals( name, role, StringComparison.OrdinalIgnoreCase ) ? "" : role );
	}

	private static string StoreTitle( GameObject root )
	{
		var use = root.Components.Get<DrnStoreUse>( FindMode.EnabledInSelfAndDescendants );
		return use is null ? null : Clean( DrnStoreSite.Find( root.Scene, use.Site )?.DisplayTitle );
	}

	private static string Clean( string s ) =>
		string.IsNullOrWhiteSpace( s ) || s.Length > 48 || s.Any( char.IsControl ) ? null : s.Trim();
}
