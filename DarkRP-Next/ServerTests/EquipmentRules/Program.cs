using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string name )
	{
		checks++;
		if ( !ok ) throw new Exception( name );
	}
	static DrnItemDefinition Gear( string id, string slot, int armor, string job, params (string, int)[] resist ) => new()
	{
		Id = id, Category = DrnItemCategories.Armor, Actions = DrnItemActions.Equip, Slot = slot, ArmorPoints = armor,
		Jobs = job is null ? [] : [job],
		Resistances = resist.ToDictionary( r => r.Item1, r => r.Item2 )
	};
	DrnItems.All["test.vest"] = Gear( "test.vest", "armor", 50, "drn.police", ("fall", 40), ("explosion", 20) );
	DrnItems.All["test.boots"] = Gear( "test.boots", "special", 0, null, ("fall", 30), ("shock", 60) );

	var game = new GameManager();
	var owner = new Connection { SteamId = new() { Value = 1 } };
	game.Accounts.Profiles[owner.Id] = new Profile( 1, JobId.Police, 1, new() { ["test.vest"] = 1, ["test.boots"] = 1 } );
	var session = game.sessions[owner.Id] = new GameManager.Session();
	var ids = new Queue<Guid>( [Guid.NewGuid(), Guid.NewGuid()] );
	game.Stored = DrnEquipmentState.Empty.Equip( "armor", "test.vest", Guid.Empty, 1, _ => 50, ids.Dequeue, out _ );
	game.Stored = game.Stored.Equip( "special", "test.boots", Guid.Empty, 1, _ => 0, ids.Dequeue, out _ );

	Player Life() => new() { Scene = game.Scene, Network = { Owner = owner } };
	float Hurt( Player pawn, float damage, params string[] tags )
	{
		var e = new Component.IDamageable.DamageEvent { Victim = pawn, AcceptedDamage = damage };
		foreach ( var tag in tags ) e.DamageInfo.Tags.Add( tag );
		game.Damaging( e );
		return e.AcceptedDamage;
	}

	// A new life: equipment is loaded, reconciled, attached and applied.
	var first = game.Live = Life();
	game.Spawned( first );
	Check( session.EquipmentPawn == first && game.Events.Contains( "attached" ), "spawn attaches the new pawn" );
	Check( Hurt( first, 100, "fall" ) == 60, "the highest fall resistance applies and values never stack" );
	Check( Hurt( first, 100, "shock" ) == 40 && Hurt( first, 100, "explosion" ) == 80, "each tag uses its own best value" );
	Check( Hurt( first, 100, "bullet" ) == 100, "combat damage is not reduced by resistances" );

	// Job change: the job-only vest is stored, its effects end, the job-free boots stay.
	game.Events.Clear();
	game.Accounts.Profiles[owner.Id] = game.Accounts.Profiles[owner.Id] with { Job = JobId.Citizen };
	game.Reconciles( owner, session );
	Check( session.Equipment.InSlot( "armor" ) is null && session.Equipment.InSlot( "special" ) is not null, "a job change stores only the ineligible item" );
	Check( game.Events.Contains( "armor:none" ) && game.Events.Contains( "update:Some equipment was removed" ), "armor is recalculated and the player told" );
	Check( Hurt( first, 100, "explosion" ) == 100 && Hurt( first, 100, "fall" ) == 70, "effects of the stored item are gone" );
	Check( game.Accounts.Profiles[owner.Id].Inventory["test.vest"] == 1, "the stored item stays owned, neither lost nor copied" );

	// Respawn: effects are recalculated for the new pawn and leave the old one.
	var second = game.Live = Life();
	first.Health = 0;
	game.Spawned( second );
	Check( Hurt( second, 100, "fall" ) == 70 && Hurt( first, 100, "fall" ) == 100, "respawn moves the effects to the new pawn" );

	// A record the host has not reconciled against the current profile protects nobody.
	game.Accounts.Profiles[owner.Id] = game.Accounts.Profiles[owner.Id] with { Sequence = 9 };
	Check( Hurt( second, 100, "fall" ) == 100, "no effect from a stale reconcile" );
	game.Reconciles( owner, session );
	Check( Hurt( second, 100, "fall" ) == 70, "the next reconcile restores it" );

	// R-66: the return to Citizen used for away players.
	var job = game.Accounts.Profiles[owner.Id];
	game.Accounts.Profiles[owner.Id] = job with { Job = JobId.Police };
	game.Events.Clear();
	game.Accounts.FailCommit = true;
	Check( !game.Return( owner, "" ) && game.Accounts.Get( owner.Id ).Job == JobId.Police && game.Events.Count == 0, "a failed save keeps the job" );
	game.Accounts.FailCommit = false;
	Check( game.Return( owner, " Away. " ) && game.Accounts.Get( owner.Id ).Job == JobId.Citizen, "the player returns to Citizen" );
	Check( session.Route.Cancelled == 1 && game.Events.SequenceEqual( ["switch:drn.police>drn.citizen", "returned:drn.police", "reply:Away."] ), "route cancelled, listeners and reply run once" );
	Check( !game.Return( owner, "" ), "a Citizen is not returned again" );
	session.CustomJob = "addon.cook";
	Check( game.Return( owner, "" ) && session.CustomJob is null, "an addon job is cleared" );
	game.Ready = false;
	session.CustomJob = "addon.cook";
	Check( !game.Return( owner, "" ) && session.CustomJob == "addon.cook", "an unready profile is left alone" );

	// U2-23, U2-24: the engine events and the host tick still reach the hooks above. Source checks, not behaviour.
	static string Source( string name, [System.Runtime.CompilerServices.CallerFilePath] string here = "" ) =>
		File.ReadAllText( Path.Combine( Path.GetDirectoryName( here ), "../../Code/Roleplay/Modules/Equipment/Server", name ) );
	static string Body( string source, string signature )
	{
		var match = System.Text.RegularExpressions.Regex.Match( source, "\t" + System.Text.RegularExpressions.Regex.Escape( signature ) + @"(?s).*?\r?\n\t\}" );
		return match.Success ? match.Value : throw new Exception( "not found: " + signature );
	}
	var routes = Source( "DrnEquipmentSystem.Server.cs" );
	var host = Source( "GameManager.Equipment.Server.cs" );
	Check( routes.Contains( "Manager()?.EquipmentDamaging( e )" ), "damage events reach the protection hook" );
	Check( routes.Contains( "Manager()?.EquipmentSpawned( player )" ), "spawn events reach the spawn hook" );
	Check( routes.Contains( "Manager()?.EquipmentDied( player )" ), "death events reach the death hook" );
	Check( routes.Contains( "Listen( Stage.StartUpdate, 1, () => Advance()" ) && routes.Contains( "manager.AdvanceEquipment();" ), "the dedicated server ticks equipment" );
	Check( routes.Contains( "served?.SaveWearOnShutdown()" ), "shutdown saves wear" );
	var tick = Body( host, "internal void AdvanceEquipment()" );
	Check( tick.IndexOf( "SampleWear( session, session.EquipmentPawn, false )", StringComparison.Ordinal ) is >= 0 and var sampled
		&& sampled < tick.IndexOf( "ReconcileEquipment( owner, session, false )", StringComparison.Ordinal ), "each tick samples wear, then reconciles (a job change is picked up)" );
	Check( Body( host, "internal void EquipmentDied( Player player )" ).Contains( "SampleWear( session, player, true )" ), "death keeps the armor the pawn had left" );
	Check( Body( host, "internal void SaveWearOnShutdown()" ).Contains( "SampleWear( session, session.EquipmentPawn, true )" ), "shutdown samples before saving" );

	Console.WriteLine( $"EquipmentRules: {checks} checks passed" );
} );
