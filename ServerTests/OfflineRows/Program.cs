using DarkRPNext;
using DarkRPNext.Client;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( "FAILED: " + what );
		checks++;
	}
	// The card members the engine would call.
	T Call<T>( object card, string name, params object[] args ) => (T)card.GetType()
		.GetMethod( name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public )
		.Invoke( card, args );
	T Get<T>( object card, string name )
	{
		const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
		return card.GetType().GetProperty( name, all ) is { } p ? (T)p.GetValue( card ) : (T)card.GetType().GetField( name, all ).GetValue( card );
	}
	long Unix() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
	int checkedAt = 0;
	void Row( string id ) { Console.WriteLine( $"{id}: {checks - checkedAt} checks" ); checkedAt = checks; }

	// ---- C-01: who gets the "just spoke" mark, for how long, and which lines raise it.
	var scene = (DrnCommsHost.Current = new DrnCommsHost()).Scene;
	Connection Join( long account, float x )
	{
		var c = new Connection { SteamId = new( account ) };
		Connection.All.Add( c );
		scene.Players.Add( new Player { WorldPosition = new( x, 0, 0 ), Network = new() { Owner = c } } );
		return c;
	}
	var speaker = Join( 1, 0 );
	var beside = Join( 2, 100 );
	var room = Join( 3, 500 );
	var street = Join( 4, 1200 );
	var far = Join( 5, 4000 );
	var policy = new ChatPolicy();
	Connection[] Say( bool team = false, bool aside = false, bool emote = false, bool action = false, bool description = false, bool whisper = false, bool yell = false )
	{
		Rpc.Last = null;
		ChatPulse.Run( speaker, policy, team, aside, emote, action, description, whisper, yell );
		return Rpc.Last;
	}
	bool Only( Connection[] got, params Connection[] want ) => got is not null && got.Length == want.Length && want.All( got.Contains );

	RealTime.NowDouble = 100;
	Check( !DrnComms.JustSpoke( speaker.Id ), "no mark before anyone speaks" );
	Check( Only( Say(), speaker, beside, room ), "a nearby line marks the speaker for players in proximity range only" );
	Check( DrnComms.JustSpoke( speaker.Id ) && !DrnComms.JustSpoke( beside.Id ), "only the speaker is marked" );
	RealTime.NowDouble = 103.9;
	Check( DrnComms.JustSpoke( speaker.Id ), "still shown inside the pulse" );
	RealTime.NowDouble = 104;
	Check( !DrnComms.JustSpoke( speaker.Id ), "gone when SpeechPulseSeconds have passed" );
	Check( Only( Say( whisper: true ), speaker, beside ), "a whisper reaches the whisper range (plus 64 units)" );
	Check( Only( Say( yell: true ), speaker, beside, room, street ), "a yell reaches the yell range" );
	foreach ( var (name, got) in new[] { ("team", Say( team: true )), ("aside", Say( aside: true )), ("emote", Say( emote: true )), ("action", Say( action: true )), ("description", Say( description: true )) } )
		Check( got is null, $"a {name} line raises no mark" );
	RealTime.NowDouble = 200;
	DrnCommsHost.rules.SpeechPulseSeconds = 0;
	Check( Say() is null && !DrnComms.JustSpoke( speaker.Id ), "pulse 0 switches the mark off" );
	DrnCommsHost.rules.SpeechPulseSeconds = 4;
	DrnCommsHost.Active = false;
	Check( Say() is null, "an inactive host sends nothing" );
	DrnCommsHost.Active = true;
	Row( "C-01" );

	// ---- U4-12 (also U3-46): what the door label says about ownership, price and lock state.
	(string, string) Door( PropertyDoorOwnership o, string owner = null, int price = 0, bool locked = false ) => DoorLabel.Describe( o, owner, price, locked );
	Check( Door( PropertyDoorOwnership.ForSale, price: 2500 ) == ("For sale · $2.5K", "for-sale"), "for sale with its price" );
	Check( Door( PropertyDoorOwnership.ForSale ) == ("For sale", "for-sale"), "no listed price shows no amount" );
	Check( Door( PropertyDoorOwnership.Owned, " Sam " ) == ("Owned by Sam", "owned"), "the owner is named" );
	Check( Door( PropertyDoorOwnership.Owned, "  " ) == ("Owned", "owned"), "an offline owner is not invented" );
	Check( Door( PropertyDoorOwnership.City, "Sam", 10 ) == ("City property", "city"), "city property names no owner or price" );
	Check( Door( PropertyDoorOwnership.Unknown, "Sam", 10 ) == ("Ownership unavailable", "unknown"), "unknown ownership says so" );
	Check( Door( PropertyDoorOwnership.Owned, "Sam", locked: true ) == ("Owned by Sam · Locked", "owned"), "lock state is shown" );
	Row( "U4-12/U3-46" );

	// ---- U4-20: the custody card (time left and reason, from host status only) and the wanted card.
	DrnGovernmentStatus Status( int custody, string why, params DrnWarrantRow[] warrants ) =>
		new( 0, "", 0, DrnEmergencyKind.None, "", 0, custody, why, false, false, false, 0, 0, Array.Empty<DrnPermitRow>(), Array.Empty<DrnCityAnnouncement>(), warrants );
	RealTime.NowDouble = 1000;
	GameManager.Sent.Clear();
	var custody = new DrnCustodyCard();
	Check( !Get<bool>( custody, "Showing" ), "hidden before the host says anything" );
	custody.Tick();
	custody.Tick();
	Check( GameManager.Sent.Count == 1, "reads once on mount, not every tick" );
	RealTime.NowDouble = 1010;
	custody.Tick();
	Check( GameManager.Sent.Count == 2, "an unanswered read is retried after 10 s" );
	GameManager.Status( Status( 90, "  Assault  " ) );
	Check( Get<bool>( custody, "Showing" ) && Get<int>( custody, "Remaining" ) == 90 && Get<string>( custody, "reason" ) == "Assault", "custody time and trimmed reason from the reply" );
	Check( DrnCustodyCard.Clock( 90 ) == "1:30" && DrnCustodyCard.Clock( 5 ) == "0:05" && DrnCustodyCard.Clock( 3725 ) == "1:02:05" && DrnCustodyCard.Clock( -3 ) == "0:00", "clock format" );
	RealTime.NowDouble += 30.2;
	Check( Get<int>( custody, "Remaining" ) == 60, "counts down between replies, rounding up" );
	custody.Tick();
	Check( GameManager.Sent.Count == 2, "no polling while the count runs" );
	GamePreferences.DrawHud = false;
	Check( !Get<bool>( custody, "Showing" ), "hidden with the HUD off" );
	GamePreferences.DrawHud = true;
	RealTime.NowDouble = 1010 + 90;
	Check( !Get<bool>( custody, "Showing" ), "hidden when its own count runs out" );
	RealTime.NowDouble = 1010 + 90 + 3;
	custody.Tick();
	Check( GameManager.Sent.Count == 3, "confirms once after expiry if no push came" );
	GameManager.Status( Status( 60, "Theft" ) );
	GameManager.Status( Status( 0, "Theft" ) );
	Check( !Get<bool>( custody, "Showing" ) && Get<string>( custody, "reason" ) is null, "an early release clears the card and its reason" );
	RealTime.NowDouble += 1000;
	custody.Tick();
	Check( GameManager.Sent.Count == 3, "nothing more is asked once free" );
	custody.OnDeleted();
	GameManager.Status( Status( 50, "x" ) );
	Check( !Get<bool>( custody, "Showing" ), "a removed card stops listening" );

	Connection.Local = beside;
	var wanted = new DrnWantedCard();
	DrnWanted.Update( new DrnWarrantRow[] { new( 2, "Bea", "Robbery", "Officer Lee", Unix() + 600 ), new( 3, "Cy", "x", "y", Unix() + 600 ) } );
	wanted.Tick();
	Check( Get<DrnWarrantRow?>( wanted, "warrant" ) is { Account: 2, Reason: "Robbery", IssuedBy: "Officer Lee" }, "the wanted card shows the local player's own warrant" );
	DrnWanted.Update( new DrnWarrantRow[] { new( 2, "Bea", "Robbery", "Officer Lee", Unix() - 1 ) } );
	wanted.Tick();
	Check( Get<DrnWarrantRow?>( wanted, "warrant" ) is null, "an expired warrant is not shown" );
	DrnWanted.Update( new DrnWarrantRow[] { new( 3, "Cy", "x", "y", Unix() + 600 ) } );
	wanted.Tick();
	Check( Get<DrnWarrantRow?>( wanted, "warrant" ) is null, "another player's warrant is not shown" );
	Row( "U4-20" );

	// ---- U4-27: the downed card and a medic's care offer. Buttons and keys only send requests; the host answers.
	RealTime.NowDouble = 5000;
	GameManager.Sent.Clear();
	var downed = new DrnDownedCard();
	downed.Tick();
	Check( Get<DrnDownedState?>( downed, "state" ) is null && downed.Style.PointerEvents == PointerEvents.None, "nothing without a downed state" );
	GameManager.LocalDowned = new DrnDownedState( true, Unix() + 30, Unix() + 90, false, default, "", 0, 75, true );
	downed.Tick();
	Check( Get<DrnDownedState?>( downed, "state" ) is { Downed: true, CallFee: 75 } && downed.Style.PointerEvents == PointerEvents.All, "a downed player gets a clickable card" );
	Call<object>( downed, "CallEms" );
	Call<object>( downed, "CallEms" );
	Call<object>( downed, "GiveUp" );
	Check( GameManager.Sent.Count == 1 && GameManager.Sent[0].What == "call" && Get<bool>( downed, "busy" ), "one request in flight at a time" );
	GameManager.Result( Guid.NewGuid(), DrnMedicalRefusal.NoResponders, "other" );
	Check( Get<bool>( downed, "busy" ) && Get<string>( downed, "problem" ) is null, "another request's reply is ignored" );
	GameManager.Result( GameManager.Sent[0].Request, DrnMedicalRefusal.NoResponders, " " );
	Check( !Get<bool>( downed, "busy" ) && Get<string>( downed, "problem" ) == DrnMedicalText.Reason( DrnMedicalRefusal.NoResponders ), "a refusal shows its reason and unlocks" );
	Call<object>( downed, "CancelCall" );
	Check( GameManager.Sent[^1].What == "cancel" && Get<string>( downed, "problem" ) is null, "cancel is its own request and clears the old message" );
	RealTime.NowDouble += 5.1;
	downed.Tick();
	Check( !Get<bool>( downed, "busy" ), "buttons unlock after 5 s without a reply" );
	Call<object>( downed, "GiveUp" );
	Check( GameManager.Sent[^1].What == "giveup", "Respawn now asks the host" );
	GameManager.LocalDowned = null;
	downed.Tick();
	Check( Get<DrnDownedState?>( downed, "state" ) is null && !Get<bool>( downed, "busy" ) && downed.Style.PointerEvents == PointerEvents.None, "release clears the card and its pending request" );

	GameManager.Sent.Clear();
	var offers = new DrnCareOffer();
	DrnControls.Labels[DrnControl.MedicalAccept] = "Y";
	DrnControls.Down.Add( DrnControl.MedicalAccept );
	offers.Tick();
	Check( GameManager.Sent.Count == 0 && !Get<bool>( offers, "Showing" ), "the accept key does nothing without an offer" );
	Check( Call<string>( offers, "KeyHint" ) == "Y Accept · rp_medical_decline Decline", "the hint names the bound key, or the command when Off" );
	var offer = new DrnMedicalOffer( Guid.NewGuid(), 9, "Doc", "Hospital", DrnMedicalService.Heal, "Heal", 40, Unix() + 30 );
	GameManager.LocalMedicalOffer = offer;
	DrnControls.Down.Clear();
	offers.Tick();
	Check( Get<bool>( offers, "Showing" ) && GameManager.Sent.Count == 0 && offers.Style.PointerEvents == PointerEvents.None, "an offer shows, takes no mouse and answers nothing by itself" );
	DrnControls.Down.Add( DrnControl.MedicalAccept );
	DrnControls.Down.Add( DrnControl.MedicalDecline );
	offers.Tick();
	offers.Tick();
	Check( GameManager.Sent.Count == 1 && GameManager.Sent[0] is { What: "answer", Accept: true } && GameManager.Sent[0].Target == offer.Id, "one answer for that offer while in flight" );
	DrnControls.Down.Clear();
	GameManager.Result( GameManager.Sent[0].Request, DrnMedicalRefusal.NotEnoughMoney );
	Check( Get<string>( offers, "problem" ) == DrnMedicalText.Reason( DrnMedicalRefusal.NotEnoughMoney ), "a refused payment is explained" );
	GameManager.LocalMedicalOffer = offer with { Id = Guid.NewGuid() };
	DrnControls.Down.Add( DrnControl.MedicalDecline );
	offers.Tick();
	Check( Get<string>( offers, "problem" ) is null && GameManager.Sent[^1] is { What: "answer", Accept: false }, "a new offer drops the old message and can be declined" );
	GameManager.LocalMedicalOffer = offer with { Id = Guid.NewGuid(), ExpiresUnix = Unix() - 1 };
	var before = GameManager.Sent.Count;
	offers.Tick();
	Check( !Get<bool>( offers, "Showing" ) && GameManager.Sent.Count == before, "an expired offer is hidden and cannot be answered" );
	Row( "U4-27" );

	Console.WriteLine( $"OfflineRows: {checks} checks passed." );
} );
