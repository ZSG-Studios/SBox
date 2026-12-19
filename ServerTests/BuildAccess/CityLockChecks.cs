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
		var undo = Source( "PropProtection.RopeUndo.Server.cs" );

		// Which roots the city claims.
		var placed = Member( locks, "internal static bool CityPlaced( GameObject root, PropProtection protection )" );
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
		check( InOrder( sweep, "!Networking.IsHost", "sinceSweep < 2", "!PropProtection.Enabled || Connection.Host is not { } city || Connection.Find( city.Id ) != city",
				"!seen.Add( root )", "if ( CityPlaced( root, protection ) ) Lock( root, city );" )
			&& sweep.Contains( "!Armed" ),
			"the host sweeps every two seconds, only while armed with Protection on and the host connection resolvable, each root once" );
		var lockBody = Member( locks, "private static void Lock( GameObject root, Connection city )" );
		check( InOrder( lockBody, "owner = root.AddComponent<Ownable>();", "owner.Owner = city;", "root.GetOrAddComponent<DrnCityLock>();",
				"root.Tags.Add( DrnCityLock.CityTag );" ),
			"locking makes the host connection the owner, adds the city lock and tags the root drn_city" );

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
		check( isCity.Contains( "!root.Tags.Has( CityTag ) ) return false;" )
			&& isCity.Contains( "return owner.IsValid() && Connection.Host is { } host && owner.OwnedBy( host.Id );" ),
			"IsCity needs both the drn_city tag and the host as owner (a listen host's own props are never city)" );
		var cleanup = Member( marker, "void ICleanupEvents.OnCleaningUp( CleanupEvent e )" );
		check( cleanup.Contains( "if ( e.Client is null || e.Objects is null || !Networking.IsHost || !Locked ) return;" )
			&& cleanup.Contains( "e.Objects.RemoveAll( go => go.IsValid() && go.Root == root );" ),
			"a player's own cleanup (the listen host included) never removes city objects; a map cleanup is left to Sandbox" );

		// Code 10 (20b3667) and the targeting report (db55dd4): Sandbox refuses tool RPCs silently, so the host repeats its check
		// for the object the client reported and names the reason; the client never picks it.
		// Protection 4899850 appended Lockdown (11) and TooLarge (12), 165b8f9 NoFunds (13, PropSpawnCost), 5cf2b11f PropLimit (14) and 59780900 WireLimit (15, MaxWireLinks); existing codes keep their numbers.
		check( DrnBuildRefusals.Highest == DrnBuildRefusal.WireLimit && (int)DrnBuildRefusal.WireLimit == 15 && (int)DrnBuildRefusal.PropLimit == 14 && (int)DrnBuildRefusal.NoFunds == 13 && (int)DrnBuildRefusal.TooLarge == 12
			&& (int)DrnBuildRefusal.Lockdown == 11 && (int)DrnBuildRefusal.CityProperty == 10 && (int)DrnBuildRefusal.NotYours == 9,
			"CityProperty stays code 10 and NotYours 9; Lockdown 11, TooLarge 12, NoFunds 13, PropLimit 14 and WireLimit 15 are appended, WireLimit the highest" );
		var notice = Source( "DrnBuildRefusalNotice.cs" );
		check( notice.Contains( "DrnBuildRefusal.CityProperty => \"That belongs to the city. Only staff can move or change it.\"," )
			&& notice.Contains( "DrnBuildRefusal.NotYours => \"That belongs to another player.\"," ),
			"the city and other-player refusals read as agreed" );
		check( notice.Contains( "DrnBuildRefusal.Lockdown => \"City lockdown: spawning is suspended.\"," )
			&& notice.Contains( "DrnBuildRefusal.TooLarge => \"That is too big for this city.\"," )
			&& notice.Contains( "DrnBuildRefusal.NoFunds => \"You can't afford that.\"," )
			&& notice.Contains( "DrnBuildRefusal.PropLimit => \"You've reached this city's prop limit. Remove something first.\"," )
			&& notice.Contains( "DrnBuildRefusal.WireLimit => \"You've reached this city's wiring limit.\"," ),
			"the lockdown, size, spawn-cost, prop-limit and wiring-limit refusals read as agreed (4899850, 165b8f9, 5cf2b11f, 59780900)" );
		var report = Member( Source( "DrnBuildRefusals.Targets.cs" ), "internal static void ReportTarget( GameObject target )" );
		check( report.Contains( "#if SERVER" ) && InOrder( report, "caller is null || caller.IsHost", "root.Tags.Has( \"world\" ) ) return;",
				"pawn.Health <= 0 ) return;", "!TargetingModes.Contains( mode.GetType().Name ) ) return;", "> ReachSquared ) return;",
				"if ( target.HasAccess( caller ) ) return;", "Send( caller, DrnCityLock.IsCity( root ) ? DrnBuildRefusal.CityProperty : DrnBuildRefusal.NotYours );" ),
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
		check( Regex.IsMatch( undo, @"internal bool CanUndo\( Connection actor, GameObject target \) =>\s*Active\( actor \) && target\.IsValid\(\) && !target\.IsDestroyed && target\.Scene == Scene\s*&& AttributedTo\( target, \(long\)actor\.SteamId \);" ),
			"CanUndo needs an active actor recorded as the object's creator and owner; shares never grant it" );
	}
}
