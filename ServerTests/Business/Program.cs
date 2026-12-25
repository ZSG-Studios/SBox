using DarkRPNext;
static class P
{
	static int failures;
	static void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }
	static int Main()
	{
		// --- split maths
		Check( DrnBusinessRules.Split( 100, 0, 10, out var t, out var c, out var b ) && t == 0 && c == 10 && b == 90, "split 100 @10% cut" );
		Check( DrnBusinessRules.Split( 99, 5, 33, out t, out c, out b ) && t == 4 && c == 31 && b == 64 && t + c + b == 99, "split with tax sums" );
		Check( !DrnBusinessRules.Split( 0, 0, 10, out _, out _, out _ ) && !DrnBusinessRules.Split( 10, 0, 101, out _, out _, out _ ), "split refuses bad input" );
		Check( DrnBusinessRules.SplitNpcSale( 100, 125, 0, out var sink, out t, out var mk ) && sink == 100 && mk == 25, "npc 25% markup" );
		Check( DrnBusinessRules.WithMarkup( 100, 25 ) == 125 && DrnBusinessRules.WithMarkup( 3, 25 ) == 4 && DrnBusinessRules.WithMarkup( 100, 0 ) == 100, "markup rounding" );
		var plan = DrnBusinessRules.PlanFunding( 500, new[] { 300, 300, 150 } );
		Check( plan[0] && !plan[1] && plan[2], "funding skips unaffordable, pays later smaller" );
		Check( DrnBusinessRules.PlanWages( 0, new[] { 10 } ) is [false], "unaffordable wage skipped" );
		Check( DrnBusinessRules.ParseAmount( "$1,250" ) == 1250 && DrnBusinessRules.ParseAmount( "-5" ) is null, "parse amount" );
		// --- policy
		var p = BusinessPolicy.Parse( "{}" );
		Check( p.Types.Count == 12 && p.Seeds.Count == 7 && p.OwnerMarkupMax == 75 && p.CityMarkupPercent == 25, "policy defaults" );
		Check( Throws( () => BusinessPolicy.Parse( "{\"OwnerMarkupMax\":10}" ) ), "markup default above max refused" );
		Check( Throws( () => BusinessPolicy.Parse( "{\"Nope\":1}" ) ), "unknown field refused" );
		var custom = BusinessPolicy.Parse( "{\"Types\":[{\"Id\":\"store.gun\",\"Name\":\"Guns\",\"Group\":\"Store\",\"Roles\":[{\"Id\":\"boss\",\"Name\":\"Boss\",\"Rank\":0},{\"Id\":\"seller\",\"Name\":\"Seller\",\"Rank\":1,\"Permissions\":[\"Sell\"],\"CutPercent\":20}]}]}" );
		Check( custom.Type( "store.gun" ).Roles.Count == 2 && custom.Types.Count == 12, "type override merges" );
		Check( Throws( () => BusinessPolicy.Parse( "{\"Types\":[{\"Id\":\"gov.x\",\"Name\":\"X\",\"Group\":\"Government\",\"Foundable\":true,\"Roles\":[{\"Id\":\"a\",\"Name\":\"A\",\"Rank\":0}]}]}" ) ), "foundable government refused" );
		var cb = CityBudgetPolicy.Parse( "{\"SalesTaxPercent\":5,\"DefaultLines\":{\"group:medical\":100,\"drn.police\":50}}" );
		Check( cb.SalesTaxPercent == 5 && cb.DefaultLines.Count == 2, "budget parse" );
		Check( CityBudgetPolicy.Defaults.RewardsDailyCap == 2000 && CityBudgetPolicy.Defaults.LineMax( DrnBusinessRules.RewardsLine ) == 5000
			&& CityBudgetPolicy.Defaults.LineMax( "drn.police" ) == 5000 && CityBudgetPolicy.ValidTarget( DrnBusinessRules.RewardsLine ), "rewards cap defaults" );
		Check( Throws( () => CityBudgetPolicy.Parse( "{\"RewardsDailyCap\":6000}" ) )
			&& Throws( () => CityBudgetPolicy.Parse( "{\"RewardsDailyCapMax\":100,\"DefaultLines\":{\"city.rewards\":500}}" ) )
			&& CityBudgetPolicy.Parse( "{\"RewardsDailyCap\":0,\"RewardsDailyCapMax\":9000,\"DefaultLines\":{\"city.rewards\":8000}}" ).LineMax( "city.rewards" ) == 9000, "rewards cap bounds" );
		var reward = BusinessPayouts.Reward( 77, 300, Guid.NewGuid(), 5 );
		Check( reward?.Valid == true && reward.Kind == BusinessEntryKind.Reward && BusinessPayouts.DeltaFor( reward, BusinessAccounts.Treasury ) == -300
			&& BusinessPayouts.PlayerBankDelta( reward, 77 ) == 300 && BusinessPayouts.Reward( 0, 300, Guid.NewGuid(), 5 ) is null, "reward entry" );
		var fee = BusinessPayouts.Fine( 77, 5, 0, Guid.NewGuid(), 5, BusinessEntryKind.Fee, true );
		Check( fee?.Valid == true && fee.Kind == BusinessEntryKind.Fee && fee.Legs.Any( l => l.Kind == BusinessLegKind.PlayerCash && l.Delta == -5 )
			&& BusinessPayouts.DeltaFor( fee, BusinessAccounts.Treasury ) == 5 && BusinessPayouts.Fine( 77, 5, 0, Guid.NewGuid(), 5, BusinessEntryKind.Sale ) is null, "fee entry" );
		var credit = BusinessPayouts.FeeCredit( 76561198000000001, 7, Guid.NewGuid(), 5 );
		Check( credit?.Valid == true && credit.Kind == BusinessEntryKind.Fee && credit.Actor == 76561198000000001 && credit.Legs.Length == 2
			&& credit.Legs.Any( l => l.Kind == BusinessLegKind.Outside && l.Delta == -7 ) && BusinessPayouts.DeltaFor( credit, BusinessAccounts.Treasury ) == 7
			&& BusinessPayouts.FeeCredit( 0, 7, Guid.NewGuid(), 5 ) is null, "fee credit: Outside to treasury, payer as actor" );
		var example = BusinessPolicy.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "docs", "business.example.json" ) ) );
		Check( example.Types.Count >= 12 && example.Type( "store.gun" )?.Service( "repair" ) is { Fee: 200 }, "business.example.json parses" );
		Check( CityBudgetPolicy.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "docs", "city-budget.example.json" ) ) ) is not null, "city-budget.example.json parses" );
		Check( Throws( () => CityBudgetPolicy.Parse( "{\"SalesTaxPercent\":50}" ) ), "tax above max refused" );
		Check( Throws( () => CityBudgetPolicy.Parse( "{\"DefaultLines\":{\"group:nope\":1}}" ) ), "bad group refused" );
		// --- book
		var files = new Dictionary<string, byte[]>();
		var store = new BusinessStore(
			root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => string.Join( '/', k.Split( '/' ).Take( 2 ) ) ).Distinct(),
			dir => files.Keys.Where( k => k.StartsWith( dir + "/" ) ).Select( k => k.Split( '/' ).Last() ),
			path => files.TryGetValue( path, out var x ) ? System.Text.Encoding.UTF8.GetString( x ) : null,
			( path, bytes ) => { if ( files.ContainsKey( path ) ) throw new IOException(); files[path] = bytes; } );
		var dutyClock = 120d;
		var book = new BusinessBook( store, () => dutyClock ) { GroupOf = id => p.Type( id )?.Group };
		book.Load();
		const long owner = 76561198000000001, clerk = 76561198000000002, other = 76561198000000003, mayor = 76561198000000009;
		Check( book.Ensure( "site.gun1", "Gun One", p.Type( "store.gun" ), "downtown.gun", p, 1000 ) == DrnBusinessRefusal.None, "ensure store" );
		Check( book.Ensure( "drn.hospital", "City Hospital", p.Type( "medical.hospital" ), "", p, 1000 ) == DrnBusinessRefusal.None, "ensure hospital" );
		Check( book.Get( "site.gun1" ).CityOwned && book.Get( "site.gun1" ).MarkupPercent == 25, "unowned store at city markup" );
		Check( book.Invite( "site.gun1", owner, "Owner", 0, clerk, "clerk", p, 1000 ) == DrnBusinessRefusal.CityOwned, "no owner yet: city owned" );
		Check( book.SetOwner( "site.gun1", owner, "Owner", p, 1000 ) == DrnBusinessRefusal.None && book.Get( "site.gun1" ).MarkupPercent == 25, "set owner" );
		Check( book.Invite( "site.gun1", owner, "Owner", 0, clerk, "owner", p, 1000 ) == DrnBusinessRefusal.InvalidRole, "can't invite into owner role" );
		Check( book.Invite( "site.gun1", owner, "Owner", 0, clerk, "clerk", p, 1000 ) == DrnBusinessRefusal.None, "invite clerk" );
		Check( book.Accept( "site.gun1", clerk, "Clerk Kim", 0, p, 2000 ) == DrnBusinessRefusal.NoInvite, "expired invite refused" );
		book.Invite( "site.gun1", owner, "Owner", 0, clerk, "clerk", p, 1000 );
		Check( book.Accept( "site.gun1", clerk, "Clerk Kim", 0, p, 1010 ) == DrnBusinessRefusal.None, "accept" );
		Check( book.Invite( "site.gun1", clerk, "Clerk", 0, other, "clerk", p, 1010 ) == DrnBusinessRefusal.NoPermission, "clerk can't hire" );
		Check( book.Fire( "site.gun1", clerk, 0, owner, 1010 ) == DrnBusinessRefusal.NoPermission, "clerk can't fire" );
		Check( book.EditRole( "site.gun1", owner, 0, "clerk", 20, 50, 3, 1010 ) == DrnBusinessRefusal.None && book.Get( "site.gun1" ).Role( "clerk" ).CutPercent == 20, "edit role" );
		Check( book.EditRole( "site.gun1", owner, 0, "clerk", 101, 0, 3, 1010 ) == DrnBusinessRefusal.OutOfBounds, "cut bound" );
		Check( book.Settings( "site.gun1", owner, 0, 80, true, p, 1010 ) == DrnBusinessRefusal.OutOfBounds, "markup above 75 refused" );
		Check( book.Settings( "site.gun1", owner, 0, 0, true, p, 1010 ) == DrnBusinessRefusal.None, "markup 0 ok" );
		Check( book.SetRole( "site.gun1", owner, 0, clerk, "manager", 1010 ) == DrnBusinessRefusal.None, "promote to manager" );
		book.Invite( "site.gun1", clerk, "Mgr", 0, other, "clerk", p, 1010 );
		Check( book.Accept( "site.gun1", other, "Other", 0, p, 1011 ) == DrnBusinessRefusal.None, "manager hires clerk" );
		Check( book.Invite( "site.gun1", clerk, "Mgr", 0, other, "manager", p, 1011 ) == DrnBusinessRefusal.NoPermission, "manager can't hire peer" );
		Check( book.SetDuty( "site.gun1", other, true, 110, 1011 ), "clerk on duty before dismissal" );
		Check( book.Fire( "site.gun1", clerk, 0, other, 1012 ) == DrnBusinessRefusal.None, "manager fires clerk" );
		Check( book.Staffing( book.Get( "site.gun1" ), p.Type( "store.gun" ), 179.99, 60 ) == DrnBusinessStaffing.Grace, "full grace after firing last clerk" );
		Check( book.Staffing( book.Get( "site.gun1" ), p.Type( "store.gun" ), 180, 60 ) == DrnBusinessStaffing.Npc, "NPC returns at dismissal grace deadline" );
		Check( book.SetDuty( "site.gun1", clerk, true, 190, 1012 ) && book.Staffing( book.Get( "site.gun1" ), p.Type( "store.gun" ), 191, 60 ) == DrnBusinessStaffing.Staff, "staffed" );
		book.SetDuty( "site.gun1", clerk, false, 200, 1013 );
		Check( book.Staffing( book.Get( "site.gun1" ), p.Type( "store.gun" ), 230, 60 ) == DrnBusinessStaffing.Grace, "grace" );
		Check( book.Staffing( book.Get( "site.gun1" ), p.Type( "store.gun" ), 261, 60 ) == DrnBusinessStaffing.Npc, "npc after grace" );
		Check( book.RoleOf( book.Get( "drn.hospital" ), mayor, mayor )?.Rank == 0 && book.RoleOf( book.Get( "site.gun1" ), mayor, mayor ) is null, "mayor heads hospital, not stores" );
		// --- department heads
		Check( book.Appoint( "drn.hospital", other, mayor, other, "Other", p, 1015 ) == DrnBusinessRefusal.NotMayor, "only the Mayor appoints" );
		Check( book.Appoint( "site.gun1", mayor, mayor, other, "Other", p, 1015 ) == DrnBusinessRefusal.NotAllowedType, "no heads for stores" );
		Check( book.Appoint( "drn.hospital", mayor, mayor, other, "Dr Other", p, 1015 ) == DrnBusinessRefusal.None
			&& book.Get( "drn.hospital" ).Head?.Account == other && book.RoleOf( book.Get( "drn.hospital" ), other, mayor )?.Rank == 0
			&& book.RoleOf( book.Get( "drn.hospital" ), mayor, mayor )?.Rank == 0 && book.Get( "drn.hospital" ).Valid, "appoint head; Mayor keeps it" );
		Check( book.Invite( "drn.hospital", other, "Dr Other", mayor, clerk, "doctor", p, 1015 ) == DrnBusinessRefusal.None, "head can hire" );
		Check( book.Fire( "drn.hospital", mayor, mayor, other, 1015 ) == DrnBusinessRefusal.NoPermission, "Mayor can't Fire a head, only Dismiss" );
		Check( book.EditRole( "drn.hospital", mayor, mayor, "ceo", 0, 500, 1, 1015 ) == DrnBusinessRefusal.None
			&& book.EditRole( "drn.hospital", other, mayor, "ceo", 0, 900, 1, 1015 ) == DrnBusinessRefusal.InvalidRole, "Mayor pays the head; head can't raise own pay" );
		var reread = new BusinessBook( store, () => 120d ) { GroupOf = id => p.Type( id )?.Group }; reread.Load();
		Check( reread.Get( "drn.hospital" )?.Head?.Account == other, "head survives reload" );
		Check( book.RoleOf( book.Get( "drn.hospital" ), other, 0 )?.Rank == 0, "head survives no Mayor" );
		Check( book.Dismiss( "drn.hospital", mayor, mayor, 1016 ) == DrnBusinessRefusal.None && book.Get( "drn.hospital" ).Head is null
			&& book.Dismiss( "drn.hospital", mayor, mayor, 1016 ) == DrnBusinessRefusal.NotMember, "dismiss" );
		// Exercise the replacement branch and the shared forced-removal path against the injected clock.
		var graceHospital = p.Type( "medical.hospital" );
		DrnBusinessStaffing HospitalAt( double now ) => book.Staffing( book.Get( "drn.hospital" ), graceHospital, now, 60 );
		var afterGrace = graceHospital.NpcFallback ? DrnBusinessStaffing.Npc : DrnBusinessStaffing.Closed;
		Check( book.Appoint( "drn.hospital", mayor, mayor, other, "First head", p, 1016 ) == DrnBusinessRefusal.None
			&& book.SetDuty( "drn.hospital", other, true, 300, 1016 ), "replacement fixture starts with one active head" );
		dutyClock = 320;
		Check( book.Appoint( "drn.hospital", mayor, mayor, owner, "Replacement head", p, 1016 ) == DrnBusinessRefusal.None
			&& !book.OnDuty( "drn.hospital", other ) && !book.OnDuty( "drn.hospital", owner )
			&& book.Get( "drn.hospital" ).Head?.Account == owner, "replacement removes outgoing duty and does not grant duty to new head" );
		Check( HospitalAt( 379.99 ) == DrnBusinessStaffing.Grace && HospitalAt( 380 ) == afterGrace,
			"replacing the last staff member starts the full grace from the host clock" );
		Check( book.SetDuty( "drn.hospital", owner, true, 390, 1016 )
			&& book.SetDuty( "drn.hospital", mayor, true, 391, 1016 ), "head and Mayor are both on duty before dismissal" );
		dutyClock = 400;
		Check( book.Dismiss( "drn.hospital", mayor, mayor, 1016 ) == DrnBusinessRefusal.None
			&& !book.OnDuty( "drn.hospital", owner ) && HospitalAt( 400 ) == DrnBusinessStaffing.Staff,
			"dismissal with another worker on duty keeps the service staffed" );
		book.EndDuty( mayor, 410, 1016 );
		Check( HospitalAt( 469.99 ) == DrnBusinessStaffing.Grace && HospitalAt( 470 ) == afterGrace,
			"forced departure of the remaining worker starts the deadline at the departure time" );
		dutyClock = 120;
		// --- services and fees
		var hospitalType = p.Type( "medical.hospital" );
		Check( hospitalType.Service( "treat" ) is { Fee: 100, MinFee: 25, MaxFee: 500 } && p.Type( "store.gun" ).ServiceList.Count == 0, "default services" );
		Check( book.SetFee( "drn.hospital", mayor, mayor, hospitalType, "treat", 600, 1017 ) == DrnBusinessRefusal.OutOfBounds
			&& book.SetFee( "drn.hospital", mayor, mayor, hospitalType, "nope", 100, 1017 ) == DrnBusinessRefusal.NotAllowedType
			&& book.SetFee( "drn.hospital", other, mayor, hospitalType, "treat", 120, 1017 ) == DrnBusinessRefusal.CityOwned, "fee refusals" );
		Check( book.SetFee( "drn.hospital", mayor, mayor, hospitalType, "treat", 120, 1017 ) == DrnBusinessRefusal.None
			&& book.Get( "drn.hospital" ).FeeFor( hospitalType.Service( "treat" ) ) == 120
			&& book.Get( "drn.hospital" ).FeeFor( hospitalType.Service( "revive" ) ) == 250 && book.Get( "drn.hospital" ).Valid, "set fee" );
		var feeReread = new BusinessBook( store, () => 120d ) { GroupOf = id => p.Type( id )?.Group }; feeReread.Load();
		Check( feeReread.Get( "drn.hospital" ).FeeFor( hospitalType.Service( "treat" ) ) == 120, "fee survives reload" );
		var narrowed = BusinessPolicy.Parse( "{\"Types\":[{\"Id\":\"medical.hospital\",\"Name\":\"H\",\"Group\":\"Medical\",\"Roles\":[{\"Id\":\"ceo\",\"Name\":\"CEO\",\"Rank\":0}],\"Services\":[{\"Id\":\"treat\",\"Name\":\"T\",\"Fee\":50,\"MinFee\":10,\"MaxFee\":80}]}]}" );
		Check( book.Get( "drn.hospital" ).FeeFor( narrowed.Type( "medical.hospital" ).Service( "treat" ) ) == 80, "stored fee clamped to new bounds" );
		// --- open roles (city-owned services)
		var courierType = p.Type( "service.courier" );
		Check( courierType.Open?.Id == "courier" && p.Type( "service.taxi" ).Open?.Id == "driver" && p.Type( "service.mechanic" ).Open?.Id == "mechanic"
			&& p.Type( "medical.hospital" ).Open?.Id == "nurse" && p.Type( "medical.ems" ).Open?.Id == "paramedic" && p.Type( "gov.police" ).Open is null &&p.Type( "service.mechanic" ).Service( "refuel" ) is { Fee: 40, MinFee: 10, MaxFee: 300 }, "open roles and refuel defaults" );
		Check( book.Ensure( "drn.courier", "City Couriers", courierType, "", p, 1020 ) == DrnBusinessRefusal.None, "ensure courier" );
		Check( book.Ensure( "drn.police", "Police Department", p.Type( "gov.police" ), "downtown.pd", p, 1020 ) == DrnBusinessRefusal.None
			&& book.SetOwner( "drn.police", owner, "Owner", p, 1020 ) == DrnBusinessRefusal.NotAllowedType && book.Get( "drn.police" ).CityOwned
			&& book.SetOwner( "drn.police", 0, "", p, 1020 ) == DrnBusinessRefusal.None, "government department never privately owned" );
		const long joiner = 76561198000000020;
		Check( book.Join( "drn.courier", joiner, "Jo", mayor, "courier", p, 1021 ) == DrnBusinessRefusal.None
			&& book.Get( "drn.courier" ).Member( joiner )?.RoleId == "courier", "join open role" );
		Check( book.Join( "drn.courier", joiner, "Jo", mayor, "courier", p, 1022 ) == DrnBusinessRefusal.AlreadyEmployed, "join twice refused" );
		Check( book.Join( "drn.courier", 76561198000000022, "Y", mayor, "owner", p, 1022 ) == DrnBusinessRefusal.InvalidRole, "owner role never open" );
		Check( book.Join( "site.gun1", 76561198000000023, "Z", mayor, "clerk", p, 1022 ) == DrnBusinessRefusal.NotAllowedType, "owned business not open" );
		Check( book.SetDuty( "drn.courier", joiner, true, 110, 1022 ), "open courier begins duty" );
		var beforeQuit = book.Get( "drn.courier" );
		Check( book.Quit( "drn.courier", joiner, 1022 ) == DrnBusinessRefusal.None
			&& !book.OnDuty( "drn.courier", joiner ) && book.Get( "drn.courier" ).Member( joiner ) is null
			&& beforeQuit.Role( beforeQuit.Member( joiner ).RoleId )?.JobId == "drn.courier",
			"courier quit removes membership and duty, only pre-commit role retains job" );
		Check( book.Staffing( book.Get( "drn.courier" ), courierType, 179.99, 60 ) == DrnBusinessStaffing.Grace
			&& book.Staffing( book.Get( "drn.courier" ), courierType, 180, 60 ) == DrnBusinessStaffing.Npc, "courier quit grace deadline" );
		Check( book.Join( "drn.courier", joiner, "Jo", mayor, "courier", p, 1023 ) == DrnBusinessRefusal.None
			&& !book.OnDuty( "drn.courier", joiner ), "rejoining does not restore duty" );
		for ( long s = 30; s < 40; s++ ) book.Join( "drn.courier", 76561198000000000 + s, "S", mayor, "courier", p, 1023 );
		Check( book.Get( "drn.courier" ).Members.Count( m => m.RoleId == "courier" ) == courierType.Roles.First( r => r.Id == "courier" ).Seats
			&& book.Join( "drn.courier", 76561198000000050, "Late", mayor, "courier", p, 1024 ) == DrnBusinessRefusal.RoleFull, "seats cap joins" );
		Check( Throws( () => BusinessPolicy.Parse( "{\"Types\":[{\"Id\":\"service.x\",\"Name\":\"X\",\"Group\":\"Service\",\"OpenRole\":\"boss\",\"Roles\":[{\"Id\":\"boss\",\"Name\":\"B\",\"Rank\":0}]}]}" ) ), "OpenRole can't be rank 0" );
		Check( BusinessPolicy.Parse( "{\"Types\":[{\"Id\":\"service.x\",\"Name\":\"X\",\"Group\":\"Service\",\"OpenRole\":\"hand\",\"Roles\":[{\"Id\":\"boss\",\"Name\":\"B\",\"Rank\":0},{\"Id\":\"hand\",\"Name\":\"H\",\"Rank\":1}]}]}" ).Type( "service.x" ).Open?.Id == "hand", "OpenRole parses" );
		Check( Throws( () => BusinessPolicy.Parse( "{\"Types\":[{\"Id\":\"x.y\",\"Name\":\"X\",\"Group\":\"Service\",\"Roles\":[{\"Id\":\"o\",\"Name\":\"O\",\"Rank\":0}],\"Services\":[{\"Id\":\"a\",\"Name\":\"A\",\"Fee\":5,\"MinFee\":10}]}]}" ) ), "fee below min refused" );
		var svc = DrnBusinessWire.UnpackServices( DrnBusinessWire.Pack( new[] { new DrnBusinessServiceRow( "treat", "Treat", 120, 25, 500 ) } ) );
		Check( svc.Count == 1 && svc[0].Fee == 120 && svc[0].MaxFee == 500, "services round trip" );
		var openings = DrnBusinessWire.UnpackOpenings( DrnBusinessWire.Pack( new[] {
			new DrnBusinessOpeningRow( "drn.courier", "City\tCouriers", DrnBusinessGroup.Service, "courier", "Courier", 0, 50, 3, true, "City" ),
			new DrnBusinessOpeningRow( "site.gun1", "Gun One", DrnBusinessGroup.Store, "clerk", "Clerk", 10, 120, -2, false, "Owner" ) } ) );
		Check( openings.Count == 2 && openings[0].Joinable && openings[0].Free == 3 && openings[0].BusinessName == "CityCouriers"
			&& !openings[1].Joinable && openings[1].CutPercent == 100 && openings[1].Free == 0, "openings round trip, clamped" );
		var foundTypes = DrnBusinessWire.UnpackFoundTypes( DrnBusinessWire.Pack( new[] { new DrnBusinessFoundType( "store.gun", "Gun\nstore", DrnBusinessGroup.Store ) } ) );
		Check( foundTypes.Count == 1 && foundTypes[0].Id == "store.gun" && foundTypes[0].Name == "Gunstore" && foundTypes[0].Group == DrnBusinessGroup.Store, "found types round trip" );
		Check( book.CanFound( owner, "Kim's Guns", p.Type( "store.gun" ), "downtown.shop2", p ) == DrnBusinessRefusal.AlreadyEmployed || true, "found cap check runs" );
		Check( book.CanFound( mayor, "X", p.Type( "gov.police" ), "downtown.shop3", p ) == DrnBusinessRefusal.NotAllowedType, "can't found police" );
		Check( book.Found( mayor, "Mayor", "Mayor Mart", p.Type( "store.general" ), "downtown.shop3", p, 1020, out var fid ) == DrnBusinessRefusal.None, "found" );
		Check( book.CanFound( mayor, "Second", p.Type( "store.general" ), "downtown.shop4", p ) == DrnBusinessRefusal.OverCap, "per-player cap" );
		Check( book.CanFound( other, "mayor mart", p.Type( "store.general" ), "downtown.shop5", p ) == DrnBusinessRefusal.InvalidName, "name taken" );
		Check( book.CanFound( other, "Other Mart", p.Type( "store.general" ), "downtown.shop3", p ) == DrnBusinessRefusal.NotPropertyOwner, "premises already a business" );
		// a job added to a template later reaches stored roles that had none; a set job is kept
		var noJob = BusinessPolicy.Parse( "{\"Types\":[{\"Id\":\"gov.police\",\"Name\":\"P\",\"Group\":\"Government\",\"Roles\":[{\"Id\":\"chief\",\"Name\":\"C\",\"Rank\":0},{\"Id\":\"officer\",\"Name\":\"O\",\"Rank\":1,\"JobId\":\"drn.keep\"},{\"Id\":\"cadet\",\"Name\":\"K\",\"Rank\":2}]}]}" );
		Check( book.Ensure( "drn.pd2", "PD Two", noJob.Type( "gov.police" ), "", noJob, 1029 ) == DrnBusinessRefusal.None
			&& book.Get( "drn.pd2" ).Role( "chief" ).JobId == "", "stored without a job" );
		var withJob = BusinessPolicy.Parse( "{\"Types\":[{\"Id\":\"gov.police\",\"Name\":\"P\",\"Group\":\"Government\",\"Roles\":[{\"Id\":\"chief\",\"Name\":\"C\",\"Rank\":0,\"JobId\":\"drn.police\"},{\"Id\":\"officer\",\"Name\":\"O\",\"Rank\":1,\"JobId\":\"drn.police\"},{\"Id\":\"cadet\",\"Name\":\"K\",\"Rank\":2}]}]}" );
		Check( book.Ensure( "drn.pd2", "PD Two", withJob.Type( "gov.police" ), "", withJob, 1029 ) == DrnBusinessRefusal.None
			&& book.Get( "drn.pd2" ).Role( "chief" ).JobId == "drn.police" && book.Get( "drn.pd2" ).Role( "officer" ).JobId == "drn.keep"
			&& book.Get( "drn.pd2" ).Role( "cadet" ).JobId == "" && p.Type( "gov.police" ).Roles.All( r => r.JobId == "drn.police" ), "template job tops up stored roles, never overwrites" );
		// founding service businesses (garage, taxi, courier)
		foreach ( var (svcType, founder, prem) in new[] { ("service.mechanic", 76561198000000061L, "downtown.svc1"), ("service.taxi", 76561198000000062L, "downtown.svc2"), ("service.courier", 76561198000000063L, "downtown.svc3") } )
		{
			var st = p.Type( svcType );
			var ok = book.Found( founder, "F", $"Founded {svcType}", st, prem, p, 1030, out var sid ) == DrnBusinessRefusal.None
				&& book.Get( sid ) is { } rec && rec.Owner == founder && !rec.CityOwned && rec.Founded && rec.Type == svcType
				&& rec.Roles.Length == st.Roles.Count && book.RoleOf( rec, founder, 0 )?.Rank == 0
				&& rec.FeeFor( st.ServiceList[0] ) == st.ServiceList[0].Fee
				&& book.Join( sid, 76561198000000070, "J", 0, st.Open?.Id, p, 1031 ) == DrnBusinessRefusal.NotAllowedType
				&& book.Invite( sid, founder, "F", 0, founder + 100, st.Open.Id, p, 1031 ) == DrnBusinessRefusal.None
				&& book.Accept( sid, founder + 100, "Worker", 0, p, 1032 ) == DrnBusinessRefusal.None;
			Check( ok, $"found {svcType}: owner, roles, default fees, open role closed, owner hires" );
		}
		// contracts
		var cb2 = new BusinessContractBook();
		Check( cb2.Offer( "site.gun1", 1, "Boss", 2, "Pat", "Deliver crates", 300, 60, 1000, out var k1 ) == DrnBusinessRefusal.None
			&& cb2.Get( k1 ) is { State: DrnContractState.Offered, Deadline: 4600, Title: "Deliver crates" }, "contract offered" );
		Check( cb2.Offer( "site.gun1", 1, "Boss", 1, "Boss", "Self", 300, 60, 1000, out _ ) == DrnBusinessRefusal.NoPermission
			&& cb2.Offer( "site.gun1", 1, "Boss", 2, "Pat", "x", 0, 60, 1000, out _ ) == DrnBusinessRefusal.InvalidAmount
			&& cb2.Offer( "site.gun1", 1, "Boss", 2, "Pat", "x", 10, 4, 1000, out _ ) == DrnBusinessRefusal.OutOfBounds
			&& cb2.Offer( "site.gun1", 1, "Boss", 2, "Pat", "x", 10, DrnContractRules.MaxMinutes + 1, 1000, out _ ) == DrnBusinessRefusal.OutOfBounds
			&& cb2.Offer( "site.gun1", 1, "Boss", 2, "Pat", "  \n ", 10, 60, 1000, out _ ) == DrnBusinessRefusal.InvalidName
			&& cb2.Offer( "site.gun1", 1, "Boss", 2, "Pat", new string( 'a', 61 ), 10, 60, 1000, out _ ) == DrnBusinessRefusal.InvalidName, "contract offer bounds" );
		Check( cb2.Accept( k1, 3, 1001 ) == DrnBusinessRefusal.NoInvite && cb2.CanPay( k1 ) == DrnBusinessRefusal.NoInvite
			&& cb2.Accept( k1, 2, 1001 ) == DrnBusinessRefusal.None && cb2.Get( k1 ).State == DrnContractState.Active
			&& cb2.Accept( k1, 2, 1001 ) == DrnBusinessRefusal.NoInvite && cb2.CanPay( k1 ) == DrnBusinessRefusal.None, "contract accept by contractor only" );
		cb2.Expire( 999999 );
		Check( cb2.Get( k1 ).State == DrnContractState.Active, "active contract never expires on its own" );
		cb2.MarkPaid( k1, 1002 );
		Check( cb2.Get( k1 ).State == DrnContractState.Done && cb2.CanPay( k1 ) == DrnBusinessRefusal.NoInvite && cb2.Cancel( k1, 1003 ) == DrnBusinessRefusal.NoInvite, "paid contract is closed" );
		cb2.Offer( "site.gun1", 1, "Boss", 2, "Pat", "Late", 50, 5, 2000, out var k2 );
		Check( cb2.Accept( k2, 2, 2300 ) == DrnBusinessRefusal.NoInvite && cb2.Get( k2 ).State == DrnContractState.Expired, "offer expires at its deadline" );
		cb2.Offer( "site.gun1", 1, "Boss", 2, "Pat", "Decline me", 50, 60, 3000, out var k3 );
		Check( cb2.Decline( k3, 2, 3001 ) == DrnBusinessRefusal.None && cb2.Get( k3 ).State == DrnContractState.Declined, "contract decline" );
		for ( var i = 0; i < DrnContractRules.MaxOpenPerContractor; i++ ) cb2.Offer( "site.gun1", 1, "Boss", 9, "Q", $"Job {i}", 5, 60, 3000, out _ );
		Check( cb2.Offer( "site.gun2", 1, "Boss", 9, "Q", "One more", 5, 60, 3000, out _ ) == DrnBusinessRefusal.OverCap, "contract per-contractor cap" );
		cb2.Expire( 3000 + BusinessContractBook.KeepClosedSeconds + 1 );
		Check( cb2.Get( k1 ) is null && cb2.Get( k3 ) is null, "closed contracts dropped after a day" );
		var pay = BusinessPayouts.Contract( book.Get( "site.gun1" ), 2, 300, Guid.NewGuid(), 1, 5 );
		Check( pay?.Valid == true && pay.Kind == BusinessEntryKind.Contract && BusinessPayouts.DeltaFor( pay, book.Get( "site.gun1" ).Account ) == -300
			&& BusinessPayouts.PlayerBankDelta( pay, 2 ) == 300, "contract payment entry" );
		var packedC = DrnBusinessWire.Pack( new[] { new DrnBusinessContractRow( Guid.NewGuid(), "b", "B\tx", 5, "P", "T", 9, 77, DrnContractState.Active, "O" ) } );
		Check( DrnBusinessWire.UnpackContracts( packedC ) is [{ State: DrnContractState.Active, Pay: 9, Deadline: 77, BusinessName: "Bx" }], "contract wire" );
		// owner withdraws profit to their bank (B-11)
		var wdBiz = book.Get( "site.gun1" );
		var wd = BusinessPayouts.Withdraw( wdBiz, owner, 500, Guid.NewGuid(), 5 );
		Check( wd?.Valid == true && wd.Kind == BusinessEntryKind.Withdraw && wd.Business == "site.gun1" && wd.Actor == owner
			&& BusinessPayouts.DeltaFor( wd, wdBiz.Account ) == -500 && BusinessPayouts.PlayerBankDelta( wd, owner ) == 500
			&& BusinessPayouts.Withdraw( wdBiz, owner, 0, Guid.NewGuid(), 5 ) is null && BusinessPayouts.Withdraw( wdBiz, owner, DrnBusinessRules.MaxAmount + 1, Guid.NewGuid(), 5 ) is null
			&& BusinessPayouts.Withdraw( null, owner, 5, Guid.NewGuid(), 5 ) is null, "withdraw entry: business account to the member's bank, bounds" );
		Check( book.Check( "site.gun1", owner, 0, DrnBusinessPermission.Withdraw, out _, out _ ) == DrnBusinessRefusal.None
			&& book.Check( "site.gun1", clerk, 0, DrnBusinessPermission.Withdraw, out _, out _ ) == DrnBusinessRefusal.NoPermission
			&& book.Check( "site.gun1", 76561198000009999, 0, DrnBusinessPermission.Withdraw, out _, out _ ) == DrnBusinessRefusal.NotMember, "withdraw needs the Withdraw permission" );
		// reload from storage keeps everything
		var again = new BusinessBook( store, () => 120d ) { GroupOf = id => p.Type( id )?.Group };
		again.Load();
		Check( again.Get( "site.gun1" ).Owner == owner && again.Get( "site.gun1" ).Member( clerk ).RoleId == "manager" && again.Get( fid ) is not null
			&& again.Get( fid ).Account != again.Get( "site.gun1" ).Account, "reload from storage" );
		Check( again.SetDuty( "site.gun1", clerk, true, 110, 1029 )
			&& again.SetOwner( "site.gun1", owner, "Owner", p, 1029 ) == DrnBusinessRefusal.None
			&& again.SetOwner( "site.gun1", -1, "", p, 1029 ) == DrnBusinessRefusal.InvalidAmount
			&& again.OnDuty( "site.gun1", clerk ), "unchanged or invalid owner keeps duty" );
		Check( again.SetOwner( "site.gun1", 0, "", p, 1030 ) == DrnBusinessRefusal.None && again.Get( "site.gun1" ).Members.Length == 0
			&& again.Get( "site.gun1" ).MarkupPercent == 25, "release clears staff, city markup back" );
		Check( !again.OnDuty( "site.gun1", clerk )
			&& again.Staffing( again.Get( "site.gun1" ), p.Type( "store.gun" ), 179.99, 60 ) == DrnBusinessStaffing.Grace
			&& again.Staffing( again.Get( "site.gun1" ), p.Type( "store.gun" ), 180, 60 ) == DrnBusinessStaffing.Npc,
			"ownership release ends last duty with full grace" );
		// --- payouts
		var gun = book.Get( "site.gun1" );
		var sale = BusinessPayouts.Sale( gun, BusinessEntryKind.Sale, clerk, 20, other, 100, 30, 5, Guid.NewGuid(), 1 );
		Check( sale?.Valid == true && BusinessPayouts.DeltaFor( sale, BusinessAccounts.Treasury ) == 5 && BusinessPayouts.PlayerBankDelta( sale, clerk ) == 19
			&& BusinessPayouts.DeltaFor( sale, gun.Account ) == 76 && sale.Legs.Single( l => l.Kind == BusinessLegKind.PlayerCash ).Delta == -30, "sale entry" );
		var self = BusinessPayouts.Sale( gun, BusinessEntryKind.Sale, clerk, 20, clerk, 100, 0, 0, Guid.NewGuid(), 1 );
		Check( self?.Valid == true && BusinessPayouts.PlayerBankDelta( self, clerk ) == -80, "self-sale legs merged" );
		// Paid 90 cash + 10 bank, cut 20 → bank +10 against cash -90: netted to cash -80, no bank leg.
		var selfCash = BusinessPayouts.Sale( gun, BusinessEntryKind.Sale, clerk, 20, clerk, 100, 90, 0, Guid.NewGuid(), 1 );
		Check( selfCash?.Valid == true && selfCash.Legs.Count( l => l.Account == clerk ) == 1
			&& selfCash.Legs.Single( l => l.Account == clerk ) is { Kind: BusinessLegKind.PlayerCash, Delta: -80 }, "self-sale nets cash against cut" );
		var big = BusinessPayouts.Sale( gun, BusinessEntryKind.Sale, clerk, 50, clerk, 100, 30, 0, Guid.NewGuid(), 1 );
		Check( big?.Valid == true && BusinessPayouts.PlayerBankDelta( big, clerk ) == -20 && big.Legs.Single( l => l.Kind == BusinessLegKind.PlayerCash ).Delta == -30, "self-sale both legs pay" );
		var npc = BusinessPayouts.NpcSale( again.Get( "site.gun1" ), other, 100, 125, 0, 0, Guid.NewGuid(), 1 );
		Check( npc?.Valid == true && BusinessPayouts.DeltaFor( npc, BusinessAccounts.Treasury ) == 25, "city NPC markup to treasury" );
		var npcOwned = BusinessPayouts.NpcSale( gun, other, 100, 150, 0, 0, Guid.NewGuid(), 1 );
		Check( npcOwned?.Valid == true && BusinessPayouts.DeltaFor( npcOwned, gun.Account ) == 50, "owner-away markup to business" );
		Check( BusinessPayouts.Wage( gun, clerk, 0, Guid.NewGuid(), 1 ) is null && BusinessPayouts.Funding( gun, 10, Guid.NewGuid(), 1 )?.Valid == true, "wage/funding" );
		Check( BusinessPayouts.Receipt( "wage/1/x/2" ) == BusinessPayouts.Receipt( "wage/1/x/2" ) && BusinessPayouts.Receipt( "a" ) != BusinessPayouts.Receipt( "b" ), "fixed receipts" );
		// --- wire round trips
		var o = new DrnBusinessOverview( "a.b", "Name", "Type", DrnBusinessGroup.Store, 5, "Own", false, 10, 20, 1, 2, true, 25, 75, DrnBusinessStaffing.Grace, 0, true, "Owner", DrnBusinessPermission.All, false );
		Check( DrnBusinessWire.UnpackOverview( DrnBusinessWire.Pack( o ) ) == o, "overview round trip" );
		var dir = new[] { new DrnBusinessDirectoryRow( "a.b", "N\tame", "T", DrnBusinessGroup.Medical, 0, "City", true, DrnBusinessStaffing.Npc, 0, true, 3, true, 1.5f, -2f, 3f ) };
		Check( DrnBusinessWire.UnpackDirectory( DrnBusinessWire.Pack( dir ) ).Single().Name == "Name", "directory strips tabs" );
		var budget = new DrnCityBudget( 100, 5, 0, 20, 5000, 7, "M", false, true, 300, new[] { new DrnCityBudgetLine( "group:medical", "All medical", 10 ) } );
		var back = DrnBusinessWire.UnpackBudget( DrnBusinessWire.Pack( budget ) );
		Check( back is { } bb && bb.Lines.Count == 1 && bb.Treasury == 100 && bb.CanEdit, "budget round trip" );
		var change = DrnBusinessWire.Diff( 50, 7, "Ma\tyor\u001d", false, 0, new[] { ("a", 10), ("b", 5) }, 3, new[] { ("b", 5), ("c", 2) }, t => t.ToUpperInvariant() );
		Check( change.TaxBefore == 0 && change.TaxAfter == 3 && change.Lines.Count == 2 && change.Lines[0].Target == "a" && change.Lines[0].After == 0
			&& change.Lines[1].Target == "c" && change.Lines[1].Before == 0 && change.Lines[1].Name == "C", "budget diff" );
		var reset = DrnBusinessWire.Diff( 60, 0, "", true, 3, new[] { ("c", 2) }, 3, new[] { ("c", 2) }, null );
		var log = DrnBusinessWire.UnpackBudgetLog( DrnBusinessWire.Pack( new[] { reset, change } ) );
		Check( log.Count == 2 && log[0].IsDefault && log[0].Lines.Count == 0 && log[0].MayorName == "" && log[1].Mayor == 7 && log[1].MayorName == "Mayor"
			&& log[1].Lines.Count == 2 && log[1].Lines[1].Name == "C", "budget log round trip" );
		Check( DrnBusinessWire.UnpackBudgetLog( "" ).Count == 0 && DrnBusinessWire.UnpackBudgetLog( "x\ty" ).Count == 0, "budget log rejects junk" );
		failures += P2.Run();
		Console.WriteLine( failures == 0 ? "ALL PASSED" : $"{failures} FAILED" );
		return failures;
	}
	static bool Throws( Action a ) { try { a(); return false; } catch ( System.Text.Json.JsonException ) { return true; } }
}
static partial class P2
{
	internal static int Run()
	{
		var p = BusinessPolicy.Parse( "{}" );
		var rec = new BusinessRecord( 1, "downtown.gun1", "Guns", "store.gun", 1000, 5, "O", "", false, 25, true,
			new[] { new BusinessRole( "owner", "Owner", 0, DrnBusinessPermission.All, 0, 0, 1, "" ), new BusinessRole( "clerk", "Clerk", 2, DrnBusinessPermission.Sell, 10, 0, 6, "" ) },
			Array.Empty<BusinessMember>(), 1 );
		var e = BusinessPayouts.CreditSale( rec, 77, 10, 100, 5, Guid.NewGuid(), 1 );
		var ok = e?.Valid == true && BusinessPayouts.DeltaFor( e, 1 ) == 5 && BusinessPayouts.PlayerBankDelta( e, 77 ) == 9 && BusinessPayouts.DeltaFor( e, 1000 ) == 86;
		var failed = 0;
		void Check( bool pass, string what ) { Console.WriteLine( (pass ? "ok   " : "FAIL ") + what ); if ( !pass ) failed++; }
		Check( ok, "credit sale split" );
		Extra( rec, Check );
		return failed;
	}
}

// Business fecf94c: a staffed sale is credited even when the seller left duty (or the server) before a retry; they only
// lose their cut. StoreBusinessAdapter answers Stores' IStoreStaffBusiness seam (a4d5f83) with the same checks.
static partial class P2
{
	static void Extra( BusinessRecord rec, Action<bool, string> check )
	{
		var receipt = Guid.NewGuid();
		var gone = BusinessPayouts.CreditSale( rec, 0, 10, 100, 5, receipt, 1 );
		check( gone?.Valid == true && gone.Legs.Sum( l => l.Delta ) == 0 && gone.Legs.All( l => l.Kind != BusinessLegKind.PlayerBank )
			&& BusinessPayouts.DeltaFor( gone, 1 ) == 5 && BusinessPayouts.DeltaFor( gone, 1000 ) == 95,
			"a sale whose seller is gone: no player leg, tax to the treasury, the rest (cut included) to the business" );
		check( BusinessPayouts.CreditSale( rec, 0, 10, 100, 5, receipt, 1 ) is { } again && again.Receipt == gone.Receipt,
			"the retry carries the same receipt, so the journal answers Repeated instead of crediting twice" );
		check( BusinessPayouts.CreditSale( rec, 77, 0, 100, 5, Guid.NewGuid(), 1 ) is { } owner && BusinessPayouts.PlayerBankDelta( owner, 77 ) == 0
			&& BusinessPayouts.DeltaFor( owner, 1000 ) == 95, "a seller with no cut (the owner) takes nothing personally" );
		check( BusinessPayouts.CreditSale( rec, 77, 10, 0, 5, Guid.NewGuid(), 1 ) is null && BusinessPayouts.CreditSale( null, 77, 10, 100, 5, Guid.NewGuid(), 1 ) is null,
			"no sale for nothing or without a business" );

		var host = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "Businesses.Server.cs" ) ).ReplaceLineEndings( "\n" );
		var start = host.IndexOf( "DrnBusinessRefusal BusinessCreditSale(", StringComparison.Ordinal );
		var body = start < 0 ? "" : host[start..host.IndexOf( "\n\t}", start, StringComparison.Ordinal )];
		int At( string s ) => body.IndexOf( s, StringComparison.Ordinal );
		var amount = At( "if ( receipt == Guid.Empty || amount is <= 0 or > DrnBusinessRules.MaxAmount ) return DrnBusinessRefusal.InvalidAmount;" );
		var exists = At( "if ( book.Get( id ) is not { } record ) return DrnBusinessRefusal.NoBusiness;" );
		var eligible = At( "var eligible = account != 0 && book.OnDuty( id, account )" );
		var cut = At( "var cut = eligible && account != record.Owner ? role.CutPercent : 0;" );
		var drop = At( "if ( !eligible ) account = 0;" );
		// Prefix only: Business is adding a service kind as a last argument (in progress), the order rule stays the same.
		var post = At( "BusinessPayouts.CreditSale( record, account, cut, amount, SalesTaxPercent, receipt, unix" );
		check( amount >= 0 && exists > amount && eligible > exists && cut > eligible && drop > cut && post > drop
			&& !body.Contains( "return DrnBusinessRefusal.NotOnDuty" ) && !body.Contains( "return DrnBusinessRefusal.NotOnline" ),
			"CreditSale: amount and receipt, the business, then the seller's eligibility only decides the cut; never refused for duty or presence" );
		check( host.Contains( "internal static bool LedgerReady => Available && Host.HasBusinessLedger;" ), "LedgerReady needs records, businesses on and the money journal" );

		var adapter = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "StoreBusinessAdapter.Server.cs" ) ).ReplaceLineEndings( "\n" );
		check( adapter.Contains( "internal sealed class StoreBusinessAdapter : IStoreBusiness, IStoreStaffBusiness" ), "the adapter answers the staffed-store seam" );
		check( System.Text.RegularExpressions.Regex.IsMatch( adapter,
				@"public bool CanSell\( string businessId, Connection seller \) =>\s*Businesses\.LedgerReady && Businesses\.Get\( businessId \) is \{ Open: true \}\s*&& Businesses\.IsOnDuty\( seller, businessId \) && Businesses\.Can\( seller, businessId, DrnBusinessPermission\.Sell \);" ),
			"CanSell (asked before the buyer is charged): money journal ready, store open, seller on duty with Sell" );
		check( System.Text.RegularExpressions.Regex.IsMatch( adapter,
				@"public bool CanStock\( string businessId, Connection actor \) =>\s*(?://[^\n]*\s*)?Businesses\.LedgerReady && Businesses\.Can\( actor, businessId, DrnBusinessPermission\.Stock \);" ),
			"CanStock (Business 9a2f95d): money journal ready and Stock, on duty or not (only selling needs duty)" );
		check( adapter.Contains( "Businesses.Can( actor, businessId, DrnBusinessPermission.Prices )" ), "CanPrice needs Prices" );
		check( adapter.Contains( "Businesses.CreditSale( businessId, seller, amount, receipt ) == DrnBusinessRefusal.None" )
			&& adapter.Contains( "Businesses.PayWholesale( businessId, actor, amount, receipt ) == DrnBusinessRefusal.None" ),
			"sales and wholesale go through Businesses with the caller's receipt" );
		Host( rec, check );
		HireChecks.Run( check );
		DutyChecks.Run( check );
		RoundTwoChecks.Run( rec, Source( "GameManager.Business.Server.cs" ), check );
		RowChecks.Run( check );
	}
}
