using System.Text.Json;
using DarkRPNext;

// Businesses on the dedicated host. The actor is always Rpc.Caller's own ready session (and live pawn where range
// matters). Records, roles, staff and duty live in BusinessBook; money moves only through IBusinessLedger, which the
// money journal implements (Banking/Server). A ledger exception means the entry may have committed: the receipt is
// fixed, so the next attempt answers Repeated instead of paying twice.
public sealed partial class GameManager
{
	private readonly BusinessConfig businessConfig = new();
	private readonly CityBudgetConfig cityBudgetConfig = new();
	private BusinessBook businessBook;
	private bool businessConfigTried;
	private RealTimeSince sinceBusinessTick;
	private long businessNotice;
	private long businessPaidTick = -1;
	private double businessPayRetry;
	private bool treasuryOpened;
	// Paced per player and per kind of read: a page sends several different reads at once. Acts share one slot (-1).
	private readonly Dictionary<(Guid Caller, int Read), double> businessNextRequest = new();
	private readonly Dictionary<Guid, string> businessPushed = new();
	private readonly HashSet<string> wageWarnings = new( StringComparer.Ordinal );
	private readonly Dictionary<string, DrnBusinessStaffing> businessStaffing = new( StringComparer.Ordinal );
	private CityBudgetRecord cityBudgetRecord;

	/// <summary>A Mayor's budget as stored: <c>drn_city_budget/&lt;revision&gt;.json</c>, create-only.</summary>
	internal sealed record CityBudgetLineRecord( string Target, int PerTick );
	internal sealed record CityBudgetRecord( int Version, long Mayor, int SalesTaxPercent, CityBudgetLineRecord[] Lines, long Revision, long UnixSeconds,
		string MayorName = null );
	private const string CityBudgetRoot = "drn_city_budget";
	private const int CityBudgetLogRows = 20;

	/// <summary>Public budget changes, newest first: every stored revision plus in-memory no-Mayor default resets.</summary>
	private readonly List<DrnCityBudgetChange> cityBudgetChanges = new();
	private (int Tax, IReadOnlyList<(string Target, int PerTick)> Lines, bool IsDefault, long Mayor)? cityBudgetSeen;

	/// <summary>The money journal for business accounts, once Banking/Server attach it to Profiles; null until then.</summary>
	private IBusinessLedger BusinessLedger => (object)profiles as IBusinessLedger;

	private static long BusinessUnix => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	internal BusinessPolicy BusinessSettings => businessConfig.Current;
	internal CityBudgetPolicy CityBudgetRules => cityBudgetConfig.Current;
	internal BusinessBook LoadedBusinessBook => EnsureBusinesses() ? businessBook : null;

	/// <summary>The elected Mayor in office (SteamID64), or 0.</summary>
	internal long CityHead => officeHolder != 0 && RealTime.NowDouble < termEnd ? officeHolder : 0;

	private DrnBusinessGroup? BusinessGroupOf( string type ) => businessConfig.Current.Type( type )?.Group;

	// ------------------------------------------------------------------ start-up

	/// <summary>When loading the book failed, the next attempt waits until this (RealTime) so the log isn't flooded.</summary>
	private double businessLoadRetryAt;

	private bool EnsureBusinesses()
	{
		if ( businessBook?.Loaded == true ) return true;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() ) return false;
		if ( RealTime.NowDouble < businessLoadRetryAt ) return false;
		if ( !businessConfigTried )
		{
			businessConfigTried = true;
			if ( !businessConfig.TryReload( out var error ) ) Log.Warning( error );
			if ( !cityBudgetConfig.TryReload( out error ) ) Log.Warning( error );
		}
		try
		{
			var data = FileSystem.Data;
			var store = new BusinessStore(
				root => data.DirectoryExists( root ) ? data.FindDirectory( root, "*", false ).Select( d => $"{root}/{d}" ) : Array.Empty<string>(),
				dir => data.DirectoryExists( dir ) ? data.FindFile( dir, "*.json", false ) : Array.Empty<string>(),
				path => data.FileExists( path ) ? data.ReadAllText( path ) : null,
				( path, bytes ) =>
				{
					var dir = path[..path.LastIndexOf( '/' )];
					if ( !data.DirectoryExists( dir ) ) data.CreateDirectory( dir );
					using var stream = data.OpenWrite( path, System.IO.FileMode.CreateNew );
					stream.Write( bytes, 0, bytes.Length );
					stream.Flush();
				} );
			var book = new BusinessBook( store, () => RealTime.NowDouble ) { GroupOf = BusinessGroupOf, Renamed = CurrentPremises };
			book.Load();
			businessBook = book;
			businessLogSince = BusinessNow;
			var policy = businessConfig.Current;
			var unix = BusinessUnix;
			foreach ( var seed in policy.Seeds )
			{
				try
				{
					var refusal = book.Ensure( seed.Id, seed.Name, policy.Type( seed.Type ), seed.Premises, policy, unix );
					if ( refusal != DrnBusinessRefusal.None ) Log.Warning( $"[drn.business] {seed.Id} not created: {refusal}" );
				}
				catch ( Exception e ) { Log.Warning( $"[drn.business] Seed {seed.Id} skipped: {e}" ); }
			}
		}
		catch ( Exception e )
		{
			// The book itself could not load: businesses stay off and the next tick tries again. The stack names the step.
			businessBook = null;
			businessLoadRetryAt = RealTime.NowDouble + 30;
			Log.Warning( $"[drn.business] Businesses unavailable: {e}" );
			return false;
		}
		// Later steps are each guarded: a failure there is logged with its stack and never takes businesses down.
		StartupStep( "city budget", LoadCityBudget );
		Log.Info( $"[drn.business] {businessBook.All.Count()} businesses loaded" );
		StartupStep( "store binding", BusinessesLoaded );
		StartupStep( "city office appointments", () => cityAppointments ??= DarkRPNext.Api.Rp.CityOffice.SetAppointments( new CityAppointments( this ) ) );
		return true;
	}

	/// <summary>Other files react once records are loaded (the Stores adapter binds here).</summary>
	partial void BusinessesLoaded();

	private static void StartupStep( string step, Action run )
	{
		try { run(); }
		catch ( Exception e ) { Log.Warning( $"[drn.business] Start-up step '{step}' failed; businesses stay on without it: {e}" ); }
	}

	[ConCmd( "rp_business_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload darkrp/business.json and darkrp/city-budget.json." )]
	public static void ReloadBusinessPolicy( Connection caller )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { } manager ) return;
		if ( !manager.businessConfig.TryReload( out var error ) ) { Log.Warning( error ); return; }
		if ( !manager.cityBudgetConfig.TryReload( out error ) ) { Log.Warning( error ); return; }
		if ( manager.businessBook?.Loaded == true )
			foreach ( var seed in manager.businessConfig.Current.Seeds )
				manager.businessBook.Ensure( seed.Id, seed.Name, manager.businessConfig.Current.Type( seed.Type ), seed.Premises,
					manager.businessConfig.Current, BusinessUnix );
		Log.Info( "[drn.business] Business and city budget settings loaded." );
	}

	// ------------------------------------------------------------------ city budget

	private void LoadCityBudget()
	{
		var data = FileSystem.Data;
		if ( !data.DirectoryExists( CityBudgetRoot ) ) return;
		var revisions = data.FindFile( CityBudgetRoot, "*.json", false )
			.Select( f => long.TryParse( f.EndsWith( ".json" ) ? f[..^5] : "", out var n ) && n > 0 ? n : 0 )
			.Where( n => n > 0 ).OrderBy( n => n ).ToArray();
		if ( revisions.Length == 0 ) return;
		var rules = cityBudgetConfig.Current;
		var history = new List<DrnCityBudgetChange>();
		var tax = rules.SalesTaxPercent;
		IReadOnlyList<(string Target, int PerTick)> lines = rules.DefaultLines;
		long previousMayor = 0;
		foreach ( var revision in revisions )
		{
			var record = ReadCityBudget( revision );
			if ( record is null ) continue;
			var next = record.Lines.Select( l => (l.Target, l.PerTick) ).ToArray();
			if ( record.Mayor != previousMayor && rules.ResetOnNewMayor ) { tax = rules.SalesTaxPercent; lines = rules.DefaultLines; }
			previousMayor = record.Mayor;
			history.Add( DrnBusinessWire.Diff( record.UnixSeconds, record.Mayor, record.MayorName ?? "Mayor", false, tax, lines,
				record.SalesTaxPercent, next, BudgetLineName ) );
			tax = record.SalesTaxPercent;
			lines = next;
		}
		history.Reverse();
		cityBudgetChanges.Clear();
		cityBudgetChanges.AddRange( history.Take( CityBudgetLogRows ) );
		var newest = ReadCityBudget( revisions[^1] );
		if ( newest is not null ) cityBudgetRecord = newest;
		else Log.Warning( "[drn.business] City budget record unreadable; the default budget applies." );
	}

	private static CityBudgetRecord ReadCityBudget( long revision )
	{
		try
		{
			var record = JsonSerializer.Deserialize<CityBudgetRecord>( FileSystem.Data.ReadAllText( $"{CityBudgetRoot}/{revision}.json" ) );
			return record is { Version: 1 } && record.Revision == revision && record.Lines is not null ? record : null;
		}
		catch ( Exception ) { return null; }
	}

	private string BudgetLineName( string target ) =>
		target == DrnBusinessRules.RewardsLine ? "Prize and event rewards (daily cap)" :
		DrnBusinessRules.TryWageLine( target, out var wageDept, out var wageRole )
			? $"{businessBook?.Get( wageDept )?.Name ?? wageDept} · {businessBook?.Get( wageDept )?.Role( wageRole )?.Name ?? wageRole} salary" :
		target.StartsWith( DrnBusinessRules.GroupPrefix ) ? $"All {target[DrnBusinessRules.GroupPrefix.Length..]}" : businessBook?.Get( target )?.Name ?? target;

	private void AddBudgetChange( DrnCityBudgetChange change )
	{
		cityBudgetChanges.Insert( 0, change );
		if ( cityBudgetChanges.Count > CityBudgetLogRows ) cityBudgetChanges.RemoveRange( CityBudgetLogRows, cityBudgetChanges.Count - CityBudgetLogRows );
		Businesses.RaiseBudget( change );
	}

	/// <summary>Each tick: when the budget in force falls back to the default (no Mayor, or a new Mayor), log that reset publicly.</summary>
	private void WatchBudgetDefault( long unix )
	{
		var now = EffectiveBudget();
		if ( cityBudgetSeen is { } seen && now.IsDefault && !seen.IsDefault )
			AddBudgetChange( DrnBusinessWire.Diff( unix, 0, "", true, seen.Tax, seen.Lines, now.Tax, now.Lines, BudgetLineName ) );
		cityBudgetSeen = now;
	}

	/// <summary>The budget in force: the Mayor's own while they hold office, else the configured default.</summary>
	internal (int Tax, IReadOnlyList<(string Target, int PerTick)> Lines, bool IsDefault, long Mayor) EffectiveBudget()
	{
		var rules = cityBudgetConfig.Current;
		var head = CityHead;
		if ( cityBudgetRecord is { } r && head != 0 && (r.Mayor == head || !rules.ResetOnNewMayor) )
			return (rules.ClampTax( r.SalesTaxPercent ), r.Lines.Select( l => (l.Target, Math.Min( l.PerTick, rules.LineMax( l.Target ) )) ).ToArray(), false, r.Mayor);
		return (rules.SalesTaxPercent, rules.DefaultLines, true, 0);
	}

	internal int SalesTaxPercent => EffectiveBudget().Tax;

	private DrnBusinessRefusal SetCityBudget( long mayor, int tax, IReadOnlyList<(string Target, int PerTick)> lines )
	{
		var rules = cityBudgetConfig.Current;
		if ( mayor == 0 || mayor != CityHead ) return DrnBusinessRefusal.NotMayor;
		if ( tax < rules.TaxMin || tax > rules.TaxMax || CityBudgetPolicy.FundingCount( lines ) > rules.MaxLines
			|| lines.Count - CityBudgetPolicy.FundingCount( lines ) > rules.MaxSalaryLines
			|| lines.Any( l => !CityBudgetPolicy.ValidTarget( l.Target ) || l.PerTick < 0 || l.PerTick > rules.LineMax( l.Target ) )
			|| lines.Select( l => l.Target ).Distinct().Count() != lines.Count ) return DrnBusinessRefusal.OutOfBounds;
		foreach ( var (target, _) in lines )
		{
			if ( !DrnBusinessRules.TryWageLine( target, out var department, out var roleId ) ) continue;
			if ( businessBook.Get( department ) is not { } dept || !businessBook.IsGovernmentHeaded( dept ) ) return DrnBusinessRefusal.NoBusiness;
			if ( dept.Role( roleId ) is null ) return DrnBusinessRefusal.InvalidRole;
		}
		if ( lines.Any( l => !l.Target.StartsWith( DrnBusinessRules.GroupPrefix ) && DrnBusinessRules.IsFundingLine( l.Target ) && businessBook.Get( l.Target ) is null ) )
			return DrnBusinessRefusal.NoBusiness;
		var before = EffectiveBudget();
		var mayorName = OnlineAccount( mayor )?.DisplayName ?? "Mayor";
		var record = new CityBudgetRecord( 1, mayor, tax, lines.Select( l => new CityBudgetLineRecord( l.Target, l.PerTick ) ).ToArray(),
			0, BusinessUnix, mayorName );
		try
		{
			var data = FileSystem.Data;
			if ( !data.DirectoryExists( CityBudgetRoot ) ) data.CreateDirectory( CityBudgetRoot );
			// Number past every file on disk, readable or not: a cut-short newest file must not block later saves.
			record = record with
			{
				Revision = data.FindFile( CityBudgetRoot, "*.json", false )
					.Select( f => long.TryParse( f.EndsWith( ".json" ) ? f[..^5] : "", out var n ) ? n : 0 ).Append( 0 ).Max() + 1
			};
			var bytes = JsonSerializer.SerializeToUtf8Bytes( record );
			using var stream = data.OpenWrite( $"{CityBudgetRoot}/{record.Revision}.json", System.IO.FileMode.CreateNew );
			stream.Write( bytes, 0, bytes.Length );
			stream.Flush();
		}
		catch ( Exception ) { return DrnBusinessRefusal.Unavailable; }
		cityBudgetRecord = record;
		AddBudgetChange( DrnBusinessWire.Diff( record.UnixSeconds, mayor, mayorName, false, before.Tax, before.Lines, tax, lines, BudgetLineName ) );
		cityBudgetSeen = EffectiveBudget();
		var summary = $"Tax {tax}%, " + string.Join( ", ", lines.Select( l => $"{l.Target} ${l.PerTick}" ) );
		foreach ( var target in BudgetTargets( lines ).Select( t => t.Business.Id ).Distinct() )
			businessBook.Log( target, DrnBusinessLogKind.Budget, 0, mayor, "Mayor", summary, BusinessUnix );
		Log.Info( $"[drn.business] City budget set by {mayor}: {summary}" );
		return DrnBusinessRefusal.None;
	}

	/// <summary>Expand budget lines to (business, amount): a group line is shared evenly by the group's fundable businesses.</summary>
	private IEnumerable<(BusinessRecord Business, int Amount)> BudgetTargets( IReadOnlyList<(string Target, int PerTick)> lines )
	{
		var policy = businessConfig.Current;
		foreach ( var (target, perTick) in lines )
		{
			if ( perTick <= 0 ) continue;
			if ( target.StartsWith( DrnBusinessRules.GroupPrefix, StringComparison.Ordinal ) )
			{
				if ( !Enum.TryParse<DrnBusinessGroup>( target[DrnBusinessRules.GroupPrefix.Length..], true, out var group ) ) continue;
				var members = businessBook.All.Where( b => policy.Type( b.Type ) is { CityFundable: true } t && t.Group == group ).ToArray();
				if ( members.Length == 0 ) continue;
				var share = perTick / members.Length;
				if ( share <= 0 ) continue;
				foreach ( var b in members ) yield return (b, share);
			}
			else if ( businessBook.Get( target ) is { } b && policy.Type( b.Type )?.CityFundable == true ) yield return (b, perTick);
		}
	}

	// ------------------------------------------------------------------ frame

	/// <summary>Host, every frame (DrnBusinessSystem): invites, duty upkeep, staffing changes, pushes and the pay tick.</summary>
	internal void AdvanceBusinesses()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || sinceBusinessTick < 0.5f ) return;
		sinceBusinessTick = 0;
		// Switched off: end every shift first. Nobody could sell or clock out, so a store would stay staffed with no NPC.
		if ( !businessConfig.Current.Enabled && businessBook is { Loaded: true } off )
			foreach ( var (id, account) in off.AllOnDuty().ToArray() )
				EndBusinessDuty( id, account, RealTime.NowDouble, BusinessUnix );
		if ( !EnsureBusinesses() || !businessConfig.Current.Enabled ) return;
		var unix = BusinessUnix;
		var real = RealTime.NowDouble;
		businessBook.ExpireInvites( unix );
		businessContracts.Expire( unix );
		businessApplications.Expire( unix );

		// Off duty when the session is gone, the pawn died, or the member was removed.
		foreach ( var (id, account) in businessBook.AllOnDuty().ToArray() )
		{
			var owner = Connection.All.FirstOrDefault( c => c.SteamId.Value == account );
			var pawn = owner is null ? null : FindLivePlayer( owner );
			if ( owner is null || !ProfileReady( owner ) || !pawn.IsValid() || pawn.Health <= 0
				|| businessBook.RoleOf( businessBook.Get( id ), account, CityHead ) is null )
				EndBusinessDuty( id, account, real, unix );
			else if ( LeftTheStore( businessBook.Get( id ), account, pawn, real ) )
			{
				EndBusinessDuty( id, account, real, unix );
				Reply( owner, $"You left the store, so your shift at {businessBook.Get( id )?.Name} ended." );
			}
			else if ( AwayFromDuty( id, owner, account ) )
			{
				EndBusinessDuty( id, account, real, unix );
				Reply( owner, $"You were away, so your shift at {businessBook.Get( id )?.Name} ended." );
			}
		}

		// Staffing changes (NPC handover and the grace period) for other modules.
		foreach ( var record in businessBook.All )
		{
			var now = businessBook.Staffing( record, businessConfig.Current.Type( record.Type ), real, businessConfig.Current.GraceSeconds );
			if ( businessStaffing.TryGetValue( record.Id, out var before ) && before == now ) continue;
			businessStaffing[record.Id] = now;
			DarkRPNext.Businesses.RaiseStaffing( record.Id, now );
		}

		WatchBudgetDefault( unix );
		OpenTreasury();
		AdvanceBusinessPay( unix, real );

		foreach ( var session in sessions.Values.ToArray() ) PushMyBusinesses( session.Owner, unix );
		foreach ( var id in businessPushed.Keys.Where( id => !sessions.ContainsKey( id ) ).ToArray() )
		{
			businessPushed.Remove( id );
			foreach ( var key in businessNextRequest.Keys.Where( k => k.Caller == id ).ToArray() ) businessNextRequest.Remove( key );
		}
	}

	private void EndBusinessDuty( string id, long account, double real, long unix )
	{
		businessAbsence.Forget( id, account );
		if ( businessBook.SetDuty( id, account, false, real, unix ) ) DarkRPNext.Businesses.RaiseDuty( id, account, false );
	}

	private void OpenTreasury()
	{
		if ( treasuryOpened || BusinessLedger is not { } ledger ) return;
		var amount = cityBudgetConfig.Current.OpeningTreasury;
		treasuryOpened = true;
		if ( amount <= 0 ) return;
		var result = PostBusiness( BusinessPayouts.Opening( amount, BusinessUnix ) );
		if ( result == BankPostResult.Applied ) Log.Info( $"[drn.business] City treasury opened with ${amount}" );
		else if ( result is BankPostResult.Unavailable ) treasuryOpened = false;
	}

	private int PayInterval
	{
		get
		{
			var set = businessConfig.Current.PayIntervalSeconds;
			if ( set > 0 ) return set;
			var salary = payPreview?.Salaries.IntervalSeconds ?? 0;
			return salary > 0 ? salary : 300;
		}
	}

	/// <summary>Seconds until the next pay tick, for the overview.</summary>
	internal int SecondsToPay => PayInterval - (int)(BusinessUnix % PayInterval);

	// Once per interval (wall-clock aligned, so a restart inside the same tick finds the same receipts):
	// city funding first, then each business pays its on-duty members' wages while its account covers them.
	private void AdvanceBusinessPay( long unix, double real )
	{
		if ( BusinessLedger is not { } ledger ) return;
		RetryUnsettledPay( unix, real );
		if ( real < businessPayRetry ) return;
		var interval = PayInterval;
		var tick = unix / interval;
		if ( tick == businessPaidTick ) return;
		if ( businessPaidTick < 0 ) { businessPaidTick = tick; return; } // first tick after start-up: no back pay
		try
		{
			var budget = EffectiveBudget();
			var targets = BudgetTargets( budget.Lines ).ToArray();
			var salaries = SalaryLines( budget.Lines );
			var treasury = ledger.Balance( BusinessAccounts.Treasury );
			if ( treasury is null ) { businessPayRetry = real + 5; return; }
			var plan = DrnBusinessRules.PlanFunding( treasury.Value, targets.Select( t => t.Amount ).ToArray() );
			for ( var i = 0; i < targets.Length; i++ )
			{
				var (business, amount) = targets[i];
				if ( !plan[i] )
				{
					businessBook.Log( business.Id, DrnBusinessLogKind.FundingSkipped, 0, 0, "City", $"${amount}", unix );
					continue;
				}
				var entry = BusinessPayouts.Funding( business, amount, BusinessPayouts.Receipt( $"fund/{tick}/{business.Id}" ), unix );
				var pay = new UnsettledPay( entry, business.Id, amount, 0, "City" );
				var result = PostBusiness( entry );
				if ( result == BankPostResult.Applied ) RecordPay( pay, unix );
				else if ( result == BankPostResult.Unavailable ) KeepPay( pay, real );
			}

			foreach ( var business in businessBook.All )
			{
				// A closed business serves nobody, so it pays no wages; shifts stay as they are.
				if ( !business.Open ) { wageWarnings.Remove( business.Id ); continue; }
				var onDuty = businessBook.OnDutyIn( business.Id ).ToArray();
				// Members only: the owner pays themself by withdrawing, and the Mayor (who heads city departments without being a
				// member) is never paid a department wage they set.
				var paid = onDuty.Where( a => business.Member( a ) is not null )
					.Select( a => (Account: a, Wage: PublicWage( business, businessBook.RoleOf( business, a, CityHead ), salaries )) )
					.Where( x => x.Wage > 0 && x.Account != business.Owner ).ToArray();
				if ( paid.Length == 0 ) { wageWarnings.Remove( business.Id ); continue; }
				// No balance: the journal can't answer now. Post anyway; an Unavailable wage waits, and the ledger never overdraws.
				var balance = ledger.Balance( business.Account ) ?? long.MaxValue;
				var wages = DrnBusinessRules.PlanWages( balance, paid.Select( p => p.Wage ).ToArray() );
				var warned = false;
				for ( var i = 0; i < paid.Length; i++ )
				{
					var (account, wage) = paid[i];
					var name = businessBook.NameOf( business.Id, account );
					if ( !wages[i] )
					{
						warned = true;
						businessBook.Log( business.Id, DrnBusinessLogKind.WageSkipped, 0, account, name, $"${wage}", unix );
						continue;
					}
					var entry = BusinessPayouts.Wage( business, account, wage, BusinessPayouts.Receipt( $"wage/{tick}/{business.Id}/{account}" ), unix );
					var pay = new UnsettledPay( entry, business.Id, wage, account, name );
					var result = PostBusiness( entry );
					if ( result == BankPostResult.Applied ) RecordPay( pay, unix );
					else if ( result == BankPostResult.Unavailable ) KeepPay( pay, real );
				}
				if ( warned ) wageWarnings.Add( business.Id ); else wageWarnings.Remove( business.Id );
				if ( warned && WageWarningRecipient( business ) is { } owner )
					Reply( owner, $"{business.Name} couldn't pay every wage this time. Deposit money into the business account." );
			}
			businessPaidTick = tick;
		}
		catch ( Exception e )
		{
			// A post may have committed: the receipts are fixed for this tick, so the retry answers Repeated.
			Log.Warning( $"[drn.business] Pay tick interrupted, retrying: {e.Message}" );
			businessPayRetry = real + 5;
		}
	}

	// Wages and city funding the ledger answered Unavailable: the write threw and may have committed, or the journal was busy.
	// PostBusiness answers that instead of throwing, so the pay tick goes on and is not repeated. The exact entries wait here
	// and are resent by their fixed receipts until the ledger answers. In memory, like Banking's waiting fees.
	private sealed record UnsettledPay( BusinessEntry Entry, string Business, int Amount, long Account, string Name )
	{
		internal int Tries { get; init; }
	}

	private const double UnsettledPaySeconds = 5;
	private const int UnsettledPayTries = 120;
	private readonly List<UnsettledPay> unsettledPay = new();
	private double unsettledPayRetry;

	private void KeepPay( UnsettledPay pay, double real )
	{
		unsettledPay.Add( pay );
		unsettledPayRetry = real + UnsettledPaySeconds;
		Log.Warning( $"[drn.business] {pay.Entry.Kind} ${pay.Amount} at {pay.Business} (receipt {pay.Entry.Receipt:N}) waits for a retry" );
	}

	private void RecordPay( UnsettledPay pay, long unix )
	{
		var wage = pay.Entry.Kind == BusinessEntryKind.Wage;
		businessBook.Log( pay.Business, wage ? DrnBusinessLogKind.Wage : DrnBusinessLogKind.Funding, wage ? -pay.Amount : pay.Amount, pay.Account, pay.Name, "", unix );
		if ( !wage || OnlineAccount( pay.Account ) is not { } member ) return;
		Reply( member, $"Wage from {businessBook.Get( pay.Business )?.Name}: {DrnMoney.Text( pay.Amount )}." );
		PushBankBalances( member );
	}

	private void RetryUnsettledPay( long unix, double real )
	{
		if ( unsettledPay.Count == 0 || real < unsettledPayRetry ) return;
		unsettledPayRetry = real + UnsettledPaySeconds;
		foreach ( var pay in unsettledPay.ToArray() )
		{
			var result = PostBusiness( pay.Entry );
			// The throw also closed the worker's session: until they are back, Refused only means "no ready profile".
			var wait = result == BankPostResult.Unavailable
				|| (result == BankPostResult.Refused && pay.Account != 0 && OnlineAccount( pay.Account ) is null);
			var at = unsettledPay.IndexOf( pay );
			if ( wait && pay.Tries + 1 < UnsettledPayTries )
			{
				unsettledPay[at] = pay with { Tries = pay.Tries + 1 };
				continue;
			}
			unsettledPay.RemoveAt( at );
			if ( result is BankPostResult.Applied or BankPostResult.Repeated ) { RecordPay( pay, unix ); continue; }
			businessBook.Log( pay.Business, pay.Account != 0 ? DrnBusinessLogKind.WageSkipped : DrnBusinessLogKind.FundingSkipped, 0,
				pay.Account, pay.Name, $"{DrnMoney.Text( pay.Amount )}", unix );
			Log.Warning( $"[drn.business] {pay.Entry.Kind} ${pay.Amount} at {pay.Business} (receipt {pay.Entry.Receipt:N}) not paid: {result}" );
		}
	}

	private Connection WageWarningRecipient( BusinessRecord business )
	{
		var head = business.Owner != 0 ? business.Owner : businessBook.IsGovernmentHeaded( business ) ? CityHead : 0;
		return head == 0 ? null : Connection.All.FirstOrDefault( c => c.SteamId.Value == head && ProfileReady( c ) );
	}

	private readonly Dictionary<Guid, BusinessEntry> uncertainEntries = new();

	/// <summary>
	/// A retry of a payment whose post threw: resend the kept entry straight to the ledger, skipping the presence checks
	/// (the throw closed the buyer's profile session, and the ledger finds a landed receipt without one). Null when the
	/// receipt is not pending, so the caller builds a fresh entry.
	/// </summary>
	private DrnBusinessRefusal? RetryUncertain( Guid receipt )
	{
		if ( receipt == Guid.Empty || !uncertainEntries.TryGetValue( receipt, out var prior ) ) return null;
		var answer = Refusal( PostBusiness( prior ), DrnBusinessRefusal.NotEnoughMoney );
		if ( answer == DrnBusinessRefusal.None ) LogConfirmed( prior );
		return answer;
	}

	/// <summary>The first post threw, so its caller never logged it or pushed balances. The retry that confirms it does.</summary>
	private void LogConfirmed( BusinessEntry entry )
	{
		AfterPay( entry );
		if ( businessBook.Get( entry.Business ) is not { } record || BusinessLogMerge.Confirmed( entry, record.Account ) is not { } row ) return;
		var name = entry.Actor == 0 ? "Clerk" : businessBook.NameOf( record.Id, entry.Actor );
		businessBook.Log( record.Id, row.Kind, row.Amount, entry.Actor, name, "Confirmed on retry", BusinessUnix );
	}

	/// <summary>True while a post by this receipt may have committed and the ledger hasn't answered for it yet.</summary>
	internal bool HasUncertainPost( Guid receipt ) => uncertainEntries.ContainsKey( receipt );

	/// <summary>One post. Unavailable without a ledger; an exception is logged and answered Unavailable (the receipt makes a retry safe).</summary>
	internal BankPostResult PostBusiness( BusinessEntry entry )
	{
		if ( entry?.Valid != true ) return BankPostResult.Refused;
		if ( BusinessLedger is not { } ledger ) return BankPostResult.Unavailable;
		// A post that threw may have committed. A retry with the same receipt resends exactly that entry (the buyer's
		// cash/bank split or the seller may have changed since), so the ledger answers Repeated instead of Refused.
		if ( uncertainEntries.TryGetValue( entry.Receipt, out var prior ) ) entry = prior;
		try
		{
			var result = ledger.Post( entry );
			// A busy journal hasn't answered for a kept entry: keep it, or the next retry would build a different one.
			if ( result != BankPostResult.Unavailable ) uncertainEntries.Remove( entry.Receipt );
			return result;
		}
		catch ( Exception e )
		{
			if ( uncertainEntries.Count >= 256 ) uncertainEntries.Clear();
			uncertainEntries[entry.Receipt] = entry;
			Log.Error( e );
			foreach ( var leg in entry.Legs.Where( l => l.Kind is BusinessLegKind.PlayerBank or BusinessLegKind.PlayerCash ) )
				if ( Connection.All.FirstOrDefault( c => c.SteamId.Value == leg.Account ) is { } player ) ProfileUnavailable( player );
			return BankPostResult.Unavailable;
		}
	}

	private static DrnBusinessRefusal Refusal( BankPostResult result, DrnBusinessRefusal refused ) => result switch
	{
		BankPostResult.Applied or BankPostResult.Repeated => DrnBusinessRefusal.None,
		BankPostResult.Refused => refused,
		_ => DrnBusinessRefusal.Unavailable
	};

	// ------------------------------------------------------------------ actor

	private DrnBusinessRefusal BusinessActor( Connection caller, out long account, int read = -1 )
	{
		account = 0;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null || !ProfileReady( caller ) ) return DrnBusinessRefusal.Unavailable;
		var now = RealTime.NowDouble;
		if ( businessNextRequest.TryGetValue( (caller.Id, read), out var next ) && now < next ) return DrnBusinessRefusal.Busy;
		businessNextRequest[(caller.Id, read)] = now + businessConfig.Current.RequestIntervalMs / 1000.0;
		if ( !EnsureBusinesses() ) return DrnBusinessRefusal.Unavailable;
		if ( !businessConfig.Current.Enabled ) return DrnBusinessRefusal.Disabled;
		account = caller.SteamId.Value;
		return account > 0 ? DrnBusinessRefusal.None : DrnBusinessRefusal.Unavailable;
	}

	private Player BusinessPawn( Connection caller ) =>
		FindLivePlayer( caller ) is { } pawn && pawn.IsValid() && pawn.Scene == Scene && pawn.Health > 0
		&& ReferenceEquals( pawn.Network.Owner, caller ) ? pawn : null;

	partial void LogBusinessResult( Connection caller, DrnBusinessAction action, DrnBusinessRefusal refusal, string business );
	private void SendBusinessResult( Connection caller, Guid request, DrnBusinessAction action, DrnBusinessRefusal refusal, string business )
	{
		LogBusinessResult( caller, action, refusal, business );
		if ( caller is null || !Connection.All.Contains( caller ) ) return;
		if ( request != Guid.Empty )
			using ( Rpc.FilterInclude( caller ) )
				ReceiveBusinessResult( caller.Id, request, (byte)action, (byte)refusal, business ?? "" );
		if ( refusal == DrnBusinessRefusal.None ) PushMyBusinesses( caller, BusinessUnix );
	}

	private Connection OnlineAccount( long account ) =>
		account <= 0 ? null : Connection.All.FirstOrDefault( c => c.SteamId.Value == account && ProfileReady( c ) );

	// ------------------------------------------------------------------ pushes and reads

	private void PushMyBusinesses( Connection owner, long unix )
	{
		try
		{
			if ( owner is null || businessBook?.Loaded != true || !ProfileReady( owner ) || !Connection.All.Contains( owner ) ) return;
			var account = owner.SteamId.Value;
			var head = CityHead;
			var mine = businessBook.All
				.Select( b => (Business: b, Role: businessBook.RoleOf( b, account, head )) )
				.Where( x => x.Role is not null )
				.Select( x => new DrnMyBusiness( x.Business.Id, x.Business.Name, x.Role.Id, x.Role.Name, x.Role.Rank == DrnBusinessRules.OwnerRank,
					businessBook.OnDuty( x.Business.Id, account ), x.Role.Permissions ) );
			var invites = businessBook.Invites.Where( i => i.Target == account && i.Expires > unix )
				.Select( i => businessBook.Get( i.Business ) is { } b && b.Role( i.RoleId ) is { } r
					? DrnBusinessWire.Pack( new DrnBusinessInvite( b.Id, b.Name, r.Id, r.Name, i.From, i.FromName, i.Expires ) ) : null )
				.Where( x => x is not null );
			var packedMine = DrnBusinessWire.Pack( mine );
			var packedInvites = string.Join( BusinessInviteSeparator, invites );
			var key = packedMine + "\u001f" + packedInvites;
			if ( businessPushed.TryGetValue( owner.Id, out var last ) && last == key ) return;
			businessPushed[owner.Id] = key;
			using ( Rpc.FilterInclude( owner ) )
				ReceiveBusinessMine( owner.Id, ++businessNotice, packedMine, packedInvites );
		}
		catch ( Exception ) { Log.Warning( "Private business update unavailable." ); }
	}

	internal DrnBusinessOverview BusinessOverviewFor( BusinessRecord b, long viewer )
	{
		var policy = businessConfig.Current;
		var type = policy.Type( b.Type );
		var role = businessBook.RoleOf( b, viewer, CityHead );
		var sees = role is not null && DrnBusinessRules.Has( role.Permissions, DrnBusinessPermission.ViewAccount );
		var balance = sees ? BusinessLedger?.Balance( b.Account ) ?? -1 : -1;
		var funding = BudgetTargets( EffectiveBudget().Lines ).Where( t => t.Business.Id == b.Id ).Sum( t => (long)t.Amount );
		var store = type?.Group == DrnBusinessGroup.Store;
		return new DrnBusinessOverview( b.Id, b.Name, type?.Name ?? b.Type, type?.Group ?? DrnBusinessGroup.Service,
			b.Owner, b.CityOwned ? "City" : b.OwnerName, b.CityOwned, balance, sees ? businessBook.SalesToday( b.Id, BusinessUnix ) : -1,
			businessBook.OnDutyIn( b.Id ).Count, b.Members.Length + (b.CityOwned ? 0 : 1), b.Open, b.MarkupPercent,
			store && !b.CityOwned ? policy.OwnerMarkupMax : b.MarkupPercent,
			businessBook.Staffing( b, type, RealTime.NowDouble, policy.GraceSeconds ), funding, wageWarnings.Contains( b.Id ),
			role?.Name ?? "", role?.Permissions ?? DrnBusinessPermission.None, businessBook.OnDuty( b.Id, viewer ) );
	}

	internal IEnumerable<DrnBusinessStaffRow> BusinessStaffOf( BusinessRecord b )
	{
		var head = b.Owner != 0 ? b.Owner : businessBook.IsGovernmentHeaded( b ) ? CityHead : 0;
		if ( head != 0 )
			yield return new DrnBusinessStaffRow( head, b.Owner != 0 ? b.OwnerName : "Mayor", b.OwnerRole.Id,
				businessBook.OnDuty( b.Id, head ), OnlineAccount( head ) is not null );
		foreach ( var m in b.Members )
			yield return new DrnBusinessStaffRow( m.Account, m.Name, m.RoleId, businessBook.OnDuty( b.Id, m.Account ), OnlineAccount( m.Account ) is not null );
	}

	internal IEnumerable<DrnBusinessRoleRow> BusinessRolesOf( BusinessRecord b )
	{
		// A city department shows the salary the budget in force pays (the Mayor's line), not the stored role wage.
		var salaries = SalaryLines( EffectiveBudget().Lines );
		return b.Roles.OrderBy( r => r.Rank ).Select( r => new DrnBusinessRoleRow( r.Id, r.Name, r.Rank, r.Permissions, r.CutPercent, PublicWage( b, r, salaries ), r.Seats,
			r.Rank == 0 ? (b.Owner != 0 || (businessBook.IsGovernmentHeaded( b ) && CityHead != 0) ? 1 : 0) : b.Filled( r.Id ) ) );
	}

	internal IEnumerable<DrnBusinessDirectoryRow> BusinessDirectoryRows()
	{
		var policy = businessConfig.Current;
		var real = RealTime.NowDouble;
		foreach ( var b in businessBook.All )
		{
			var type = policy.Type( b.Type );
			var has = businessBook.TryGetSite( b.Id, out var site );
			var open = b.Roles.Where( r => r.Rank > 0 ).Sum( r => Math.Max( 0, r.Seats - b.Filled( r.Id ) ) );
			yield return new DrnBusinessDirectoryRow( b.Id, b.Name, type?.Name ?? b.Type, type?.Group ?? DrnBusinessGroup.Service,
				b.Owner, b.CityOwned ? "City" : b.OwnerName, b.CityOwned, businessBook.Staffing( b, type, real, policy.GraceSeconds ),
				businessBook.OnDutyIn( b.Id ).Count, b.Open, open, has, (float)site.X, (float)site.Y, (float)site.Z );
		}
	}

	internal DrnCityBudget CityBudgetView( long viewer )
	{
		var rules = cityBudgetConfig.Current;
		var budget = EffectiveBudget();
		var head = CityHead;
		var lines = budget.Lines.Select( l => new DrnCityBudgetLine( l.Target, BudgetLineName( l.Target ), l.PerTick ) ).ToList();
		// The rewards cap is always shown, so the Mayor can change it even when the budget in force has no line for it.
		if ( lines.All( l => l.Target != DrnBusinessRules.RewardsLine ) )
			lines.Add( new DrnCityBudgetLine( DrnBusinessRules.RewardsLine, BudgetLineName( DrnBusinessRules.RewardsLine ), RewardsCap ) );
		// Every city department role's salary is shown, so the Mayor can set any of them.
		foreach ( var b in businessBook.All.Where( businessBook.IsGovernmentHeaded ) )
			foreach ( var r in b.Roles.OrderBy( r => r.Rank ) )
				if ( DrnBusinessRules.WageLine( b.Id, r.Id ) is var line && lines.All( l => l.Target != line ) )
					lines.Add( new DrnCityBudgetLine( line, BudgetLineName( line ), r.Wage ) );
		return new DrnCityBudget( BusinessLedger?.Balance( BusinessAccounts.Treasury ) ?? -1, budget.Tax, rules.TaxMin, rules.TaxMax, rules.MaxLinePerTick,
			head, head == 0 ? "" : OnlineAccount( head )?.DisplayName ?? "Mayor", budget.IsDefault, head != 0 && head == viewer, PayInterval, lines ) { RewardsCapMax = rules.RewardsDailyCapMax, SalaryMax = rules.MaxSalary };
	}

	private void BusinessReadOnHost( Connection caller, byte action, string business, Guid request )
	{
		var kind = Enum.IsDefined( typeof( DrnBusinessAction ), action ) ? (DrnBusinessAction)action : DrnBusinessAction.Overview;
		// The list push (no request id) and a named overview are different reads.
		var refusal = BusinessActor( caller, out var account, (int)kind * 4 + (request == Guid.Empty ? 1 : 0) + (string.IsNullOrEmpty( business ) ? 2 : 0) );
		if ( refusal == DrnBusinessRefusal.Busy && request == Guid.Empty ) return;
		if ( refusal != DrnBusinessRefusal.None ) { SendBusinessResult( caller, request, kind, refusal, business ); return; }
		switch ( kind )
		{
			case DrnBusinessAction.Overview when request == Guid.Empty:
				businessPushed.Remove( caller.Id );
				PushMyBusinesses( caller, BusinessUnix );
				return;
			case DrnBusinessAction.Overview:
			case DrnBusinessAction.Log:
				if ( businessBook.Get( business ) is not { } b ) { SendBusinessResult( caller, request, kind, DrnBusinessRefusal.NoBusiness, business ); return; }
				if ( businessBook.RoleOf( b, account, CityHead ) is not { } role ) { SendBusinessResult( caller, request, kind, DrnBusinessRefusal.NotMember, business ); return; }
				using ( Rpc.FilterInclude( caller ) )
				{
					if ( kind == DrnBusinessAction.Overview )
						ReceiveBusinessOverview( caller.Id, request, DrnBusinessWire.Pack( BusinessOverviewFor( b, account ) ),
							DrnBusinessWire.Pack( BusinessRolesOf( b ) ), DrnBusinessWire.Pack( BusinessStaffOf( b ) ) );
					else
					{
						var money = DrnBusinessRules.Has( role.Permissions, DrnBusinessPermission.ViewAccount );
						var rows = BusinessLogRows( b, BusinessBook.LogRows )
							.Select( r => money ? r : r with { Amount = 0 } );
						ReceiveBusinessLog( caller.Id, request, b.Id, DrnBusinessWire.Pack( rows ) );
					}
				}
				return;
			case DrnBusinessAction.Directory:
				using ( Rpc.FilterInclude( caller ) ) ReceiveBusinessDirectory( caller.Id, request, DrnBusinessWire.Pack( BusinessDirectoryRows() ) );
				return;
			case DrnBusinessAction.Budget:
				using ( Rpc.FilterInclude( caller ) ) ReceiveCityBudget( caller.Id, request, DrnBusinessWire.Pack( CityBudgetView( account ) ) );
				return;
			case DrnBusinessAction.Services:
				if ( businessBook.Get( business ) is not { } served ) { SendBusinessResult( caller, request, kind, DrnBusinessRefusal.NoBusiness, business ); return; }
				using ( Rpc.FilterInclude( caller ) ) ReceiveBusinessServices( caller.Id, request, served.Id, DrnBusinessWire.Pack( BusinessServiceRows( served ) ) );
				return;
			case DrnBusinessAction.FoundOptions:
				SendFoundOptions( caller, account, request );
				return;
			case DrnBusinessAction.Applications:
			{
				var applicationRows = ApplicationRows( account, business, out var applicationRefusal );
				if ( applicationRows is null ) { SendBusinessResult( caller, request, kind, applicationRefusal, business ); return; }
				using ( Rpc.FilterInclude( caller ) ) ReceiveBusinessApplications( caller.Id, request, business ?? "", DrnBusinessWire.Pack( applicationRows ) );
				return;
			}
			case DrnBusinessAction.Contracts:
			{
				var contractRows = ContractRows( account, business, out var contractRefusal );
				if ( contractRows is null ) { SendBusinessResult( caller, request, kind, contractRefusal, business ); return; }
				using ( Rpc.FilterInclude( caller ) ) ReceiveBusinessContracts( caller.Id, request, business ?? "", DrnBusinessWire.Pack( contractRows ) );
				return;
			}
			case DrnBusinessAction.Openings:
				using ( Rpc.FilterInclude( caller ) ) ReceiveBusinessOpenings( caller.Id, request, DrnBusinessWire.Pack( BusinessOpeningRows() ) );
				return;
			case DrnBusinessAction.CityPay:
				using ( Rpc.FilterInclude( caller ) ) ReceiveCityPay( caller.Id, request, DrnBusinessWire.Pack( CityPayRows() ) );
				return;
			case DrnBusinessAction.BudgetLog:
				using ( Rpc.FilterInclude( caller ) ) ReceiveCityBudgetLog( caller.Id, request, DrnBusinessWire.Pack( cityBudgetChanges ) );
				return;
			default:
				SendBusinessResult( caller, request, kind, DrnBusinessRefusal.Unavailable, business );
				return;
		}
	}

	// ------------------------------------------------------------------ actions

	private void BusinessActOnHost( Connection caller, byte action, string business, long player, string role, int a, int b, int c,
		bool flag, string text, Guid request )
	{
		if ( request == Guid.Empty || !Enum.IsDefined( typeof( DrnBusinessAction ), action ) ) return;
		var kind = (DrnBusinessAction)action;
		var refusal = BusinessActor( caller, out var account );
		if ( refusal == DrnBusinessRefusal.None )
		{
			try { refusal = BusinessAct( caller, account, kind, business ?? "", player, role ?? "", a, b, c, flag, text ?? "" ); }
			catch ( Exception e )
			{
				Log.Warning( $"[drn.business] {kind} failed: {e.Message}" );
				refusal = DrnBusinessRefusal.Unavailable;
			}
		}
		SendBusinessResult( caller, request, kind, refusal, business );
		if ( refusal == DrnBusinessRefusal.None && OnlineAccount( player ) is { } other ) PushMyBusinesses( other, BusinessUnix );
	}

	/// <summary>Businesses.JoinOpen: the actor joins the open role of a city-owned business, then sees it in their list.</summary>
	internal DrnBusinessRefusal BusinessJoinOpen( Connection actor, string id )
	{
		var refusal = BusinessActor( actor, out var account );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		refusal = BusinessAct( actor, account, DrnBusinessAction.Join, id ?? "", 0, "", 0, 0, 0, false, "" );
		if ( refusal == DrnBusinessRefusal.None ) PushMyBusinesses( actor, BusinessUnix );
		return refusal;
	}

	private DrnBusinessRefusal BusinessAct( Connection caller, long account, DrnBusinessAction kind, string id, long player, string role,
		int a, int b, int c, bool flag, string text )
	{
		var policy = businessConfig.Current;
		var book = businessBook;
		var head = CityHead;
		var unix = BusinessUnix;
		var name = DrnBusinessRules.CleanName( caller.DisplayName ) ?? "Player";
		switch ( kind )
		{
			case DrnBusinessAction.ContractOffer or DrnBusinessAction.ContractAccept or DrnBusinessAction.ContractDecline
				or DrnBusinessAction.ContractDone or DrnBusinessAction.ContractCancel:
				return ContractAct( caller, account, name, kind, id, player, a, b, text, unix );
			case DrnBusinessAction.Invite:
			{
				if ( OnlineAccount( player ) is not { } target ) return DrnBusinessRefusal.NotOnline;
				var refusal = book.Invite( id, account, name, head, player, role, policy, unix );
				if ( refusal == DrnBusinessRefusal.None && book.Get( id ) is { } record )
					Reply( target, $"{name} invited you to work at {record.Name} as {record.Role( role )?.Name}. Open the Business page or enter rp_business_accept {id}." );
				return refusal;
			}
			case DrnBusinessAction.Accept:
			{
				var refusal = book.Accept( id, account, name, head, policy, unix );
				if ( refusal == DrnBusinessRefusal.None ) businessApplications.Hired( id, account, unix );
				if ( refusal == DrnBusinessRefusal.None && book.Get( id ) is { } record && OnlineAccount( record.Owner ) is { } owner )
					Reply( owner, $"{name} joined {record.Name}." );
				return refusal;
			}
			case DrnBusinessAction.Decline:
				return book.Decline( id, account, unix );
			case DrnBusinessAction.Apply:
				return ApplyForRole( book, account, name, id, role, text, head, unix );
			case DrnBusinessAction.ApplicationAccept or DrnBusinessAction.ApplicationDecline or DrnBusinessAction.ApplicationWithdraw:
				return AnswerApplication( caller, account, name, kind, text, head, unix );
			case DrnBusinessAction.Join:
				return book.Join( id, account, name, head, book.Get( id ) is { } open ? policy.Type( open.Type )?.Open?.Id : null, policy, unix );
			case DrnBusinessAction.Fire:
			{
				var wasOnDuty = book.OnDuty( id, player );
				var refusal = book.Fire( id, account, head, player, unix );
				if ( refusal == DrnBusinessRefusal.None )
				{
					if ( wasOnDuty ) DarkRPNext.Businesses.RaiseDuty( id, player, false );
					if ( OnlineAccount( player ) is { } fired ) Reply( fired, $"You no longer work at {book.Get( id )?.Name}." );
				}
				return refusal;
			}
			case DrnBusinessAction.Quit:
			{
				var wasOnDuty = book.OnDuty( id, account );
				var refusal = book.Quit( id, account, unix );
				if ( refusal == DrnBusinessRefusal.None && wasOnDuty ) DarkRPNext.Businesses.RaiseDuty( id, account, false );
				return refusal;
			}
			case DrnBusinessAction.SetRole:
			{
				var previous = book.OnDuty( id, player ) ? BusinessRoleJob( id, player ) : null;
				var refusal = book.SetRole( id, account, head, player, role, unix );
				if ( refusal == DrnBusinessRefusal.None && book.OnDuty( id, player ) )
					RefreshBusinessDutyRole( id, player, previous );
				return refusal;
			}
			case DrnBusinessAction.EditRole:
				return book.EditRole( id, account, head, role, a, b, c, unix );
			case DrnBusinessAction.Settings:
				return book.Settings( id, account, head, a, flag, policy, unix );
			case DrnBusinessAction.SetFee:
				return book.SetFee( id, account, head, book.Get( id ) is { } feeOf ? policy.Type( feeOf.Type ) : null, role, a, unix );
			case DrnBusinessAction.Duty:
				return SetBusinessDuty( caller, account, id, flag, unix );
			case DrnBusinessAction.Withdraw:
			case DrnBusinessAction.Deposit:
			{
				var withdraw = kind == DrnBusinessAction.Withdraw;
				var refusal = book.Check( id, account, head, withdraw ? DrnBusinessPermission.Withdraw : DrnBusinessPermission.None, out var record, out _ );
				if ( refusal != DrnBusinessRefusal.None ) return refusal;
				// City money moves only through the budget: nobody withdraws from or deposits into a city-owned account
				// (wages, the budget's funding and earned revenue are the only ways in and out).
				if ( record.CityOwned ) return DrnBusinessRefusal.CityOwned;
				if ( a is <= 0 or > DrnBusinessRules.MaxAmount ) return DrnBusinessRefusal.InvalidAmount;
				var entry = withdraw
					? BusinessPayouts.Withdraw( record, account, a, Guid.NewGuid(), unix )
					: BusinessPayouts.Deposit( record, account, a, Guid.NewGuid(), unix );
				refusal = Refusal( PostBusiness( entry ), withdraw ? DrnBusinessRefusal.NotEnoughFunds : DrnBusinessRefusal.NotEnoughMoney );
				if ( refusal == DrnBusinessRefusal.None )
				{
					book.Log( id, withdraw ? DrnBusinessLogKind.Withdraw : DrnBusinessLogKind.Deposit, withdraw ? -a : a, account, name, "", unix );
					PushBankBalances( caller );
				}
				return refusal;
			}
			case DrnBusinessAction.Register:
				return FoundBusiness( caller, account, name, id, text, unix );
			case DrnBusinessAction.Budget:
			{
				var lines = DrnBusinessWire.UnpackLines( text );
				if ( lines.Count != (text ?? "").Split( '\n', StringSplitOptions.RemoveEmptyEntries ).Length ) return DrnBusinessRefusal.OutOfBounds;
				return SetCityBudget( account, a, lines );
			}
			case DrnBusinessAction.Appoint:
				// Through the Mayor's office so the Mayor check lives in one place (Rp.CityOffice, then CityAppointments).
				if ( OnlineAccount( player ) is not { } appointee || !ProfileReady( appointee ) ) return DrnBusinessRefusal.NotOnline;
				return DarkRPNext.Api.Rp.CityOffice.Appoint( caller, id, appointee );
			case DrnBusinessAction.Dismiss:
				return DarkRPNext.Api.Rp.CityOffice.Dismiss( caller, id );
			default:
				return DrnBusinessRefusal.Unavailable;
		}
	}

	private DrnBusinessRefusal SetBusinessDuty( Connection caller, long account, string id, bool on, long unix )
	{
		var real = RealTime.NowDouble;
		var refusal = businessBook.Check( id, account, CityHead, DrnBusinessPermission.None, out var record, out var role );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( !on )
		{
			if ( !businessBook.OnDuty( id, account ) ) return DrnBusinessRefusal.NotOnDuty;
			EndBusinessDuty( id, account, real, unix );
			return DrnBusinessRefusal.None;
		}
		if ( businessBook.OnDuty( id, account ) ) return DrnBusinessRefusal.None;
		if ( !record.Open ) return DrnBusinessRefusal.Closed;
		if ( BusinessPawn( caller ) is not { } pawn ) return DrnBusinessRefusal.Unavailable;
		var extra = DarkRPNext.Businesses.DutyCheck( record.Type );
		if ( extra is null || !extra( caller, record.Id ) )
		{
			if ( !businessBook.TryGetSite( id, out var site ) ) return extra is null ? DrnBusinessRefusal.NoPremises : DrnBusinessRefusal.NotAtPremises;
			var radius = site.Radius > 0 ? site.Radius : businessConfig.Current.DutyRadius;
			if ( pawn.WorldPosition.Distance( new Vector3( (float)site.X, (float)site.Y, (float)site.Z ) ) > radius ) return DrnBusinessRefusal.NotAtPremises;
		}
		if ( !businessBook.SetDuty( id, account, true, real, unix ) ) return DrnBusinessRefusal.None;
		DarkRPNext.Businesses.RaiseDuty( id, account, true );
		Log.Info( $"[drn.business] {account} on duty at {id} as {role.Id}" );
		return DrnBusinessRefusal.None;
	}

	// Found a custom business in the building whose door the founder is aiming at and owns. The fee is paid first
	// (fixed receipt per founder and premises); a founding that fails after the fee was paid is retried with the
	// same receipt, which answers Repeated, so a fee is never charged twice for the same building.
	/// <summary>The owned property the founder is looking at (a door within reach): its group id and the point looked at.</summary>
	private DrnBusinessRefusal FoundingPremises( Connection caller, long account, out string premises, out Vector3 site )
	{
		premises = null;
		site = default;
		if ( BusinessPawn( caller ) is not { } pawn ) return DrnBusinessRefusal.Unavailable;
		var eye = pawn.EyeTransform;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 110 ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( !hit.Hit || !TryOwnedBusinessPremises( hit.GameObject, account, out premises ) )
			return DrnBusinessRefusal.NotPropertyOwner;
		site = hit.HitPosition;
		return DrnBusinessRefusal.None;
	}

	/// <summary>RequestBusinessFoundOptions: fee, founded and cap, the owned non-business premises in view, foundable types.</summary>
	private void SendFoundOptions( Connection caller, long account, Guid request )
	{
		var policy = businessConfig.Current;
		string premises = "", premisesName = "";
		if ( FoundingPremises( caller, account, out var group, out _ ) == DrnBusinessRefusal.None && businessBook.All.All( b => b.Premises != group ) )
		{
			premises = group;
			premisesName = BusinessPremisesName( group );
		}
		var types = policy.Types.Where( t => t.Foundable && t.Group != DrnBusinessGroup.Government )
			.Select( t => new DrnBusinessFoundType( t.Id, t.Name, t.Group ) );
		using ( Rpc.FilterInclude( caller ) )
			ReceiveBusinessFoundOptions( caller.Id, request, policy.RegistrationFee, businessBook.FoundedBy( account ), policy.MaxFoundedPerPlayer,
				premises, premisesName, DrnBusinessWire.Pack( types ) );
	}

	private DrnBusinessRefusal FoundBusiness( Connection caller, long account, string name, string typeId, string businessName, long unix )
	{
		var policy = businessConfig.Current;
		var type = policy.Type( typeId );
		var clean = DrnBusinessRules.CleanName( businessName );
		if ( clean is null ) return DrnBusinessRefusal.InvalidName;
		var found = FoundingPremises( caller, account, out var premises, out var site );
		if ( found != DrnBusinessRefusal.None ) return found;
		var refusal = businessBook.CanFound( account, clean, type, premises, policy );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( policy.RegistrationFee > 0 )
		{
			// No business id on the entry: a retry is then the same entry even if another business was founded meanwhile.
			var receipt = BusinessPayouts.Receipt( $"register/{account}/{premises}" );
			refusal = Refusal( PostBusiness( BusinessPayouts.Registration( "", account, policy.RegistrationFee, receipt, unix ) ),
				DrnBusinessRefusal.NotEnoughMoney );
			if ( refusal != DrnBusinessRefusal.None ) return refusal;
		}
		refusal = businessBook.Found( account, name, clean, type, premises, policy, unix, out var id );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		businessBook.SetSite( id, site.x, site.y, site.z, 0 );
		if ( policy.RegistrationFee > 0 ) businessBook.Log( id, DrnBusinessLogKind.Registration, 0, account, name, $"${policy.RegistrationFee} to the city", unix );
		PushBankBalances( caller );
		Log.Info( $"[drn.business] {account} founded {id} ({type.Id}) in {premises}" );
		return DrnBusinessRefusal.None;
	}

	// ------------------------------------------------------------------ admin

	[ConCmd( "rp_business_setowner", ConVarFlags.Server | ConVarFlags.Admin, Help = "Set a business owner: rp_business_setowner <business id> <SteamID64, or 0 for the city>." )]
	public static void SetBusinessOwnerCommand( Connection caller, string business = "", string owner = "" )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { } manager || !manager.EnsureBusinesses() ) return;
		if ( !long.TryParse( owner, out var account ) || account < 0 ) { Log.Warning( "Give a SteamID64 or 0." ); return; }
		var name = Connection.All.FirstOrDefault( c => c.SteamId.Value == account )?.DisplayName ?? "Owner";
		Log.Info( $"[drn.business] {business}: {DarkRPNext.Businesses.SetOwner( business, account, name )}" );
		if ( DarkRPNext.Businesses.Get( business ) is { Premises.Length: > 0 } record )
			Log.Warning( $"[drn.business] {business} belongs to whoever owns its building ({record.Premises}), so this is undone within a tick. Buy that door instead." );
	}

	[ConCmd( "rp_business_list", ConVarFlags.Server | ConVarFlags.Admin, Help = "List businesses, owners, staff on duty and balances." )]
	public static void ListBusinessesCommand( Connection caller )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { } manager || !manager.EnsureBusinesses() ) return;
		var ledger = manager.BusinessLedger;
		Log.Info( $"[drn.business] Treasury ${ledger?.Balance( BusinessAccounts.Treasury )?.ToString() ?? "unavailable"}, tax {manager.SalesTaxPercent}%" );
		foreach ( var b in manager.businessBook.All )
			Log.Info( $"  {b.Id} '{b.Name}' {b.Type} owner {(b.CityOwned ? "city" : b.Owner.ToString())} staff {b.Members.Length}"
				+ $" on duty {manager.businessBook.OnDutyIn( b.Id ).Count} balance ${ledger?.Balance( b.Account )?.ToString() ?? "?"}" );
	}
}
