// Protection v2 rows that need the engine scene, pinned as source: R-08 dev Building switch, R-48 lockdown spawning,
// H2-05 override audit and rp_prop_reassign, H2-06 prop damage, H2-07 size budget, H2-08 count reservation order.
static class ProtectionRowSourceChecks
{
	static string Source( string name ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var next = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( next < 0 ) return false;
			at = next + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		var switcher = Source( "DrnBuildingSwitch.cs" );
		check( InOrder( switcher, "#if !SERVER", "[ConVar( \"rp_dev_building\"", "public static bool DevBuilding { get; set; } = true;",
				"public static bool ForcedOff => !DevBuilding && DrnDevSession.Active;", "#else", "public static bool ForcedOff => false;", "#endif" ),
			"R-08: rp_dev_building exists only outside the server build and forces Building off only in the dev session" );
		var access = Source( "DrnBuildAccess.Server.cs" );
		check( access.Contains( "internal static bool BuildingEnabled() => !DrnBuildingSwitch.ForcedOff && RpConfig.EnsureLoaded() && RpConfig.Current.Enabled( \"Building\" );" ),
			"R-08: BuildingEnabled starts with the dev switch (internal since Protection 59780900, for DrnWiring)" );
		check( InOrder( access, "if ( !BuildingEnabled() )", "Refuse( e, DrnBuildRefusal.BuildingOff );",
				"if ( Api.Rp.Government.LockdownBlocksSpawning( Scene ) && !Api.Rp.Government.IsPoliceOnDuty( e.Player )",
				"&& !Api.Rp.CityOffice.IsMayor( e.Player ) )", "Refuse( e, DrnBuildRefusal.Lockdown );" ),
			"R-48: after BuildingOff, a lockdown refuses spawning except for on-duty police and the Mayor" );

		var staff = Source( "DrnPropStaff.Server.cs" );
		check( InOrder( staff, "internal static void NoteOverride( Connection admin, GameObject root, PropAction action, long owner )",
				"if ( !Networking.IsHost || admin is null || !root.IsValid() ) return;", "var key = ((long)admin.SteamId, root, action);",
				"since < 60 ) return;", "StaffAudit.Write( admin, \"prop.override\"" ),
			"H2-05: an admin override is audited at most once a minute per admin, root and action" );
		check( InOrder( staff, "[ConCmd( \"rp_prop_reassign\", ConVarFlags.Server | ConVarFlags.Admin,",
				"if ( !caller.IsHost && !Permissions.Has( caller, Permissions.Admin ) )", "StaffAudit.Write( caller, \"prop.reassign\", \"\", \"not staff\", false );", "return;",
				"var moved = protection.Reassign( target, to, out var previous );", "StaffAudit.Write( caller, \"prop.reassign\"", "moved > 0 );" ),
			"H2-05: rp_prop_reassign refuses non-staff with an audit row, then audits each reassignment with its result" );
		check( Source( "DrnBuildHooks.Server.cs" ).Contains( "PropProtection.AdminOverride = DrnPropStaff.NoteOverride;" ),
			"H2-05: BuildAccess wires the ledger's admin override to the audit" );

		var damage = Source( "DrnPropDamage.Server.cs" );
		check( InOrder( damage, "internal const string BreakableTag = \"drn_breakable\";",
				"var breakable = !PropProtection.Enabled || RpConfig.Current.PropsTakeDamage;",
				"if ( !breakable && !prop.GameObject.Root.Tags.Has( BreakableTag ) ) continue;", "if ( prop.Health <= 0 ) prop.Health = health;",
				"if ( breakable || PropProtection.Get( Scene ) is not { } protection ) return;", "foreach ( var go in protection.TrackedObjects() )",
				"if ( go.Root.Tags.Has( BreakableTag ) || go.Root.Tags.Has( DrnCityLock.CityTag ) ) continue;",
				"prop.Health <= 0 ) continue;", "held.TryAdd( prop, prop.Health );", "prop.Health = 0;" ),
			"H2-06: tracked props are unbreakable while protection is on and PropsTakeDamage is off; breakable and city roots are skipped; health is restored only if still 0" );

		var size = Source( "DrnPropSize.Server.cs" );
		check( InOrder( size, "private const float UnitsPerMetre = 39.37f;", "if ( budget <= 0 ) return false;",
				"var longest = MathF.Max( size.x, MathF.Max( size.y, size.z ) );", "return float.IsFinite( longest ) && longest > budget * UnitsPerMetre;" ),
			"H2-07: MaxPropSize (metres) limits the longest bounds edge; 0 or less is off" );
		var spawn = Source( "DrnSpawnAudit.Server.cs" );
		check( InOrder( spawn, "if ( BuildingTools.TooLarge is { } large && roots.Any( large ) )", "root.Destroy();", "BuildingTools.SizeRefused?.Invoke( e.Player );",
				"return;", "var reason = Admit( Scene, e.Player, roots, protection );" ),
			"H2-07: the spawn audit refuses an oversized spawn before the burst is charged" );
		var placement = Source( "DrnPlacementAudit.Server.cs" );
		check( InOrder( placement, "var badMaterial = reason == BuildingModels.Refusal.None", "var tooLarge = reason == BuildingModels.Refusal.None && !badMaterial",
				"if ( reason == BuildingModels.Refusal.None && !badMaterial && !tooLarge )", "if ( badMaterial )", "if ( tooLarge ) { BuildingTools.SizeRefused?.Invoke( e.Player ); return; }" )
				&& placement.Contains( "BuildingModels.Reserve( player, pieces, countRoots: false );" ),
			"H2-07/H2-08: placement checks size after material, and re-settlement does not count roots twice" );

		var models = Source( "BuildingModels.Server.cs" );
		check( InOrder( models, "internal static Burst Reserve( Player player, int roots, bool countRoots = true )",
				"if ( countRoots && PropProtection.Get( player.Scene ) is { } protection )", "count = protection.ReserveRoots( actor, roots );",
				"Refused( actor, Refusal.PropLimit );", "var claim = system.budget.Reserve(", "count?.Dispose();", "Refused( actor, Refusal.BurstLimit );" ),
			"H2-08: the prop count is reserved before the burst budget (PropLimit), and a burst refusal frees it" );
		check( InOrder( Source( "DrnPropGuard.cs" ), "protected override void OnDestroy()", "#if SERVER", "protection.RootGone( GameObject );" ),
			"H2-08: a guarded root going away leaves the count on the host" );
	}
}
