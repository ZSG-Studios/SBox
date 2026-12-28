// The grants players save through Parties, on top of stock ownership: real DrnPropGrants over the real PartyBook.
static class SavedGrantChecks
{
	public static void Run( Action<bool, string> check )
	{
		City city = null;
		void Fresh()
		{
			city = new City();
			city.Scene.Systems = [new DrnPropGrants( city.Scene )];
		}
		bool Stock() => city.Prop.HasAccess( city.Guest );
		bool As( DrnPartyPermission right ) => DrnPropGrants.HasAccess( city.Prop, city.Guest, right );
		bool Remove() => city.Prop.Allows( "delete", city.Guest );
		void Grant( DrnPartyPermission rights ) => DrnParties.Book.SetGrant( 1, 2, "Guest", rights, DrnParties.Policy );

		// Removal takes what a rope or spring cleanup drags along, so that needs the right too; allowed rights are reported.
		Fresh();
		var used = new List<string>();
		DrnPropGrants.Used = ( actor, target, action ) => used.Add( action );
		Grant( DrnPartyPermission.Delete );
		check( Remove() && used.Count > 0 && used.All( a => a == "Delete" ), "an allowed removal is reported as Delete" );
		var stranger = city.Join( 9 );
		var tied = new GameObject();
		tied.Add<Ownable>().Owner = stranger;
		BuildLedger.Attached[city.Prop] = tied;
		used.Clear();
		city.Refused = DrnBuildRefusal.None;
		RealTime.NowDouble += 5;
		check( !Remove(), "a prop tied to someone else's cannot be removed with it" );
		check( city.Refused == DrnBuildRefusal.NotYours, "a refused removal says why" );
		BuildLedger.Attached.Clear();
		DrnPropGrants.Used = null;

		// The plain cases of the Remover's question: your own, someone else's, an admin, the city's.
		Fresh();
		bool Ask( Connection caller ) => city.Prop.Allows( "delete", caller );
		check( Ask( city.Owner ), "the owner removes their own prop" );
		city.Refused = DrnBuildRefusal.None;
		RealTime.NowDouble += 5;
		check( !Ask( city.Guest ) && city.Refused == DrnBuildRefusal.NotYours, "another player is refused and told it is not theirs" );
		city.Guest.Admin = true;
		check( Ask( city.Guest ), "an admin removes it" );
		city.Guest.Admin = false;
		DrnCityLock.City.Add( city.Prop );
		city.Refused = DrnBuildRefusal.None;
		RealTime.NowDouble += 5;
		check( !Ask( city.Guest ) && city.Refused == DrnBuildRefusal.CityProperty, "a city object is refused and named as the city's" );
		DrnCityLock.City.Clear();

		var map = new GameObject();
		map.Add<MapInstance>();
		check( !DrnSafeguardBridge.Inspector( map, city.Guest, "collisions" ), "a player cannot switch the whole map's collisions off" );

		var piece = new GameObject();
		piece.Tags.Add( "world" );
		check( !DrnSafeguardBridge.Inspector( piece, city.Guest, "collisions" ) && !DrnSafeguardBridge.MayRestyle( piece, city.Guest ),
			"a player cannot uncollide or repaint a map piece" );
		city.Guest.IsHost = true;
		check( DrnSafeguardBridge.MayRestyle( piece, city.Guest ), "the host still can" );
		city.Guest.IsHost = false;
		check( DrnSafeguardBridge.MayRestyle( new GameObject(), city.Guest ), "anything that is not the map is left to the owner rule" );

		// An object with no owner record: this listener refuses.
		Fresh();
		var bare = new GameObject();
		var part = new GameObject { Parent = bare };
		bool Asked( Connection caller, GameObject target ) => target.Allows( "delete", caller );
		city.Refused = DrnBuildRefusal.None;
		RealTime.NowDouble += 5;
		check( part.HasAccess( city.Guest ) && !Asked( city.Guest, part ), "an object with no owner record cannot be removed, whatever allowed it" );
		check( city.Refused == DrnBuildRefusal.CityProperty, "and the refusal says it is the city's" );
		city.Guest.Admin = true;
		check( Asked( city.Guest, part ), "an admin still removes it" );
		city.Guest.Admin = false;
		city.Guest.IsHost = true;
		check( Asked( city.Guest, part ), "so does the host" );
		city.Guest.IsHost = false;
		Ownable.OwnershipChecks = false;
		check( Asked( city.Guest, part ), "with ownership checks off stock behaviour stays" );
		Ownable.OwnershipChecks = true;
		bare.Add<Ownable>().Owner = city.Guest;
		check( Asked( city.Guest, part ), "a part of the player's own build is theirs to remove" );

		Fresh();
		check( !Stock() && !As( DrnPartyPermission.Physgun ), "without a saved grant a stranger stays out" );

		Grant( DrnPartyPermission.Physgun );
		check( As( DrnPartyPermission.Physgun ) && !As( DrnPartyPermission.Tool ) && !As( DrnPartyPermission.Duplicate ) && !Stock(),
			"a physgun grant only picks up" );
		Grant( DrnPartyPermission.Tool );
		check( Stock() && !Remove() && !As( DrnPartyPermission.Physgun ) && !As( DrnPartyPermission.Duplicate ),
			"a tools grant opens stock tools and cannot remove, pick up or copy" );
		Grant( DrnPartyPermission.Delete );
		check( Remove() && !Stock(), "a delete grant removes and uses no other tool" );
		Grant( DrnPartyPermission.Physgun );
		check( !Remove(), "without delete the remover and inspector refuse" );
		Grant( DrnPartyPermission.Duplicate );
		check( As( DrnPartyPermission.Duplicate ) && DrnSafeguardBridge.Shared( city.Guest, city.Prop, true )
			&& !DrnSafeguardBridge.Shared( city.Guest, city.Prop, false ), "duplicate is its own right" );
		var foreign = new GameObject { Parent = city.Prop };
		foreign.Add<Ownable>().Owner = stranger;
		city.Prop.Children.Add( foreign );
		check( !DrnSafeguardBridge.Shared( city.Guest, city.Prop, true ), "a grant never covers another player's part" );
		city.Prop.Children.Clear();
		Grant( DrnPartyPermission.Use );
		check( DrnSafeguardBridge.UseAllows( city.Guest, city.Prop ) && !Stock(), "use opens the keypad and nothing else" );
		Grant( DrnPartyPermission.Physgun );
		As( DrnPartyPermission.Physgun );
		check( !Stock(), "a named question does not leak into the next one" );
		Grant( DrnPartyPermission.None );
		check( !As( DrnPartyPermission.Physgun ), "a removed grant ends at once" );

		DrnParties.Book.AddFriend( 1, 2, "Guest", DrnParties.Policy );
		DrnParties.Book.SetFriendsGrant( 1, DrnPartyPermission.Duplicate );
		check( As( DrnPartyPermission.Duplicate ), "the friends grant reaches a friend" );
		DrnParties.Book.RemoveFriend( 1, 2 );
		check( !As( DrnPartyPermission.Duplicate ), "and stops when they are removed" );

		DrnParties.Book.Create( 1, "Owner", "Crew", DrnParties.Policy, 100 );
		var party = DrnParties.Book.PartyOf( 1 );
		DrnParties.Book.Invite( 1, "Owner", 2, DrnParties.Policy, 100 );
		DrnParties.Book.Accept( 2, "Guest", party.Id, DrnParties.Policy, 101 );
		check( As( DrnPartyPermission.Physgun ) && As( DrnPartyPermission.Tool ) && !As( DrnPartyPermission.Delete ) && !As( DrnPartyPermission.Duplicate ),
			"party members get the party set, which never includes delete or duplicate by default" );
		DrnParties.Book.Leave( 2 );
		check( !As( DrnPartyPermission.Physgun ), "leaving the party ends it" );

		// Saved per account: a restart and a rejoin keep the grant.
		Grant( DrnPartyPermission.Tool | DrnPartyPermission.Delete );
		DrnParties.Load();
		Connection.All.Clear();
		Player.Pawns.Clear();
		var owner = city.Join( 1 );
		var guest = city.Join( 2 );
		city.Prop.GetComponent<Ownable>().Owner = owner;
		check( city.Prop.HasAccess( guest ), "saved grants come back after a restart and rejoin" );
		Connection.All.Remove( owner );
		check( city.Prop.HasAccess( guest ) && !city.Prop.HasAccess( stranger ), "what the owner shared holds while they are away, for those only" );
		Connection.All.Add( owner );
		check( DrnSafeguardBridge.Shared( owner, city.Prop, false ), "a builder who came back works on their own build" );
		Connection.All.Remove( owner );

		// A business's Build permission inside its site (B-19): pick up and use tools, never remove, copy or use.
		Fresh();
		Grant( DrnPartyPermission.None );
		GameManager.Current = new GameManager();
		GameManager.Current.Interior.Add( (1, 2) );
		check( As( DrnPartyPermission.Physgun ) && As( DrnPartyPermission.Tool ) && Stock(), "staff may pick up and use tools inside the business" );
		check( !Remove() && !As( DrnPartyPermission.Duplicate ) && !DrnSafeguardBridge.UseAllows( city.Guest, city.Prop ),
			"the business never gives remove, copy or use" );
		DrnCityLock.City.Add( city.Prop );
		check( !As( DrnPartyPermission.Physgun ) && !Stock(), "nor anything on a city object" );
		DrnCityLock.City.Remove( city.Prop );
		GameManager.Current.Interior.Clear();
		check( !As( DrnPartyPermission.Physgun ) && !Stock(), "outside the business nothing is given" );
		GameManager.Current = null;

		void Closed( Action change, string label )
		{
			Fresh();
			Grant( DrnPartyPermission.All );
			check( Stock(), label + " (control)" );
			change();
			check( !Stock() && !As( DrnPartyPermission.Physgun ), label );
		}
		Closed( () => DrnCityLock.City.Add( city.Prop ), "a city object is never shared" );
		Closed( () => BuildLedger.Paid.Add( city.Prop ), "a paid object is never shared" );
		Closed( () => RpConfig.Current.PropProtection = false, "protection off leaves stock behaviour" );
		Closed( () => RpConfig.Current.Building = false, "Building off stops grants" );
		Closed( () => city.Prop.Add<Player>(), "a player is never shared" );
		Closed( () => BuildLedger.Missing = true, "no ledger, no grant" );
		Closed( () => Connection.All.Remove( city.Guest ), "a player who left holds nothing" );
	}
}
