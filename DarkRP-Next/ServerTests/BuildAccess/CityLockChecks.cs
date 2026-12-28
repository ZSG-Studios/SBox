using DarkRPNext;
using System.Text.RegularExpressions;

// Protection 20b3667, 443b727, 337980e: city fixtures and map objects belong to the city (Ownable owned by the host
// connection plus a host-only DrnCityLock). Pinned as source: the real files need the scene, Ownable and the physgun.
// Live checks (two clients, admin and non-admin) are LocalRun rows, not here.
static class CityLockChecks
{
	static string Source( string name ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );

	static string Member( string source, string start ) =>
		source.Split( start ) is { Length: 2 } parts ? parts[1].Split( "\n\t}" )[0] : "";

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
		var locks = Source( "DrnCityLocks.Server.cs" );
		var marker = Source( "DrnCityLock.cs" );
		var undo = Source( "BuildLedger.RopeUndo.Server.cs" );

		// Which roots the city claims.
		var placed = Member( locks, "internal static bool CityPlaced( GameObject root, BuildLedger protection )" );
		check( placed.Contains( "root.Tags.Has( \"world\" ) || root.Tags.Has( \"player\" ) || root.Tags.Has( \"debris\" ) ) return false;" )
			&& placed.Contains( "Components.Get<Terrain>( FindMode.EverythingInSelfAndDescendants ).IsValid() ) return false;" )
			&& placed.Contains( "Components.Get<Player>( FindMode.EverythingInSelfAndDescendants ).IsValid() ) return false;" ),
			"world, player-tagged and debris roots, terrain and anything carrying a Player are never city-placed" );
		check( placed.Contains( "if ( protection?.OwnerAccount( root ) is not null ) return false;" )
			&& Regex.IsMatch( placed, @"Get<Ownable>\( FindMode\.EverythingInSelf \) is \{ \} owner && owner\.IsValid\(\) && !owner\.OwnedBy\( Guid\.Empty \) \)\s*return false;" ),
			"a ledger build or an Ownable someone already owns is never city-placed (an empty owner record is)" );
		check( Regex.IsMatch( placed, @"return root\.Components\.Get<Collider>\( FindMode\.EverythingInSelfAndDescendants \)\.IsValid\(\)\s*\|\| root\.Components\.Get<ModelRenderer>\( FindMode\.EverythingInSelfAndDescendants \)\.IsValid\(\);" ),
			"only a root with something to aim at (a collider or a model) is city-placed" );
		var sweep = Member( locks, "private void Sweep()" );
		check( InOrder( sweep, "!Networking.IsHost", "sinceSweep < 2", "!BuildLedger.Enabled || Connection.Host is not { } city || Connection.Find( city.Id ) != city",
				"!seen.Add( root )", "if ( CityPlaced( root, protection ) ) Lock( root, city );" )
			&& sweep.Contains( "!Armed" ),
			"the host sweeps every two seconds, only while armed with Protection on and the host connection resolvable, each root once" );
		var lockBody = Member( locks, "private static void Lock( GameObject root, Connection city )" );
		check( InOrder( lockBody, "owner = root.AddComponent<Ownable>();", "owner.Owner = city;", "root.GetOrAddComponent<DrnCityLock>();",
				"root.Tags.Add( DrnCityLock.CityTag );" ),
			"locking makes the host connection the owner, adds the city lock and tags the root drn_city" );

		check( sweep.Contains( "else if ( !root.Components.Get<Collider>" ) && sweep.Contains( "seen.Remove( root );" ),
			"a root with nothing to aim at yet (map or model still loading) is looked at again, not remembered as done" );
		check( sweep.Contains( "Components.Get<MapInstance>( FindMode.EverythingInSelf )" ) && sweep.Contains( "foreach ( var piece in root.Children.ToArray() ) Claim( piece );" ),
			"the object the map loads under is never owned itself (the ground is under it), each thing inside is" );

		// The lock itself.
		check( marker.Contains( "ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned" )
			&& marker.Contains( "public const string CityTag = \"drn_city\";" ),
			"the city lock is host-only (never networked, saved or cloned); clients see only the drn_city tag" );
		check( Regex.IsMatch( marker, @"internal bool Locked =>\s*Networking\.IsHost && GameObject\.Components\.Get<Ownable>\( FindMode\.EverythingInSelf \) is \{ \} owner\s*&& owner\.IsValid\(\) && owner\.Owner is \{ \} holder && holder == Connection\.Host;" ),
			"the lock stands down as soon as the owner is no longer the host (a player's spawn path claimed it)" );
		var grab = Member( marker, "void IPhysgunEvent.OnPhysgunGrab( IPhysgunEvent.GrabEvent e )" );
		check( grab.Contains( "#if SERVER" )
			&& InOrder( grab, "e.Grabber is null || e.Grabber.IsHost || !Locked ) return;", "if ( Permissions.Has( e.Grabber, Permissions.Admin ) ) return;",
				"e.Cancelled = true;", "DrnBuildRefusals.Send( e.Grabber, DrnBuildRefusal.CityProperty );" ),
			"a non-admin physgun grab on a locked city root is cancelled and told CityProperty; the host and admins pass" );
		var isCity = Member( marker, "public static bool IsCity( GameObject go )" );
		check( isCity.Contains( "Unit( go ) is not { } root" ) && marker.Contains( "!parent.Components.Get<MapInstance>( FindMode.EverythingInSelf ).IsValid() ) go = parent;" ),
			"a map piece is judged by itself, not by the map's object" );
		check( isCity.Contains( "!root.Tags.Has( CityTag ) ) return false;" )
			&& isCity.Contains( "return owner.IsValid() && Connection.Host is { } host && owner.OwnedBy( host.Id );" ),
			"IsCity needs both the drn_city tag and the host as owner (a listen host's own props are never city)" );
		// Keypads on property doors (2026-12-22): Circuit asks the prop owner before a player may set a PIN, on both sides.
		check( InOrder( lockBody, "owner.Owner = city;", "Get<PropertyDoorMarker>( FindMode.EverythingInSelf ).IsValid() ) owner.Flags |= ComponentFlags.NotNetworked;", "root.Network.Refresh();" )
			&& InOrder( isCity, "!root.Tags.Has( CityTag ) ) return false;", "if ( !owner.IsValid() && !Networking.IsHost ) return root.Components.Get<PropertyDoorMarker>( FindMode.EverythingInSelf ).IsValid();" ),
			"a property door's city record never reaches clients, set before the refresh; a client still knows the door is the city's by its tag" );
		var circuit = Source( "DowntownCircuit.Server.cs" );
		var press = Member( circuit, "public static void Press( GameObject root, Action handle )" );
		check( InOrder( press, "DrnCityLock.IsCity( root )", "owner.Owner = null;", "try { handle(); }", "finally {", "owner.OwnedBy( Guid.Empty ) ) owner.Owner = city;" ),
			"the city's record stands aside for one keypad press and always comes back, even if the press throws" );
		var fit = Member( circuit, "public static void Fit( GameObject root, Action handle )" );
		check( InOrder( fit, "Leaf( root ) is null", "root.Flags &= ~GameObjectFlags.NotSaved;", "try { handle(); }", "finally {", "root.Flags |= GameObjectFlags.NotSaved;" ),
			"a city door loses its not-saved mark only while hardware is being fitted" );
		var script = Source( "DrnBuildkit.server.csx" );
		check( script.Contains( "DrnCircuitHost.Press( request?.Device?.GameObject, () => inner.Submit( request ) );" )
			&& script.Contains( "DrnCircuitHost.Fit( request?.Target, () => result = Inner.Apply( request ) );" )
			&& InOrder( script, "public void Bind()", "BindFit();", "hooks.Host = new DrnDoorPresses { Inner = hooks.Host };" ),
			"the Buildkit binding sends every door press and every fitting through DrnCircuitHost" );
		var cleanup = Member( marker, "void ICleanupEvents.OnCleaningUp( CleanupEvent e )" );
		check( cleanup.Contains( "if ( e.Client is null || e.Objects is null || !Networking.IsHost || !Locked ) return;" )
			&& cleanup.Contains( "e.Objects.RemoveAll( go => go.IsValid() && Unit( go ) == root );" ),
			"a player's own cleanup (the listen host included) never removes city objects; a map cleanup is left to Sandbox" );

		// Code 10 (20b3667) and the targeting report (db55dd4): Sandbox refuses tool RPCs silently, so the host repeats its check
		// for the object the client reported and names the reason; the client never picks it.
		// Protection 4899850 appended Lockdown (11) and TooLarge (12), 165b8f9 NoFunds (13, PropSpawnCost), 5cf2b11f PropLimit (14) and 59780900 WireLimit (15, MaxWireLinks); existing codes keep their numbers.
		check( DrnBuildRefusals.Highest == DrnBuildRefusal.TurretNotAllowed && (int)DrnBuildRefusal.TurretNotAllowed == 18 && (int)DrnBuildRefusal.PlayerBuildsOnly == 17 && (int)DrnBuildRefusal.ToolJob == 16 && (int)DrnBuildRefusal.WireLimit == 15 && (int)DrnBuildRefusal.PropLimit == 14 && (int)DrnBuildRefusal.NoFunds == 13 && (int)DrnBuildRefusal.TooLarge == 12
			&& (int)DrnBuildRefusal.Lockdown == 11 && (int)DrnBuildRefusal.CityProperty == 10 && (int)DrnBuildRefusal.NotYours == 9,
			"CityProperty stays code 10 and NotYours 9; Lockdown 11, TooLarge 12, NoFunds 13, PropLimit 14, WireLimit 15, ToolJob 16, PlayerBuildsOnly 17 and TurretNotAllowed 18 are appended, TurretNotAllowed the highest" );
		var notice = Source( "DrnBuildRefusalNotice.cs" );
		check( notice.Contains( "DrnBuildRefusal.CityProperty => \"That belongs to the city. Only staff can move or change it.\"," )
			&& notice.Contains( "DrnBuildRefusal.NotYours => \"That belongs to another player.\"," ),
			"the city and other-player refusals read as agreed" );
		check( notice.Contains( "DrnBuildRefusal.Lockdown => \"City lockdown: spawning is suspended.\"," )
			&& notice.Contains( "DrnBuildRefusal.TooLarge => \"That is too big for this city.\"," )
			&& notice.Contains( "DrnBuildRefusal.NoFunds => \"You can't afford that.\"," )
			&& notice.Contains( "DrnBuildRefusal.PropLimit => \"You've reached this city's prop limit. Remove something first.\"," )
			&& notice.Contains( "DrnBuildRefusal.WireLimit => \"Wiring is unavailable.\"," ),
			"the lockdown, size, spawn-cost, prop-limit and wiring-limit refusals read as agreed (4899850, 165b8f9, 5cf2b11f, 59780900)" );
		check( notice.Contains( "DrnBuildRefusal.ToolJob => \"Your job can't use that tool.\"," )
			&& notice.Contains( "DrnBuildRefusal.PlayerBuildsOnly => \"That tool only works on things players built.\"," ),
			"the job and player-builds-only refusals read as agreed" );
		// Sign and Surface: the rule and both host wrappers in the Buildkit binding.
		check( script.Split( "DrnAddonTools.PlayerBuild( target ) && Kit.MayBuild( caller, target, duplicate )" ).Length == 3
			&& script.Contains( "SignBuildGuard.Use( new DrnSignRule { Kit = this } );" )
			&& script.Contains( "SurfaceBuildGuard.Use( new DrnSurfaceRule { Kit = this } );" ),
			"Sign and Surface ask for a player's build as well as building rights" );
		check( InOrder( script, "DrnSignHost.Bind();", "DrnSurfaceHost.Bind();", "if ( bound.IsValid()" ),
			"the two hosts are bound every frame, before the once-per-scene part" );
		check( InOrder( script, "if ( owner is null ) DrnAddonTools.AwaitOwner( screen );", "DrnAddonTools.AwaitOwner( look );", "DrnSurfaceHost.Bind();", "Recheck();",
			"if ( bound.IsValid()", "DrnAddonTools.Claimed()", "screen.Admitted = false;", "look.Admitted = false;" ),
			"a sign or look that arrives without an owner is checked again once a player owns it" );
		check( script.Contains( "policy.AllowSurface = false;" ) && script.Contains( "policy.Ranges.MinOpacity = DrnAddonTools.MinOpacity( \"\" );" )
			&& DrnToolPolicy.MinSurfaceOpacity >= 0.5f, "Surface can't change physics or make a prop invisible" );
		var report = Member( Source( "DrnBuildRefusals.Targets.cs" ), "internal static void ReportTarget( GameObject target )" );
		check( report.Contains( "#if SERVER" ) && InOrder( report, "caller is null || caller.IsHost", "root.Tags.Has( \"world\" ) ) return;",
				"pawn.Health <= 0 ) return;", "!TargetingModes.Contains( mode.GetType().Name ) ) return;", "> ReachSquared ) return;",
				"if ( target.HasAccess( caller ) ) return;", "Send( caller, DrnCityLock.IsCity( target ) ? DrnBuildRefusal.CityProperty : DrnBuildRefusal.NotYours );" ),
			"a reported target is refused only after the host repeats Sandbox's access check for a live, in-reach targeting tool; city objects say CityProperty, others NotYours" );

		// Undo (replaces the removed LocalMaterial pin): only your own objects, others stay and you are told.
		var keep = Member( undo, "internal HashSet<GameObject> KeepForeign( Connection client, IEnumerable<GameObject> objects )" );
		check( keep.Contains( "if ( !Networking.IsHost || client is null || !Enabled ) return kept;" )
			&& keep.Contains( "if ( !go.IsValid() || OwnerAccount( go ) is not { } owner ) continue;" )
			&& keep.Contains( "if ( owner == account && !IsPaid( go ) ) continue;" )
			&& InOrder( keep, "kept.Add( go );", "stack.Remove( go );" ),
			"undo keeps objects the ledger gives to someone else or that were bought, and drops them from the undo history; untracked tool parts stay in the entry" );
		var onUndo = Member( undo, "void Global.IUndoEvents.OnUndo( UndoEvent e )" );
		check( InOrder( onUndo, "var kept = KeepForeign( e.Client, e.Objects );", "if ( !CanRemoveUndoGroup( e.Client, rest ) ) e.Cancelled = true;",
				"else if ( kept.Count > 0 && e.Client is { } client ) UndoKeptForeign?.Invoke( client );" ),
			"an undo removes the rest of the entry and tells the player when something was kept; a rope to someone else's object vetoes it" );
		check( undo.Contains( "Active( client ) && CanRemoveTree( root, go => AttributedTo( go, (long)client.SteamId ) )" ),
			"rope cleanup requires the active creator for the entire removal tree" );
	}
}
