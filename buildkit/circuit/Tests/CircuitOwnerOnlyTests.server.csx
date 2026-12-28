/// <summary>A second player can't change what protects a door, with prop protection off or on.</summary>
public static class CircuitOwnerOnlyTests
{
	const string NotYours = "circuit.refuse.not_yours";
	const string SecretOwner = "circuit.refuse.secret_owner";

	public static string Run()
	{
		var guest = Connection.All.FirstOrDefault( peer => !peer.IsHost );
		if ( !Networking.IsHost || Connection.Local is null || guest is null ) return "requires a host and a second player";
		var check = new CircuitCheck();
		// Scripts can't set a console variable, so run this once with sandbox.ownership.checks off and once on.
		// With Safeguard in the game its own rule refuses a second player everywhere, prop protection off or not.
		// Circuit's lock has to hold without it, and must lock nothing else.
		var saved = CircuitBuildGuard.Current();
		CircuitBuildGuard.Install( ( caller, target, duplicate ) => true );
		try
		{
			Constant( check, guest );
			PinChain( check, guest, Ownable.OwnershipChecks );
			Away( check, guest );
			Cut( check );
			Secret( check, guest );
		}
		finally
		{
			CircuitBuildGuard.Install( saved );
		}
		return $"prop protection {(Ownable.OwnershipChecks ? "on" : "off")}: {check.Result()}";
	}

	static void Constant( CircuitCheck check, Connection guest )
	{
		var rig = new CircuitTestRig();
		try
		{
			var constant = (CircuitConstant)Own( rig, "input.constant" );
			check.True( constant.MayChange( Connection.Local ), "the owner may change a Constant" );
			check.True( !constant.MayChange( guest ), "a second player may not" );

			Ownable.Set( constant.GameObject, guest );
			check.True( constant.MayChange( guest ) && constant.MayChange( Connection.Local ), "their own Constant, and the server host, as before" );

			// A wire's own change is not an edit, so it works whoever owns the Constant.
			constant.Value = 1234;
			check.True( constant.MakeSecret() && constant.Secret && constant.Value == 0, "a wire makes it secret" );
			constant.Reopen();
			check.True( !constant.Secret && constant.Value == 1234, "and its undo opens it" );
		}
		finally
		{
			rig.Dispose();
		}
	}

	// Constant -> Join text -> keypad PIN, and a second Join wired in a ring with the first.
	static void PinChain( CircuitCheck check, Connection guest, bool checks )
	{
		var rig = new CircuitTestRig();
		try
		{
			var source = Own( rig, "input.constant" );
			var other = Own( rig, "input.constant" );
			var join = Own( rig, "gate.string_concat" );
			var ring = Own( rig, "gate.string_concat" );
			var free = Own( rig, "gate.string_concat" );
			var pad = Own( rig, "input.keypad" );
			CircuitSystem.Step( 0 );
			Wire( check, source, "Text", join, "A" );
			Wire( check, join, "Out", ring, "A" );
			Wire( check, ring, "Out", join, "B" );
			Wire( check, join, "Out", pad, "PIN" );
			Wire( check, other, "Text", free, "A" );
			CircuitSystem.Step( 0 );

			check.True( join.FeedsPin && ring.FeedsPin && source.FeedsPin, "every part behind the PIN is marked, rings included" );
			check.True( !free.FeedsPin && !other.FeedsPin && !pad.FeedsPin, "no other part is" );
			check.True( !join.MayEditSettings( guest ) && join.MayEditSettings( Connection.Local ), "only the owner or host sets a part that feeds a PIN" );
			check.True( free.MayEditSettings( guest ) && free.MayRewire( guest, "A" ), "a part that feeds no PIN behaves as before" );
			var jet = (CircuitForcePart)Own( rig, "physics.vector_thruster" );
			check.True( jet.MayEditSettings( guest ) && !jet.MaySwitch( guest ) && jet.MaySwitch( Connection.Local ),
				"only the owner or host switches a force part between its old and new rules" );
			check.True( !pad.MayRewire( guest, "PIN" ) && !join.MayRewire( guest, "A" ), "nor do its wires take another player" );

			check.Equal( NotYours, CircuitWiring.Unlink( guest, pad, "PIN" ), "a second player cannot cut the PIN's wire" );
			check.Equal( NotYours, CircuitWiring.Unlink( guest, join, "A" ), "or a wire behind it" );
			check.Equal( NotYours, CircuitWiring.Link( new CircuitLinkRequest
				{ Caller = guest, Source = other, Output = "Text", Target = pad, Input = "PIN", Group = 9300 } ).Reason, "or wire their own value in" );
			check.True( pad.IsWired( "PIN" ) && join.IsWired( "A" ), "the wires are still there" );
			if ( !checks ) check.Equal( null, CircuitWiring.Unlink( guest, free, "A" ), "other wires follow Sandbox's rules, as before" );

			check.Equal( null, CircuitWiring.Unlink( Connection.Local, pad, "PIN" ), "the owner cuts it" );
			CircuitSystem.Step( 0 );
			check.True( !join.FeedsPin && !source.FeedsPin && join.MayEditSettings( guest ), "and the parts are free again" );
		}
		finally
		{
			rig.Dispose();
		}
	}

	// The owner leaves before anyone tried an edit. Sandbox names no owner for a player who left, and gives
	// the parts back when they return: clearing and setting the owner stand in for both.
	static void Away( CircuitCheck check, Connection guest )
	{
		var rig = new CircuitTestRig();
		try
		{
			var other = rig.Spawn( "input.constant" );
			var source = rig.Spawn( "input.constant" );
			var join = rig.Spawn( "gate.string_concat" );
			var pad = rig.Spawn( "input.keypad" );
			Wire( check, source, "Text", join, "A" );
			Wire( check, join, "Out", pad, "PIN" );
			CircuitSystem.Step( 0 );
			check.True( join.FeedsPin && join.MayEditSettings( guest ) && join.MayRewire( guest, "A" ) && pad.MayRewire( guest, "PIN" ),
				"parts nobody ever owned stay open, behind a PIN too" );

			var parts = new[] { source, join, pad };
			foreach ( var part in parts ) Ownable.Set( part.GameObject, Connection.Local );
			CircuitSystem.Step( 0 );
			foreach ( var part in parts ) Ownable.Set( part.GameObject, null );
			CircuitSystem.Step( 0 );

			check.True( !join.MayEditSettings( guest ) && !source.MayEditSettings( guest ), "owner away: a second player sets nothing" );
			check.True( source is CircuitConstant constant && !constant.MayChange( guest ), "nor the Constant" );
			check.Equal( NotYours, CircuitWiring.Unlink( guest, join, "A" ), "owner away: they cut no wire behind the PIN" );
			check.Equal( NotYours, CircuitWiring.Unlink( guest, pad, "PIN" ), "nor the PIN's" );
			check.Equal( NotYours, CircuitWiring.Link( new CircuitLinkRequest
				{ Caller = guest, Source = other, Output = "Text", Target = join, Input = "B", Group = 9301 } ).Reason, "nor wire one in" );
			check.True( join.MayEditSettings( Connection.Local ) && join.MayRewire( Connection.Local, "A" ), "the host can" );

			foreach ( var part in parts ) Ownable.Set( part.GameObject, guest );
			check.True( join.MayEditSettings( guest ) && join.MayRewire( guest, "A" ) && pad.MayRewire( guest, "PIN" ), "the owner is back and can" );
			foreach ( var part in parts ) Ownable.Set( part.GameObject, null );
			check.True( !join.MayEditSettings( guest ), "and away again, locked again" );

			check.Equal( null, CircuitWiring.Unlink( Connection.Local, pad, "PIN" ), "the host cuts the PIN's wire" );
			CircuitSystem.Step( 0 );
			check.True( !join.FeedsPin && join.MayEditSettings( guest ) && join.MayRewire( guest, "A" ), "a part that feeds no PIN is open again" );
		}
		finally
		{
			rig.Dispose();
		}
	}

	// A typed PIN does not come back when the wire that replaced it goes.
	static void Cut( CircuitCheck check )
	{
		var rig = new CircuitTestRig();
		try
		{
			var pad = (CircuitKeypad)Own( rig, "input.keypad" );
			var source = Own( rig, "input.constant" );
			CircuitSystem.Step( 0 );
			CircuitKeypadHost.Hooks().Submit( new CircuitKeypadRequest
				{ Pad = pad, Caller = Connection.Local, Action = CircuitKeypad.Configure, Entry = 11111 } );
			Wire( check, source, "Text", pad, "PIN" );
			CircuitSystem.Step( 0 );
			check.Equal( null, CircuitWiring.Unlink( Connection.Local, pad, "PIN" ), "cut" );
			CircuitSystem.Step( 0 );
			CircuitKeypadHost.Hooks().Submit( new CircuitKeypadRequest
				{ Pad = pad, Caller = Connection.Local, Action = CircuitKeypad.Enter, Entry = 11111 } );
			check.True( !pad.Output( "Grant" ).IsOn, "the PIN typed before the wire never opens it again" );
		}
		finally
		{
			rig.Dispose();
		}
	}

	// A player the owner shares the build with, who passes every build check, reads no secret through it.
	static void Secret( CircuitCheck check, Connection guest )
	{
		var rig = new CircuitTestRig();
		try
		{
			var constant = (CircuitConstant)Own( rig, "input.constant" );
			var plain = (CircuitConstant)Own( rig, "input.constant" );
			constant.Message = "0420";
			constant.Secret = true;
			plain.Message = "hello";
			var gate = Own( rig, "gate.string_concat" );
			var free = Own( rig, "gate.string_concat" );
			var spare = Own( rig, "gate.string_concat" );
			var chip = (CircuitChipComponent)Own( rig, "chip" );
			var theirs = rig.Spawn( "gate.string_concat" );
			Ownable.Set( theirs.GameObject, guest );
			CircuitSystem.Step( 0 );
			Wire( check, constant, "Text", gate, "A" );
			Wire( check, plain, "Text", free, "A" );
			CircuitSystem.Step( 0 );

			check.Equal( SecretOwner, Try( guest, constant, theirs ), "the Constant wired into their part" );
			check.Equal( SecretOwner, Try( guest, gate, theirs ), "a part that has the secret, wired on" );
			check.Equal( SecretOwner, Try( guest, plain, gate ), "a wire of theirs into that part" );
			check.True( theirs.Wires.Count == 0 && gate.Wires.Count == 1, "nothing was wired" );

			var move = new CircuitRewireRequest { Caller = guest, OriginalTarget = free, OriginalSource = plain, OriginalOutput = "Text",
				OriginalInput = "A", Snapshot = CircuitCableView.Snapshot( free ), Shape = CircuitWireTool.Shape( null ),
				Source = constant, Output = "Text", Target = free, Input = "A", Group = 9310 };
			check.Equal( SecretOwner, CircuitWiring.Rewire( move ).Reason, "an existing wire moved to the Constant" );
			check.True( free.WireInto( "A" )?.Source == plain, "the wire is as it was" );

			var many = new CircuitBatch { Source = gate };
			many.Preview( spare, true );
			check.Equal( SecretOwner, CircuitWiring.Batch( new CircuitLinkRequest { Caller = guest, Source = gate, Target = spare,
				Inputs = new[] { "A" }, Preview = many.Ends, Group = 9311 } ).Reason, "matching names" );

			constant.Secret = true;
			check.True( !constant.MayChange( guest ) && !gate.MayEditSettings( guest ), "they change neither the Constant nor the part" );
			check.Equal( NotYours, CircuitWiring.Unlink( guest, gate, "A" ), "nor unplug it" );
			check.True( !gate.DescribeFor( guest ).Contains( "0420" ) && gate.DescribeFor( Connection.Local ).Contains( "0420" ), "the panel shows them stars, the owner the value" );

			chip.Source = "@inputs A:string\n";
			check.True( !CircuitSecrets.Keeps( chip, guest ), "a chip without the secret is open to them" );
			chip.Wires.Add( new CircuitWire { Format = 1, Source = gate, Output = "Out", Input = "A" } );
			check.True( CircuitSecrets.Keeps( chip, guest ), "one that is sent it takes no program of theirs" );
			chip.Wires.Clear();

			check.True( free.MayEditSettings( guest ) && free.MayRewire( guest, "A" ), "the rest of the build stays open" );
			Wire( check, gate, "Out", theirs, "A" );
			CircuitSystem.Step( 0 );
			check.True( !CircuitSecrets.Keeps( theirs, guest ) && theirs.MayRewire( guest, "A" ), "what the owner sends to their part is theirs" );
		}
		finally
		{
			rig.Dispose();
		}
	}

	static string Try( Connection caller, CircuitComponent source, CircuitComponent target ) =>
		CircuitWiring.Link( new CircuitLinkRequest { Caller = caller, Source = source, Output = source is CircuitConstant ? "Text" : "Out",
			Target = target, Input = "B", Group = 9309 } ).Reason;

	static CircuitComponent Own( CircuitTestRig rig, string id )
	{
		var part = rig.Spawn( id );
		Ownable.Set( part.GameObject, Connection.Local );
		return part;
	}

	static void Wire( CircuitCheck check, CircuitComponent source, string output, CircuitComponent target, string input ) =>
		check.Equal( null, CircuitWiring.Link( new CircuitLinkRequest
			{ Caller = Connection.Local, Source = source, Output = output, Target = target, Input = input } ).Reason, output + " to " + input );
}
