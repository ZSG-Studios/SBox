using DarkRPNext;

// Starting loadout (Server b0a257d, user decisions a34fd4d and 87c2061): physics gun and tool gun only, applied through
// Sandbox's OnPlayerLoadout hook; Re-equip Last keeps only the starting list and weapon items the player still owns.
internal static class StartingLoadoutChecks
{
	internal static void Run( Action<bool, string> check, Func<string, string> source )
	{
		check( DrnStartingLoadout.Default.SequenceEqual( new[] { "weapons/physgun/physgun.prefab", "weapons/toolgun/toolgun.prefab" } ),
			"the default starting list is exactly the physics gun then the tool gun" );
		string[] banned = ["usp", "pistol", "crowbar", "camera", "m4", "shotgun", "smg", "rpg", "grenade", "mp5", "357", "glock", "knife"];
		check( !DrnStartingLoadout.Default.Any( p => banned.Any( b => DrnStartingLoadout.Key( p ).Contains( b ) ) ),
			"no gun, crowbar or camera in the starting list" );
		// Server: the host reads the server owner's StartingLoadout setting (Settings 0704a2a) through For( RpConfig.Current ).
		check( ReferenceEquals( DrnStartingLoadout.For( null ), DrnStartingLoadout.Default )
			&& DrnStartingLoadout.For( RpSettings.Parse( "{}" ) ).SequenceEqual( DrnStartingLoadout.Default ),
			"with no settings, or default settings, the starting list is the physics gun then the tool gun" );
		check( DrnStartingLoadout.For( RpSettings.Parse( """{"StartingLoadoutEnabled":false}""" ) ) is null
			&& DrnStartingLoadout.For( RpSettings.Parse( """{"StartingLoadout":[]}""" ) ) is { Count: 0 }
			&& DrnStartingLoadout.For( RpSettings.Parse( """{"StartingLoadout":["weapons/toolgun/toolgun.prefab","weapons/physgun/physgun.prefab"]}""" ) )
				.SequenceEqual( new[] { "weapons/toolgun/toolgun.prefab", "weapons/physgun/physgun.prefab" } ),
			"the setting decides: off leaves Sandbox's own items (null), [] gives none, a list is given in its order" );
		check( DrnStartingLoadout.Key( "  /Weapons/PhysGun/physgun.PREFAB " ) == "weapons/physgun/physgun.prefab"
			&& DrnStartingLoadout.Key( "//weapons/toolgun/toolgun.prefab" ) == "weapons/toolgun/toolgun.prefab"
			&& DrnStartingLoadout.Key( null ) == "" && DrnStartingLoadout.Key( "" ) == "",
			"Key trims, strips leading slashes and lowercases; null is empty" );

		var hooks = source( "GameManager.SandboxHooks.Server" ).ReplaceLineEndings( "\n" );
		int At( string text, int from = 0 ) => hooks.IndexOf( text, from, StringComparison.Ordinal );
		var load = At( "void Global.IPlayerEvents.OnPlayerLoadout(" );
		var loadEnd = At( "\n\t}", load );
		var loadBody = load < 0 || loadEnd < 0 ? "" : hooks[load..loadEnd];
		check( loadBody.Contains( "DarkRPNext.DrnStartingLoadout.For( RpConfig.Current ) is not { } list ) return;" )
			&& loadBody.Contains( "e.Items = list.Select( path => GameObject.GetPrefab( path ) )" ),
			"OnPlayerLoadout replaces Sandbox's starting items with the configured list (For( RpConfig.Current )), and leaves them when it is null" );
		check( loadBody.Split( "e.Items" ).Length == 2, "OnPlayerLoadout sets e.Items in one place only" );

		var spawn = At( "void Global.IPlayerEvents.OnPlayerRespawning(" );
		var refuse = At( "if ( owner is null || !ProfileReady( owner ) ) { e.Cancelled = true; return; }", spawn );
		var filter = At( "FilterRememberedLoadout( owner, e.PlayerData );", spawn );
		var job = At( "if ( !TryJobSpawnLocation( owner, out var location ) ) return;", spawn );
		check( spawn >= 0 && refuse > spawn && filter > refuse && job > filter,
			"OnPlayerRespawning filters the remembered loadout after the profile refusal and before the job spawn" );
		// Medical (fdf0f3a): a paid revive keeps the body spawn Medical set; the job spawn must not replace it.
		var revive = At( "ReviveAtBody( owner, ref revive );\n\t\tif ( revive ) return;", spawn );
		check( revive > filter && revive < job && hooks.Contains( "partial void ReviveAtBody( Connection owner, ref bool revive );" ),
			"OnPlayerRespawning returns at a pending revive, after the loadout filter and before the job spawn" );
		check( RpSettings.Parse( "{}" ).StartingLoadout.SequenceEqual( DrnStartingLoadout.Default )
			&& RpSettings.Parse( "{}" ).StartingLoadoutEnabled,
			"RpSettings' default StartingLoadout is on and equals the built-in physics gun + tool gun list" );

		var keep = At( "private void FilterRememberedLoadout(" );
		var keepEnd = At( "\n\t}", keep );
		var keepBody = keep < 0 || keepEnd < 0 ? "" : hooks[keep..keepEnd];
		string[] steps =
		[
			"DarkRPNext.DrnStartingLoadout.For( RpConfig.Current ) is not { } start ) return;",
			"var allowed = new HashSet<string>( start.Select( DarkRPNext.DrnStartingLoadout.Key ), StringComparer.Ordinal );",
			"if ( count > 0 && AddonMetadata.ValidId( product ) && DrnItems.Resolve( product, false ).WeaponPrefab is { Length: > 0 } prefab )",
			"allowed.Add( DarkRPNext.DrnStartingLoadout.Key( prefab ) );",
			"var kept = entries?.Where( x => allowed.Contains( DarkRPNext.DrnStartingLoadout.Key( x.PrefabPath ) ) ).ToList();",
			"data.LastLoadout = kept is { Count: > 0 } ? Json.Serialize( kept ) : null;",
		];
		var at = 0;
		var ordered = keepBody.Length > 0 && steps.All( s => (at = keepBody.IndexOf( s, at, StringComparison.Ordinal )) >= 0 );
		check( ordered, "Re-equip Last keeps only the starting list and owned weapon items, by Key, and clears LastLoadout when nothing is left" );
	}
}
