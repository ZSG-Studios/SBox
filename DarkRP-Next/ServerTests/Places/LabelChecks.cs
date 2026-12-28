using System.Text.RegularExpressions;
using DarkRPNext;

// NPC labels (06f6aba): what a player reads on a business NPC up close. RoleTitle and Clean run as they are (copied at
// build); For is engine-bound, so its order is pinned as source: post name, then service title, then clinic title, then
// the store's title; with no usable name the role title is the name; the role is left out when it repeats the name.
static class Labels
{
	internal static void Run( Action<bool, string> check, string root )
	{
		var expected = new Dictionary<string, string>
		{
			["greeter"] = "City greeter", ["teller"] = "Bank teller", ["clerk"] = "Clerk", ["mechanic"] = "Mechanic", ["dispatcher"] = "Dispatcher",
			["doctor"] = "Doctor", ["nurse"] = "Nurse", ["paramedic"] = "Paramedic", ["police_officer"] = "Police officer", ["taxi_driver"] = "Taxi driver",
			["resident"] = "Resident", ["permits"] = "Permit clerk",
		};
		foreach ( var (role, title) in expected ) check( NpcLabelParts.RoleTitle( role ) == title, $"role title: {role} is \"{title}\"" );
		check( NpcLabelParts.RoleTitle( "nope" ) == "Staff" && NpcLabelParts.RoleTitle( null ) == "Staff" && NpcLabelParts.RoleTitle( "" ) == "Staff"
			&& NpcLabelParts.RoleTitle( "Clerk" ) == "Staff", "role title: an unknown, empty or wrongly cased role reads Staff" );
		foreach ( var kind in Enum.GetValues<DrnNpcPostKind>() )
			check( NpcLabelParts.RoleTitle( DrnNpcPostRules.DefaultRole( kind ) ) != "Staff", $"role title: every post kind's default role has a title ({kind})" );
		var policy = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Configuration/BusinessPolicy.Server.cs" ) );
		var outfits = Regex.Matches( policy, @"new BusinessTypeTemplate\( ""[a-z._]+"", ""[^""]+"", DrnBusinessGroup\.[A-Za-z]+, (?:true|false), (?:true|false), ""([a-z_]+)""" )
			.Select( m => m.Groups[1].Value ).Distinct().ToArray();
		check( outfits.Length >= 3 && outfits.All( o => NpcLabelParts.RoleTitle( o ) != "Staff" ), $"role title: every built-in business NPC outfit has a title ({string.Join( ", ", outfits )})" );

		check( NpcLabelParts.Clean( "  Harbour Clinic " ) == "Harbour Clinic", "name: trimmed" );
		check( NpcLabelParts.Clean( null ) is null && NpcLabelParts.Clean( "   " ) is null, "name: empty is no name" );
		check( NpcLabelParts.Clean( new string( 'a', 48 ) )?.Length == 48 && NpcLabelParts.Clean( new string( 'a', 49 ) ) is null, "name: up to 48 characters" );
		check( NpcLabelParts.Clean( "Bad\nName" ) is null && NpcLabelParts.Clean( "Bad\u0007" ) is null, "name: control characters make it no name" );

		var src = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules/Npcs/Shared/DrnNpcLabels.cs" ) ).ReplaceLineEndings( "\n" );
		var start = src.IndexOf( "public static DrnNpcLabel? For( GameObject go )", StringComparison.Ordinal );
		var body = start < 0 ? "" : src[start..src.IndexOf( "\n\t}", start, StringComparison.Ordinal )];
		var at = 0;
		var ordered = true;
		foreach ( var step in new[] { "if ( npc is null ) return null;", "var role = RoleTitle( npc.Role );",
			"Clean( root.Components.Get<DrnNpcPost>( FindMode.EnabledInSelfAndDescendants )?.DisplayName )",
			"?? Clean( root.Components.Get<DrnServicePost>( FindMode.EnabledInSelfAndDescendants )?.Title )",
			"?? Clean( root.Components.Get<DrnMedicalNpcUse>( FindMode.EnabledInSelfAndDescendants )?.Title )", "?? StoreTitle( root );",
			"if ( name is null ) return new DrnNpcLabel( role, \"\" );",
			"return new DrnNpcLabel( name, string.Equals( name, role, StringComparison.OrdinalIgnoreCase ) ? \"\" : role );" } )
		{
			var i = body.IndexOf( step, at, StringComparison.Ordinal );
			if ( i < 0 ) { ordered = false; break; }
			at = i + step.Length;
		}
		check( ordered, "label: post, service, clinic, then store title; no name shows the role as the name; a role equal to the name (any case) is dropped" );
		check( src.Contains( "go.IsValid() ? go.Root.Components.Get<DrnBusinessNpc>( FindMode.EnabledInSelfAndDescendants ) : null;" ),
			"label: only a business NPC on the object's root gets a label" );
		check( Regex.IsMatch( src, @"return use is null \? null : Clean\( DrnStoreSite\.Find\( root\.Scene, use\.Site \)\?\.DisplayTitle \);" ), "label: a store clerk shows its store's title" );

		// B-34, "only up close": the plate is Scoreboard's and engine-bound, so its distance and sight rules are pinned as source.
		string Read( string file ) => File.ReadAllText( Path.Combine( root, "Code/Roleplay/Client/Interface/RosterWorld", file ) ).ReplaceLineEndings( "\n" );
		var plate = Read( "DrnNpcNameplate.razor" );
		var player = Read( "DrnNameplate.razor" );
		const string range = "private const float Range = 600f;";
		check( plate.Contains( range ) && player.Contains( range ), "plate: an NPC's name shows within 600 units, the same range as a player's" );
		check( plate.Contains( "@if ( Label() is { } label && InSight )" ), "plate: nothing is drawn unless the NPC is in sight" );
		check( plate.Contains( "if ( eye.Distance( head ) > Range ) return false;" )
			&& plate.Contains( "return !trace.IgnoreGameObjectHierarchy( Npc.GameObject.Root ).Run().Hit && !DrnNpcPlates.Covered( Npc, camera, head, Range );" ),
			"plate: in sight means within range and nothing solid between the camera and the plate" );
	}
}
