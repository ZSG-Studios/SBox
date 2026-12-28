using DarkRPNext;

// Editor dev session for businesses (see DrnDevSession). A throwaway "Dev General Store" plus the city Hospital,
// answered through the same replies and wire as the host. Nothing is stored; money moves only between in-memory
// numbers and the dev profile's wallet (bank). Never compiled with SERVER and inert unless DrnDevSession.Active.
//   rp_dev_business owner 0|1     the local player owns the store (else a Clerk, when 'employee' is on)
//   rp_dev_business employee 0|1  the local player works at the store as a Clerk (when not the owner)
//   rp_dev_business duty 0|1      the local player is on duty there
//   rp_dev_business mayor 0|1     the local player is the elected Mayor (heads the Hospital, edits the budget)
//   rp_dev_business funded 0|1    the treasury and the Hospital are funded (off: empty treasury, wage warning)
public sealed partial class GameManager
{
#if !SERVER
	private const long DevBizEmployee = 1000000000000001, DevBizNurse = 1000000000000002;
	private const string DevRewardsName = "Prize and event rewards (daily cap)";
	private const string DevBizStore = "dev.store", DevBizHospital = "drn.hospital";

	private sealed class DevBusiness
	{
		internal string Id, Name, Type;
		internal DrnBusinessGroup Group;
		internal long Balance;
		internal int Markup = 25;
		internal bool Open = true;
		internal List<DrnBusinessRoleRow> Roles = new();
		internal List<(long Account, string Name, string Role)> Staff = new();
		internal HashSet<long> Duty = new();
		internal List<DrnBusinessLogRow> Log = new();
	}

	private static bool devBizOwner = true, devBizEmployee, devBizDuty, devBizMayor, devBizFunded = true;
	private List<DevBusiness> devBusinesses;
	private int devTax = 5;
	private List<DrnCityBudgetLine> devBudget;
	private List<DrnCityBudgetChange> devBudgetLog;
	private (long Account, string Name) devHospitalHead;
	private readonly List<DrnBusinessServiceRow> devHospitalServices = new()
	{
		new( "heal", "Heal", 50, 10, 250 ), new( "treat", "Treatment", 100, 25, 500 ), new( "revive", "Revive", 250, 50, 1000 )
	};
	private long devTreasury = 25000, devBusinessNotice;

	[ConCmd( "rp_dev_business", Help = "Editor dev session: rp_dev_business <owner|employee|duty|mayor|funded> <0|1>, or no arguments to list." )]
	public static void DevBusinessToggle( string name = "", string value = "" )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_business needs the editor dev session (rp_dev_session 1)." ); return; }
		var on = value is "1" or "on" or "true";
		switch ( name )
		{
			case "owner": devBizOwner = on; break;
			case "employee": devBizEmployee = on; break;
			case "duty": devBizDuty = on; break;
			case "mayor": devBizMayor = on; break;
			case "funded": devBizFunded = on; if ( Current is { } m ) m.devTreasury = on ? 25000 : 0; break;
			case "": break;
			default: Log.Info( "Toggles: owner, employee, duty, mayor, funded." ); return;
		}
		Log.Info( $"Dev business: owner {devBizOwner}, employee {devBizEmployee}, duty {devBizDuty}, mayor {devBizMayor}, funded {devBizFunded}" );
		Current?.DevBusinessPush();
	}

	/// <summary>The dev toggles, for other dev sessions to follow (Stores' dev store): the local player owns the store,
	/// works there, is on duty there, and the store's markup.</summary>
	internal static (bool Owner, bool Employee, bool OnDuty, int Markup) DevBusinessState =>
		(devBizOwner, devBizEmployee, devBizDuty && (devBizOwner || devBizEmployee), Current?.devBusinesses?.FirstOrDefault( b => b.Id == DevBizStore )?.Markup ?? 25);

	private List<DevBusiness> DevBusinesses()
	{
		if ( devBusinesses is not null ) return devBusinesses;
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var store = new DevBusiness
		{
			Id = DevBizStore, Name = "Dev General Store", Type = "General store", Group = DrnBusinessGroup.Store, Balance = 4200,
			Roles =
			{
				new( "owner", "Owner", 0, DrnBusinessPermission.All, 0, 0, 1, 1 ),
				new( "manager", "Manager", 1, DrnBusinessPermission.Sell | DrnBusinessPermission.Stock | DrnBusinessPermission.Prices
					| DrnBusinessPermission.Hire | DrnBusinessPermission.Fire | DrnBusinessPermission.ViewAccount, 15, 0, 2, 0 ),
				new( "clerk", "Clerk", 2, DrnBusinessPermission.Sell, 10, 20, 6, 0 )
			},
			Staff = { (DevBizEmployee, "Test Employee", "clerk") },
			Duty = { DevBizEmployee }
		};
		store.Log.AddRange( new DrnBusinessLogRow[]
		{
			new( DrnBusinessLogKind.Sale, 120, DevBizEmployee, "Test Employee", "Apple x4", now - 300 ),
			new( DrnBusinessLogKind.Cut, 0, DevBizEmployee, "Test Employee", "$12", now - 300 ),
			new( DrnBusinessLogKind.NpcSale, 30, 0, "Clerk", "Bread", now - 1500 ),
			new( DrnBusinessLogKind.Wholesale, -400, 0, "Owner", "", now - 3600 ),
			new( DrnBusinessLogKind.Hired, 0, DevBizEmployee, "Test Employee", "Clerk", now - 7200 ),
		} );
		var hospital = new DevBusiness
		{
			Id = DevBizHospital, Name = "City Hospital", Type = "Hospital", Group = DrnBusinessGroup.Medical, Balance = 1800, Markup = 0,
			Roles =
			{
				new( "ceo", "CEO", 0, DrnBusinessPermission.All, 0, 0, 1, 0 ),
				new( "doctor", "Doctor", 1, DrnBusinessPermission.Serve | DrnBusinessPermission.Prices, 40, 60, 4, 0 ),
				new( "nurse", "Nurse", 2, DrnBusinessPermission.Serve, 30, 40, 6, 1 ),
			},
			Staff = { (DevBizNurse, "Test Nurse", "nurse") }
		};
		hospital.Log.Add( new( DrnBusinessLogKind.Funding, 400, 0, "City", "", now - 600 ) );
		devBudget = new() { new( "drn.police", "Police Department", 600 ), new( "drn.cityhall", "City Hall", 250 ),
			new( DevBizHospital, "City Hospital", 400 ), new( "drn.ems", "City EMS", 300 ),
			new( DrnBusinessRules.RewardsLine, DevRewardsName, 2000 ),
			new( DrnBusinessRules.WageLine( DevBizHospital, "nurse" ), "City Hospital · Nurse salary", 80 ) };
		devBudgetLog = new()
		{
			new( now - 1800, 0, "", true, 8, 5, new DrnCityBudgetLineChange[] { new( "drn.police", "Police Department", 900, 600 ), new( "drn.ems", "City EMS", 0, 300 ) } ),
			new( now - 7200, DevBizEmployee, "Former Mayor", false, 5, 8, new DrnCityBudgetLineChange[] { new( "drn.police", "Police Department", 600, 900 ), new( "drn.ems", "City EMS", 300, 0 ) } ),
		};
		return devBusinesses = new() { store, hospital };
	}

	private DevBusiness DevFind( string id ) => DevBusinesses().FirstOrDefault( b => b.Id == id );

	private static long DevLocalAccount => Connection.Local?.SteamId.Value ?? 0;

	// The local player's role at a dev business, or null.
	private DrnBusinessRoleRow? DevRole( DevBusiness b )
	{
		if ( b.Id == DevBizStore && devBizOwner ) return b.Roles[0];
		if ( b.Id == DevBizStore && devBizEmployee ) return b.Roles.First( r => r.Id == "clerk" );
		if ( b.Id == DevBizHospital && devBizMayor ) return b.Roles[0];
		return null;
	}

	private bool DevOnDuty( DevBusiness b ) => b.Id == DevBizStore && devBizDuty && DevRole( b ) is not null;

	private DrnBusinessStaffing DevStaffing( DevBusiness b ) =>
		!b.Open ? DrnBusinessStaffing.Closed : b.Duty.Count > 0 || DevOnDuty( b ) ? DrnBusinessStaffing.Staff : DrnBusinessStaffing.Npc;

	private void DevBusinessPush()
	{
		var local = Connection.Local;
		if ( !DrnDevSession.Active || local is null ) return;
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var mine = DevBusinesses().Where( b => DevRole( b ) is not null ).Select( b =>
		{
			var r = DevRole( b ).Value;
			return new DrnMyBusiness( b.Id, b.Name, r.Id, r.Name, r.Rank == 0, DevOnDuty( b ), r.Permissions );
		} );
		var invites = devBizOwner || devBizEmployee ? Array.Empty<string>() : new[]
		{
			DrnBusinessWire.Pack( new DrnBusinessInvite( DevBizStore, "Dev General Store", "clerk", "Clerk", DevBizEmployee, "Test Employee", now + 120 ) )
		};
		using ( Rpc.FilterInclude( local ) )
			ReceiveBusinessMine( local.Id, ++devBusinessNotice, DrnBusinessWire.Pack( mine ), string.Join( BusinessInviteSeparator, invites ) );
	}

	private void DevBusinessResult( Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string id )
	{
		var local = Connection.Local;
		if ( local is not null && request != Guid.Empty )
			using ( Rpc.FilterInclude( local ) )
				ReceiveBusinessResult( local.Id, request, (byte)action, (byte)refusal, id ?? "" );
		if ( refusal == DrnBusinessRefusal.None ) DevBusinessPush();
	}

	private DrnBusinessOverview DevOverview( DevBusiness b )
	{
		var role = DevRole( b );
		var sees = role is { } r && DrnBusinessRules.Has( r.Permissions, DrnBusinessPermission.ViewAccount );
		var funded = b.Group == DrnBusinessGroup.Medical && devBizFunded ? 400 : 0;
		var owned = b.Id == DevBizStore && devBizOwner;
		var staff = b.Staff.Count + (owned || (b.Id == DevBizHospital && devBizMayor) ? 1 : 0);
		return new DrnBusinessOverview( b.Id, b.Name, b.Type, b.Group, owned ? DevLocalAccount : 0, owned ? Connection.Local?.DisplayName ?? "You" : "City",
			!owned, sees ? b.Balance : -1, sees ? b.Log.Where( l => l.Kind is DrnBusinessLogKind.Sale or DrnBusinessLogKind.NpcSale ).Sum( l => l.Amount ) : -1,
			b.Duty.Count + (DevOnDuty( b ) ? 1 : 0), staff, b.Open, b.Markup, b.Group == DrnBusinessGroup.Store ? 75 : b.Markup, DevStaffing( b ),
			funded, b.Group == DrnBusinessGroup.Medical && !devBizFunded, role?.Name ?? "", role?.Permissions ?? DrnBusinessPermission.None, DevOnDuty( b ) );
	}

	private IEnumerable<DrnBusinessStaffRow> DevStaff( DevBusiness b )
	{
		var local = Connection.Local;
		if ( DevRole( b ) is { } r && local is not null )
			yield return new( local.SteamId.Value, local.DisplayName, r.Id, DevOnDuty( b ), true );
		foreach ( var s in b.Staff ) yield return new( s.Account, s.Name, s.Role, b.Duty.Contains( s.Account ), true );
	}

	private IEnumerable<DrnBusinessRoleRow> DevRoles( DevBusiness b ) =>
		b.Roles.Select( r => r with { Filled = b.Staff.Count( s => s.Role == r.Id ) + (DevRole( b )?.Id == r.Id ? 1 : 0) } );

	private DrnCityBudget DevBudget()
	{
		DevBusinesses();
		return new DrnCityBudget( devTreasury, devTax, 0, 20, 5000, devBizMayor ? DevLocalAccount : 0,
			devBizMayor ? Connection.Local?.DisplayName ?? "You" : "", !devBizMayor, devBizMayor, 300,
			devBizFunded ? devBudget.ToArray() : devBudget.Where( l => l.Target != DevBizHospital ).ToArray() ) { RewardsCapMax = 5000, SalaryMax = 1000 };
	}

	private static readonly DrnBusinessFoundType[] DevFoundTypes =
	{
		new( "store.general", "General store", DrnBusinessGroup.Store ), new( "store.gun", "Gun store", DrnBusinessGroup.Store ),
		new( "service.mechanic", "Mechanic", DrnBusinessGroup.Service ), new( "service.taxi", "Taxi company", DrnBusinessGroup.Service )
	};

	/// <summary>Sample open positions: joinable hospital nurse and courier seats, and a store clerk to apply for.</summary>
	private static IEnumerable<DrnBusinessOpeningRow> DevOpenings()
	{
		yield return new DrnBusinessOpeningRow( DevBizHospital, "City Hospital", DrnBusinessGroup.Medical, "nurse", "Nurse", 40, 20, 3, true, "City" );
		yield return new DrnBusinessOpeningRow( "drn.courier", "City Couriers", DrnBusinessGroup.Service, "courier", "Courier", 0, 50, 8, true, "City" );
		yield return new DrnBusinessOpeningRow( DevBizStore, "Dev General Store", DrnBusinessGroup.Store, "clerk", "Clerk", 0, 10, 2, false, "Test Owner" );
	}

	private IEnumerable<DrnCityPayRow> DevCityPay()
	{
		var hospital = DevFind( DevBizHospital );
		foreach ( var r in hospital.Roles )
		{
			var head = r.Rank == 0;
			var filled = head ? (devHospitalHead.Account != 0 ? 1 : 0) : hospital.Staff.Count( s => s.Role == r.Id );
			yield return new DrnCityPayRow( hospital.Id, hospital.Name, hospital.Group, r.Id, r.Name, r.Wage, r.CutPercent, r.Seats, filled,
				head, head ? devHospitalHead.Account : 0, head ? devHospitalHead.Name ?? "" : "" );
		}
		yield return new DrnCityPayRow( "drn.ems", "City EMS", DrnBusinessGroup.Medical, "chief", "EMS Chief", 80, 0, 1, 1, true, DevBizNurse, "Test Chief" );
		yield return new DrnCityPayRow( "drn.ems", "City EMS", DrnBusinessGroup.Medical, "paramedic", "Paramedic", 45, 25, 6, 0, false, 0, "" );
		yield return new DrnCityPayRow( "drn.police", "Police Department", DrnBusinessGroup.Government, "chief", "Chief of Police", 0, 0, 1, 0, true, 0, "" );
		yield return new DrnCityPayRow( "drn.police", "Police Department", DrnBusinessGroup.Government, "officer", "Officer", 50, 0, 8, 0, false, 0, "" );
	}

	partial void DevBusinessRead( Connection caller, byte action, string business, Guid request )
	{
		if ( DevSessionFor( caller ) is null ) return;
		var local = Connection.Local;
		var kind = (DrnBusinessAction)action;
		if ( kind == DrnBusinessAction.Overview && request == Guid.Empty ) { DevBusinessPush(); return; }
		using ( Rpc.FilterInclude( local ) )
		{
			switch ( kind )
			{
				case DrnBusinessAction.Overview or DrnBusinessAction.Log:
					if ( DevFind( business ) is not { } b ) { DevBusinessResult( request, kind, DrnBusinessRefusal.NoBusiness, business ); return; }
					if ( DevRole( b ) is not { } role ) { DevBusinessResult( request, kind, DrnBusinessRefusal.NotMember, business ); return; }
					if ( kind == DrnBusinessAction.Overview )
						ReceiveBusinessOverview( local.Id, request, DrnBusinessWire.Pack( DevOverview( b ) ), DrnBusinessWire.Pack( DevRoles( b ) ),
							DrnBusinessWire.Pack( DevStaff( b ) ) );
					else
					{
						var money = DrnBusinessRules.Has( role.Permissions, DrnBusinessPermission.ViewAccount );
						ReceiveBusinessLog( local.Id, request, b.Id, DrnBusinessWire.Pack( b.Log.Select( l => money ? l : l with { Amount = 0 } ) ) );
					}
					return;
				case DrnBusinessAction.Directory:
					var pawn = Player.FindLocalPlayer();
					var at = pawn.IsValid() ? pawn.WorldPosition : Vector3.Zero;
					var rows = DevBusinesses().Select( ( b, i ) => new DrnBusinessDirectoryRow( b.Id, b.Name, b.Type, b.Group,
							b.Id == DevBizStore && devBizOwner ? DevLocalAccount : 0, b.Id == DevBizStore && devBizOwner ? local.DisplayName : "City",
							!(b.Id == DevBizStore && devBizOwner), DevStaffing( b ), b.Duty.Count + (DevOnDuty( b ) ? 1 : 0), b.Open,
							DevRoles( b ).Where( r => r.Rank > 0 ).Sum( r => Math.Max( 0, r.Seats - r.Filled ) ), true, at.x + 400 * (i + 1), at.y, at.z ) )
						.Concat( new[]
						{
							new DrnBusinessDirectoryRow( "drn.police", "Police Department", "Police Department", DrnBusinessGroup.Government, 0, "City", true,
								DrnBusinessStaffing.Closed, 0, true, 8, false, 0, 0, 0 ),
							new DrnBusinessDirectoryRow( "drn.ems", "City EMS", "EMS", DrnBusinessGroup.Medical, 0, "City", true,
								DrnBusinessStaffing.Npc, 0, true, 6, false, 0, 0, 0 ),
							new DrnBusinessDirectoryRow( "drn.taxi", "City Cabs", "Taxi company", DrnBusinessGroup.Service, 0, "City", true,
								DrnBusinessStaffing.Closed, 0, false, 7, false, 0, 0, 0 ),
							new DrnBusinessDirectoryRow( "drn.mechanic", "Downtown Garage", "Mechanic", DrnBusinessGroup.Service, 0, "City", true,
								DrnBusinessStaffing.Closed, 0, true, 7, false, 0, 0, 0 ),
							new DrnBusinessDirectoryRow( "drn.courier", "City Couriers", "Courier company", DrnBusinessGroup.Service, 0, "City", true,
								DrnBusinessStaffing.Closed, 0, true, 7, false, 0, 0, 0 ),
						} );
					ReceiveBusinessDirectory( local.Id, request, DrnBusinessWire.Pack( rows ) );
					return;
				case DrnBusinessAction.Budget:
					ReceiveCityBudget( local.Id, request, DrnBusinessWire.Pack( DevBudget() ) );
					return;
				case DrnBusinessAction.Services:
					if ( DevFind( business ) is not { } served ) { DevBusinessResult( request, kind, DrnBusinessRefusal.NoBusiness, business ); return; }
					ReceiveBusinessServices( local.Id, request, served.Id,
						DrnBusinessWire.Pack( served.Id == DevBizHospital ? devHospitalServices : Enumerable.Empty<DrnBusinessServiceRow>() ) );
					return;
				case DrnBusinessAction.CityPay:
					ReceiveCityPay( local.Id, request, DrnBusinessWire.Pack( DevCityPay() ) );
					return;
				case DrnBusinessAction.FoundOptions:
					// rp_dev_business owner 0: the dev player looks at an owned, unused building and may found one.
					ReceiveBusinessFoundOptions( local.Id, request, 500, devBizOwner ? 1 : 0, 1, devBizOwner ? "" : "downtown.dev_shop",
						devBizOwner ? "" : "Dev Corner Shop", DrnBusinessWire.Pack( DevFoundTypes ) );
					return;
				case DrnBusinessAction.Openings:
					ReceiveBusinessOpenings( local.Id, request, DrnBusinessWire.Pack( DevOpenings() ) );
					return;
				case DrnBusinessAction.Applications:
				{
					var applicationRows = DevApplicationRows( business ?? "", out var applicationRefusal );
					if ( applicationRows is null ) { DevBusinessResult( request, kind, applicationRefusal, business ); return; }
					ReceiveBusinessApplications( local.Id, request, business ?? "", DrnBusinessWire.Pack( applicationRows ) );
					return;
				}
				case DrnBusinessAction.Contracts:
				{
					var contractRows = DevContractRows( business ?? "", out var contractRefusal );
					if ( contractRows is null ) { DevBusinessResult( request, kind, contractRefusal, business ); return; }
					ReceiveBusinessContracts( local.Id, request, business ?? "", DrnBusinessWire.Pack( contractRows ) );
					return;
				}
				case DrnBusinessAction.BudgetLog:
					DevBusinesses();
					ReceiveCityBudgetLog( local.Id, request, DrnBusinessWire.Pack( devBudgetLog ) );
					return;
			}
		}
	}

	partial void DevBusinessAct( Connection caller, byte action, string business, long player, string role, int a, int b, int c, bool flag, string text, Guid request )
	{
		var dev = DevSessionFor( caller );
		if ( dev is null || request == Guid.Empty || !Enum.IsDefined( typeof( DrnBusinessAction ), action ) ) return;
		var kind = (DrnBusinessAction)action;
		DevBusinessResult( request, kind, DevBusinessDo( dev, kind, business ?? "", player, role ?? "", a, b, c, flag, text ?? "" ), business );
	}

	private DrnBusinessRefusal DevBusinessDo( DevProfile dev, DrnBusinessAction kind, string id, long player, string roleId, int a, int b, int c, bool flag, string text )
	{
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var me = Connection.Local?.DisplayName ?? "You";
		if ( kind == DrnBusinessAction.Budget )
		{
			if ( !devBizMayor ) return DrnBusinessRefusal.NotMayor;
			var lines = DrnBusinessWire.UnpackLines( text );
			if ( a is < 0 or > 20 || lines.Any( l => l.PerTick < 0 || l.PerTick > (DrnBusinessRules.TryWageLine( l.Target, out _, out _ ) ? 1000 : 5000) ) ) return DrnBusinessRefusal.OutOfBounds;
			var before = devBudget.Select( l => (l.Target, l.PerTick) ).ToArray();
			var names = devBudget.GroupBy( l => l.Target ).ToDictionary( g => g.Key, g => g.First().Name );
			var taxBefore = devTax;
			devTax = a;
			devBudget = lines.Select( l => new DrnCityBudgetLine( l.Target, l.Target == DrnBusinessRules.RewardsLine ? DevRewardsName : names.TryGetValue( l.Target, out var known ) ? known : DevFind( l.Target )?.Name ?? l.Target, l.PerTick ) ).ToList();
			devBudgetLog.Insert( 0, DrnBusinessWire.Diff( now, DevLocalAccount, me, false, taxBefore, before, a, lines,
				t => DevFind( t )?.Name ?? names.GetValueOrDefault( t ) ?? t ) );
			if ( devBudgetLog.Count > 20 ) devBudgetLog.RemoveAt( 20 );
			return DrnBusinessRefusal.None;
		}
		if ( kind is DrnBusinessAction.Apply or DrnBusinessAction.ApplicationAccept or DrnBusinessAction.ApplicationDecline or DrnBusinessAction.ApplicationWithdraw )
			return DevApplicationDo( kind, id, roleId, text );
		if ( kind is DrnBusinessAction.ContractOffer or DrnBusinessAction.ContractAccept or DrnBusinessAction.ContractDecline
			or DrnBusinessAction.ContractDone or DrnBusinessAction.ContractCancel )
			return DevContractDo( dev, kind, id, player, a, b, text );
		if ( kind == DrnBusinessAction.Join )
			// As on the server: the city hospital's nurse role is open (the dev member list stays as it is); the dev store is
			// owned by a player, so it is not.
			return DevFind( id ) is null ? DrnBusinessRefusal.NoBusiness
				: id == DevBizHospital ? DrnBusinessRefusal.None : DrnBusinessRefusal.NotAllowedType;
		if ( kind == DrnBusinessAction.SetFee )
		{
			if ( DevFind( id ) is not { } priced ) return DrnBusinessRefusal.NoBusiness;
			if ( DevRole( priced ) is not { } pricer ) return DrnBusinessRefusal.NotMember;
			if ( !DrnBusinessRules.Has( pricer.Permissions, DrnBusinessPermission.Prices ) ) return DrnBusinessRefusal.NoPermission;
			var at = priced.Id == DevBizHospital ? devHospitalServices.FindIndex( s => s.Id == roleId ) : -1;
			if ( at < 0 ) return DrnBusinessRefusal.NotAllowedType;
			var service = devHospitalServices[at];
			if ( a < service.MinFee || a > service.MaxFee ) return DrnBusinessRefusal.OutOfBounds;
			devHospitalServices[at] = service with { Fee = a };
			priced.Log.Insert( 0, new( DrnBusinessLogKind.Settings, 0, DevLocalAccount, me, $"{service.Name} fee ${a}", now ) );
			return DrnBusinessRefusal.None;
		}
		if ( kind is DrnBusinessAction.Appoint or DrnBusinessAction.Dismiss )
		{
			if ( !devBizMayor ) return DrnBusinessRefusal.NotMayor;
			if ( DevFind( id ) is not { } dept ) return DrnBusinessRefusal.NoBusiness;
			if ( dept.Group == DrnBusinessGroup.Store ) return DrnBusinessRefusal.NotAllowedType;
			if ( kind == DrnBusinessAction.Dismiss )
			{
				if ( devHospitalHead.Account == 0 ) return DrnBusinessRefusal.NotMember;
				dept.Log.Insert( 0, new( DrnBusinessLogKind.Fired, 0, devHospitalHead.Account, devHospitalHead.Name, "", now ) );
				devHospitalHead = default;
				return DrnBusinessRefusal.None;
			}
			if ( player <= 0 || player == DevLocalAccount ) return DrnBusinessRefusal.AlreadyEmployed;
			var who = dept.Staff.FirstOrDefault( s => s.Account == player );
			if ( who.Account == 0 && player != DevBizEmployee ) return DrnBusinessRefusal.NotOnline;
			var headName = who.Account != 0 ? who.Name : "Test Employee";
			dept.Staff.RemoveAll( s => s.Account == player );
			devHospitalHead = (player, headName);
			dept.Log.Insert( 0, new( DrnBusinessLogKind.Hired, 0, player, headName, $"{dept.Roles[0].Name} (appointed by the Mayor)", now ) );
			return DrnBusinessRefusal.None;
		}
		if ( kind == DrnBusinessAction.Register )
		{
			// rp_dev_business owner 0 offers the owned, unused Dev Corner Shop (FoundOptions): founding it makes the dev player the
			// owner of the dev store under the chosen name and type, with the $500 fee in its log. Owner 1 has no building left.
			if ( DrnBusinessRules.CleanName( text ) is not { } founded ) return DrnBusinessRefusal.InvalidName;
			if ( devBizOwner ) return DrnBusinessRefusal.NotPropertyOwner;
			if ( DevFoundTypes.FirstOrDefault( t => t.Id == id ) is not { Id: not null } chosen ) return DrnBusinessRefusal.NotAllowedType;
			var shop = DevFind( DevBizStore );
			shop.Name = founded;
			shop.Type = chosen.Name;
			shop.Group = chosen.Group;
			shop.Log.Insert( 0, new( DrnBusinessLogKind.Registration, 500, DevLocalAccount, me, founded, now ) );
			devBizOwner = true;
			devBizEmployee = false;
			DevBusinessPush();
			return DrnBusinessRefusal.None;
		}
		if ( DevFind( id ) is not { } biz ) return DrnBusinessRefusal.NoBusiness;
		if ( kind == DrnBusinessAction.Accept || kind == DrnBusinessAction.Decline )
		{
			if ( biz.Id != DevBizStore || devBizOwner || devBizEmployee ) return DrnBusinessRefusal.NoInvite;
			devBizEmployee = kind == DrnBusinessAction.Accept;
			return DrnBusinessRefusal.None;
		}
		if ( DevRole( biz ) is not { } mine ) return DrnBusinessRefusal.NotMember;
		bool Can( DrnBusinessPermission p ) => DrnBusinessRules.Has( mine.Permissions, p );
		int RankOf( string r ) => biz.Roles.FirstOrDefault( x => x.Id == r ).Id is null ? -1 : biz.Roles.First( x => x.Id == r ).Rank;
		switch ( kind )
		{
			case DrnBusinessAction.Invite:
				if ( !Can( DrnBusinessPermission.Hire ) ) return DrnBusinessRefusal.NoPermission;
				if ( RankOf( roleId ) <= 0 ) return DrnBusinessRefusal.InvalidRole;
				if ( !DrnBusinessRules.Outranks( mine.Rank, RankOf( roleId ) ) ) return DrnBusinessRefusal.NoPermission;
				if ( biz.Staff.Any( s => s.Account == player ) ) return DrnBusinessRefusal.AlreadyEmployed;
				if ( player != DevBizEmployee && player != DevBizNurse ) return DrnBusinessRefusal.NotOnline;
				biz.Staff.Add( (player, player == DevBizEmployee ? "Test Employee" : "Test Nurse", roleId) );
				biz.Log.Insert( 0, new( DrnBusinessLogKind.Hired, 0, player, "Test Employee", roleId, now ) );
				return DrnBusinessRefusal.None;
			case DrnBusinessAction.Fire:
			case DrnBusinessAction.SetRole:
			{
				var at = biz.Staff.FindIndex( s => s.Account == player );
				if ( at < 0 ) return DrnBusinessRefusal.NotMember;
				if ( !Can( kind == DrnBusinessAction.Fire ? DrnBusinessPermission.Fire : DrnBusinessPermission.Hire )
					|| !DrnBusinessRules.Outranks( mine.Rank, RankOf( biz.Staff[at].Role ) ) ) return DrnBusinessRefusal.NoPermission;
				if ( kind == DrnBusinessAction.Fire )
				{
					biz.Log.Insert( 0, new( DrnBusinessLogKind.Fired, 0, player, biz.Staff[at].Name, "", now ) );
					biz.Staff.RemoveAt( at );
					biz.Duty.Remove( player );
					return DrnBusinessRefusal.None;
				}
				if ( RankOf( roleId ) <= 0 ) return DrnBusinessRefusal.InvalidRole;
				if ( !DrnBusinessRules.Outranks( mine.Rank, RankOf( roleId ) ) ) return DrnBusinessRefusal.NoPermission;
				biz.Staff[at] = biz.Staff[at] with { Role = roleId };
				return DrnBusinessRefusal.None;
			}
			case DrnBusinessAction.EditRole:
			{
				var at = biz.Roles.FindIndex( r => r.Id == roleId );
				if ( at < 0 || biz.Roles[at].Rank == 0 ) return DrnBusinessRefusal.InvalidRole;
				if ( !Can( DrnBusinessPermission.Roles ) || !DrnBusinessRules.Outranks( mine.Rank, biz.Roles[at].Rank ) ) return DrnBusinessRefusal.NoPermission;
				if ( a is < 0 or > 100 || b is < 0 or > 100_000 || c is < 1 or > DrnBusinessRules.MaxSeats ) return DrnBusinessRefusal.OutOfBounds;
				biz.Roles[at] = biz.Roles[at] with { CutPercent = a, Wage = b, Seats = c };
				biz.Log.Insert( 0, new( DrnBusinessLogKind.RoleEdited, 0, DevLocalAccount, me, $"{biz.Roles[at].Name}: {a}% cut, ${b} wage, {c} seats", now ) );
				return DrnBusinessRefusal.None;
			}
			case DrnBusinessAction.Settings:
				if ( !Can( DrnBusinessPermission.Settings ) ) return DrnBusinessRefusal.NoPermission;
				if ( biz.Group == DrnBusinessGroup.Store ? a is < 0 or > 75 : a != biz.Markup ) return DrnBusinessRefusal.OutOfBounds;
				biz.Markup = a;
				biz.Open = flag;
				biz.Log.Insert( 0, new( DrnBusinessLogKind.Settings, 0, DevLocalAccount, me, $"{(flag ? "Open" : "Closed")}, {a}% markup", now ) );
				return DrnBusinessRefusal.None;
			case DrnBusinessAction.Duty:
				if ( biz.Id != DevBizStore ) return DrnBusinessRefusal.NoPremises;
				if ( !flag && !devBizDuty ) return DrnBusinessRefusal.NotOnDuty;
				if ( flag && !biz.Open ) return DrnBusinessRefusal.Closed;
				devBizDuty = flag;
				biz.Log.Insert( 0, new( flag ? DrnBusinessLogKind.OnDuty : DrnBusinessLogKind.OffDuty, 0, DevLocalAccount, me, "", now ) );
				return DrnBusinessRefusal.None;
			case DrnBusinessAction.Withdraw:
			case DrnBusinessAction.Deposit:
			{
				var withdraw = kind == DrnBusinessAction.Withdraw;
				if ( withdraw && !Can( DrnBusinessPermission.Withdraw ) ) return DrnBusinessRefusal.NoPermission;
				if ( biz.Id == DevBizHospital ) return DrnBusinessRefusal.CityOwned; // city money moves only through the budget
				if ( a is <= 0 or > DrnBusinessRules.MaxAmount ) return DrnBusinessRefusal.InvalidAmount;
				if ( withdraw ? a > biz.Balance : a > dev.Wallet ) return withdraw ? DrnBusinessRefusal.NotEnoughFunds : DrnBusinessRefusal.NotEnoughMoney;
				biz.Balance += withdraw ? -a : a;
				dev.Wallet += withdraw ? a : -a;
				biz.Log.Insert( 0, new( withdraw ? DrnBusinessLogKind.Withdraw : DrnBusinessLogKind.Deposit, withdraw ? -a : a, DevLocalAccount, me, "", now ) );
				DevBankPush( dev );
				return DrnBusinessRefusal.None;
			}
			case DrnBusinessAction.Quit:
				if ( mine.Rank == 0 ) return DrnBusinessRefusal.InvalidRole;
				devBizEmployee = devBizDuty = false;
				return DrnBusinessRefusal.None;
			default:
				return DrnBusinessRefusal.Unavailable;
		}
	}
#endif
}
