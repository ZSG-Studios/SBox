using DarkRPNext;

// Protection e2175fe (DrnCopyGuard on Sandbox Core's patch 0003, and the DrnPropGuard carry cancel) and 165b8f9 (PropSpawnCost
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
		// Copy guard: the duplicator's copy is checked root by root before it is taken.
		var copy = Source( "DrnCopyGuard.Server.cs" );
		check( copy.Contains( "internal sealed class DrnCopyGuard : GameObjectSystem<DrnCopyGuard>, IDuplicatorCopyEvents" )
			&& InOrder( copy, "void IDuplicatorCopyEvents.OnCopying( DuplicatorCopyEvent e )",
				"if ( e is null || e.Cancelled || !Networking.IsHost || e.Caller is null || e.Caller.IsHost ) return;",
				"var admin = Permissions.Has( e.Caller, Permissions.Admin );",
				"foreach ( var root in e.Objects ?? (IReadOnlyList<GameObject>)new[] { e.Target } )",
				"if ( !admin && DrnCityLock.IsCity( root ) ) { Refuse( e, DrnBuildRefusal.CityProperty ); return; }",
				"if ( protection is null || protection.OwnerAccount( root ) is null ) continue;",
				"if ( !protection.Can( e.Caller, root, PropAction.Duplicate ) ) { Refuse( e, DrnBuildRefusal.NotYours ); return; }",
				"catch ( Exception ex )", "e.Cancel();" )
			&& InOrder( copy, "private static void Refuse( DuplicatorCopyEvent e, DrnBuildRefusal reason )", "e.Cancel();",
				"DrnBuildRefusals.Send( e.Caller, reason );" ),
			"copy guard: host only, every root checked; city fixtures admin-only (10), others need the Duplicate right (9); a failed check refuses" );
		var policy = Source( "PropPolicy.Server.cs" );
		check( policy.Contains( "if ( Paid && action is PropAction.Delete or PropAction.Duplicate ) return false;" ),
			"paid or bought props are never duplicated, whatever owner, share or grant" );
		var patch = Source( "0003-duplicator-copy-hook.patch" );
		check( patch.Contains( "IDuplicatorCopyEvents" ) && patch.Contains( "OnCopying" ),
			"the copy guard rides Sandbox Core's patch 0003 (the duplicator copy hook)" );

		// Hand carry: the same Edit rule as the physgun, host side, for owned props only.
		var guard = Source( "DrnPropGuard.cs" );
		check( guard.Contains( "public sealed class DrnPropGuard : Component, IPhysgunEvent, ICarryEvent" )
			&& InOrder( guard, "void ICarryEvent.OnCarryGrab( PlayerCarryEvent e )", "#if SERVER",
				"if ( e is null || e.Cancelled || !Networking.IsHost || e.Player?.Network.Owner is not { } carrier || carrier.IsHost ) return;",
				"if ( protection.OwnerAccount( GameObject ) is null ) return;",
				"if ( !protection.Can( carrier, GameObject, PropAction.Edit ) ) e.Cancelled = true;" ),
			"a player who may not edit a prop cannot pick it up by hand either" );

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
