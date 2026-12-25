using DarkRPNext;

// Protection e2175fe (the copy guard, and the DrnBuildLifetime carry cancel) and 165b8f9 (PropSpawnCost
// through Banking's BankCharge, refusal 13 NoFunds, nothing left placed). Pinned as source: the real files need the scene,
// the duplicator and the player. Live checks (two clients) are LocalRun rows.
static class CopyCostChecks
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
		// Sandbox's own duplicator checks nothing, so it is taken off the toolgun and only a Blueprint holder pastes. The
		// copies that are left (Blueprint, Align, Stack) go through the Buildkit binding: never a bought or paid thing, and
		// another player's build only with the Duplicate right.
		var selection = Source( "DrnToolSelectionGuard.Server.cs" );
		var spawners = Source( "DrnSandboxHooks.Server.cs" );
		var bridge = Source( "DrnSafeguardBridge.Server.cs" );
		check( selection.Contains( "mode is SpawnerTool || DrnToolPolicy.Allows( mode.GetType().Name );" )
			&& spawners.Contains( "\"dupe\" => caller is { IsHost: false } && DrnSpawnRules.HoldsBlueprint( caller )," )
			&& bridge.Contains( "BuildLedger.Get( target.Scene )?.IsPaid( target.Root ) == true" )
			&& Source( "DrnBuildkit.server.csx" ).Contains( "duplicate ? SafeguardAction.Duplicate : SafeguardAction.Edit" ),
			"copying: the unchecked duplicator is off the toolgun, and the copy tools ask what is never copied and for the Duplicate right" );

		// The physgun only asks objects with a guard: drops get one as they appear, owned things from the sweep.
		var owners = Source( "DrnAbsentOwners.Server.cs" );
		check( owners.Contains( "DrnWorldPickups.Registered = root => root.GetOrAddComponent<DrnPickupOnly>();" )
			&& owners.Contains( "go.Root.GetOrAddComponent<DrnBuildLifetime>();" )
			&& Source( "DrnWorldPickups.cs" ).Contains( "Registered?.Invoke( root );" ),
			"a drop is pick-up only as it appears, owned things carry the physgun guard, account-kept things are never copied" );

		check( Source( "DrnBuildkit.server.csx" ).Contains( "!(duplicate && DrnSafeguardBridge.Kept( target )) &&" )
			&& owners.Contains( "DrnSafeguardBridge.Stored = Stored;" ), "the addons' copy tools make no second bought car or drop" );

		var kit = Source( "DrnBuildkit.server.csx" );
		check( kit.Contains( "(!DrnSafeguardBridge.HeldForAbsent( caller, target ) || DrnSafeguardBridge.Shared( caller, target, duplicate )) &&" )
			&& kit.Contains( "!DrnSafeguardBridge.HeldForAbsent( caller, target ) &&" )
			&& owners.Contains( "DrnSafeguardBridge.Absence = Absent;" ), "the addons' rule refuses strangers on an absent owner's build by our own record" );
		check( System.Text.RegularExpressions.Regex.IsMatch( kit, @"if \( bound\.IsValid\(\) && !bound\.GameObject\.IsDestroyed \)\s*\{[^{}]*BindCallbacks\(\);\s*DrnSafeguardBridge\.Renew\( Scene, Handle, CollisionStarted \);\s*return;\s*\}\s*ledger = SafeguardHost\.For\( Scene \);" )
			&& !kit.Contains( "startup.Dispose();" ),
			"the addon binding comes back after a load clears the scene, and its callbacks after a script load" );

		var changes = Source( "DrnCityChanges.Server.cs" );
		check( changes.Contains( "Listen( Stage.FinishUpdate, 0, Look," )
			&& changes.Contains( "DrnCardActions.CityChange( x.Actor, DrnCityLock.Unit( x.Target ), x.What, x.Before, now );" )
			&& spawners.Contains( "DrnCityChanges.Watch( caller, target, what );" ),
			"inspector material and breakable changes reach the city log with actor, object and both values" );

		var lifetime = Source( "DrnBuildLifetime.cs" );
		check( lifetime.Contains( "IPhysgunEvent, ICarryEvent" ) && lifetime.Contains( "if ( !e.Cancelled && Refused( e.Grabber ) ) e.Cancelled = true;" )
			&& lifetime.Contains( "Refused( e.Player?.Network.Owner )" ) && lifetime.Contains( "protection.MayHandle( GameObject, actor )" ),
			"A tracked root refuses physgun and hand carry here" );

		// Spawn cost: charged after every building check, through BankCharge; a refusal says NoFunds and removes what was placed.
		var cost = Source( "DrnPropCost.Server.cs" );
		check( InOrder( cost, "internal static bool Charge( Connection actor, int roots )",
				"if ( actor is null || roots <= 0 || !Networking.IsHost ) return true;",
				"if ( each <= 0 ) return true;", "var amount = (long)each * roots;",
				"if ( amount > int.MaxValue || GameManager.Current is not { } manager )", "DrnBuildRefusals.Send( actor, DrnBuildRefusal.NoFunds );", "return false;",
				"result = manager.BankCharge( actor, (int)amount,", "Guid.NewGuid() );",
				"catch ( Exception ex )", "result = DrnBankRefusal.Unavailable;",
				"if ( result == DrnBankRefusal.None ) return true;", "DrnBuildRefusals.Send( actor, DrnBuildRefusal.NoFunds );", "return false;" )
			&& cost.Split( "BankCharge(" ).Length == 2,
			"spawn cost: free at 0, one BankCharge for all roots, anything but None (overflow, no manager, exception) is NoFunds" );
		check( Source( "DrnBuildHooks.Server.cs" ).Contains( "BuildingTools.Charge = DrnPropCost.Charge;" )
			&& Source( "BuildingTools.Server.cs" ).Contains( "internal static Func<Connection, int, bool> Charge { get; set; }" ),
			"BuildAccess installs the charge on Protection's building hook" );
		var spawn = Source( "DrnSpawnAudit.Server.cs" );
		check( InOrder( spawn, "if ( reason == BuildingModels.Refusal.None )",
				"if ( BuildingTools.Charge is not { } charge || charge( e.Player, roots.Count ) ) return;",
				"foreach ( var root in roots ) root.Destroy();", "return;" ),
			"a spawn is charged only once every check admitted it, and an unpaid spawn leaves nothing placed" );
		var placement = Source( "DrnPlacementAudit.Server.cs" );
		check( InOrder( placement, "burst.Settle( e.Player, pieces ) : Resettle(",
				"if ( BuildingTools.Charge is not { } charge || charge( e.Player, roots.Count ) ) return;",
				"foreach ( var anchor in anchors ) anchor.Destroy();", "foreach ( var root in roots ) root.Destroy();" ),
			"a paste or tool placement is charged after the burst settles, and an unpaid one removes its roots and anchors" );
	}
}
