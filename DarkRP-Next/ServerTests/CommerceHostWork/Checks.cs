// Every call enters the game's own processing or reward code.
using System.Threading;

public sealed partial class GameManager
{
	internal static GameManager Current;
	private Scene Scene = new();
	private sealed class Session { public Connection Owner; }
	private readonly Dictionary<Guid, Session> sessions = new();
	private TestJournal disk;
	private Profiles profiles;
	private Profiles Accounts => profiles;
	private readonly Dictionary<Guid, Player> pawns = new();
	private int equipped;
	private string job = "citizen";

	private bool OwnsActiveScene() => true;
	private bool ProfileReady( Connection c ) => c is not null && sessions.ContainsKey( c.Id ) && profiles.Get( c.Id ) is not null;
	private Player LivePawn( Connection c ) => pawns.GetValueOrDefault( c.Id );
	private void ProfileUnavailable( Connection c ) => sessions.Remove( c.Id );
	private bool TryReadSessionJob( Connection c, out string id ) { id = job; return true; }
	private int EquippedUnits( Connection c, string product ) => product == "food.flour" ? equipped : 0;
	private void ReconcileEquipment( Connection c, Session s, bool force ) { }
	private bool HasLocalRecipient( Guid id ) => false;

	// Rewards: the services beside them.
	private BusinessBook businessBook = NewBook();
	internal BusinessBook LoadedBusinessBook => businessBook;
	private IBusinessLedger BusinessLedger => profiles;
	internal static long BusinessNow => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
	private long BusinessUnix => BusinessNow;
	private readonly CityBudgetConfig cityBudgetConfig = new();
	private CityBudgetRecord cityBudgetRecord = null;
	internal long CityHead => 0;
	private int balancesPushed;
	private void PushBankBalances( Connection c ) => balancesPushed++;
	private bool ReturnToCitizen( Connection c, string reason ) => true;

	// Settings' recipe list.
	private static List<DrnRecipe> recipes = new();
	static partial void ReadProcessingRecipes( ref IReadOnlyList<DrnRecipe> recipes ) => recipes = GameManager.recipes;


	private static int failures, count;
	private static void Check( bool ok, string what )
	{
		count++;
		if ( ok ) return;
		failures++;
		Console.WriteLine( "FAIL " + what );
	}
	partial void AdvanceProcessing();

	// What the owner is told.
	private readonly List<(DrnProcessStage Stage, DrnProcessRefusal Why, string Output, int Units)> updates = new();
	private readonly List<(DrnProcessRefusal Why, string Kind, string Recipes, string Running)> stations = new();
	private void ReceiveProcessUpdate( Guid to, Guid request, int stage, int code, string recipeId, string output, int quantity, float seconds ) =>
		updates.Add( ((DrnProcessStage)stage, (DrnProcessRefusal)code, output, quantity) );
	private void ReceiveProcessStation( Guid to, Guid request, Guid station, int code, string kind, string list, string running, float left ) =>
		stations.Add( ((DrnProcessRefusal)code, kind, list, running) );

	private static Guid R( int i ) => new( i, 0, 0, new byte[8] );
	private Connection player;
	private GameObject stove;
	private const long Account = 7;

	private static TestJournal Disk()
	{
		var disk = new TestJournal();
		disk.Data.Add( "drn_profiles/7/0.json", """{"Version":1,"Account":7,"Sequence":0,"Receipt":"00000000-0000-0000-0000-000000000000","Balance":500,"Credit":500}""" );
		var p = disk.Load( 7 );
		p = disk.TryCreditItem( p, "food.flour", 5, R( 1 ), R( 101 ) );
		disk.TryCreditItem( p, "food.water", 2, R( 2 ), R( 102 ) );
		return disk;
	}

	private static TestJournal Copy( TestJournal from )
	{
		var disk = new TestJournal();
		foreach ( var row in from.Data ) disk.Data.Add( row.Key, row.Value );
		return disk;
	}

	// A host start over the stored rows, with one ready player at a stove.
	private static GameManager World( TestJournal disk = null )
	{
		Connection.All.Clear();
		Log.Lines.Clear();
		var m = new GameManager { disk = disk ?? Disk() };
		m.profiles = new Profiles( m.disk );
		Current = m;
		m.stove = new GameObject();
		m.stove.Components.Station = new DrnProcessingStation { Kind = "stove" };
		m.Scene.Directory.All.Add( m.stove );
		m.Join();
		return m;
	}

	private void Join()
	{
		player = new Connection { SteamId = new( Account ) };
		Connection.All.Add( player );
		if ( !profiles.Open( Account, player.Id, 500 ) ) throw new Exception( "session did not open" );
		sessions[player.Id] = new Session { Owner = player };
		pawns[player.Id] = new Player { WorldPosition = new( 50, 0, 0 ) };
	}

	private void Leave()
	{
		profiles.Close( Account, player.Id );
		sessions.Remove( player.Id );
		Connection.All.Remove( player );
	}

	private Profile Held => profiles.Get( player.Id );
	private int Units( string id ) => Held.Inventory.GetValueOrDefault( id );
	private void Later() { Time.NowDouble += 2; RealTime.NowDouble += 2; }
	private void Start( string recipe, Guid? request = null ) { Later(); HandleProcessStart( player, request ?? Guid.NewGuid(), recipe, stove.Id ); }
	private DrnProcessRefusal Why => updates[^1].Why;
	private void Tick() { Later(); AdvanceProcessing(); }

	private static DrnRecipe Recipe( string id = "bread", float seconds = 30, string output = "food.bread", int quantity = 2, IReadOnlyList<string> jobs = null,
		string station = "stove" ) => new( id, station, new[] { new DrnRecipeItem( "food.flour", 3 ), new DrnRecipeItem( "food.water", 1 ) }, output, quantity, seconds, jobs );

	public static int RunChecks()
	{
		Processing();
		Rewards();
		StoreMoney();
		Console.WriteLine( failures == 0 ? $"CommerceHostWork passed {count} checks" : $"{failures} of {count} CommerceHostWork checks FAILED" );
		return failures == 0 ? 0 : 1;
	}

	private static void Processing()
	{
		recipes = new() { Recipe(), Recipe( "quick", 1 ), Recipe( "cooks", jobs: new[] { "cook" } ), Recipe( "zero", 0.5f ),
			Recipe( "bad.output", output: "Bread" ), Recipe( "none", quantity: 0 ), Recipe( "kiln", station: "kiln" ) };
		var m = World();
		bool Untouched() => m.Units( "food.flour" ) == 5 && m.Units( "food.water" ) == 2 && m.Held.Processes.Count == 0;

		foreach ( var id in new[] { "zero", "bad.output", "none", "missing" } )
		{
			m.Start( id );
			Check( m.Why == DrnProcessRefusal.UnknownRecipe && Untouched(), $"recipe '{id}' is refused" );
		}
		m.Start( "kiln" );
		Check( m.Why == DrnProcessRefusal.WrongStation && Untouched(), "wrong station kind" );
		m.pawns[m.player.Id].WorldPosition = new( 151, 0, 0 );
		m.Start( "bread" );
		Check( m.Why == DrnProcessRefusal.WrongStation && Untouched(), "too far to start" );
		m.pawns[m.player.Id].WorldPosition = new( 50, 0, 0 );
		m.Start( "cooks" );
		Check( m.Why == DrnProcessRefusal.WrongJob && Untouched(), "another job's recipe" );
		m.equipped = 3;
		m.Start( "bread" );
		Check( m.Why == DrnProcessRefusal.MissingInputs && Untouched(), "equipped units are not used up" );
		m.equipped = 0;
		RpConfig.Current.ProcessingOff = true;
		m.Start( "bread" );
		Check( m.Why == DrnProcessRefusal.Disabled && Untouched(), "module switched off" );
		RpConfig.Current.ProcessingOff = false;

		m.Later(); m.HandleProcessStation( m.player, Guid.NewGuid(), m.stove.Id );
		var listed = m.stations[^1];
		Check( listed.Why == DrnProcessRefusal.None && listed.Kind == "stove" && listed.Recipes.Contains( "\"bread\"" ) && listed.Recipes.Contains( "\"cooks\"" )
			&& !listed.Recipes.Contains( "\"kiln\"" ) && !listed.Recipes.Contains( "\"zero\"" ) && listed.Running == "", "station: offers its kind's valid recipes" );

		var request = Guid.NewGuid();
		m.Start( "bread", request );
		Check( m.updates[^1].Stage == DrnProcessStage.Started && m.Units( "food.flour" ) == 2 && m.Units( "food.water" ) == 1 && m.Held.Processes.Count == 1,
			"start: every input taken once" );
		var sequence = m.Held.Sequence;
		m.HandleProcessStart( m.player, request, "bread", m.stove.Id );
		Check( m.Why == DrnProcessRefusal.Busy && m.Held.Sequence == sequence, "start: an immediate retry is paced" );
		m.Start( "bread", request );
		Check( m.Why == DrnProcessRefusal.Busy && m.Held.Sequence == sequence, "start: one process per player" );
		m.Later(); m.HandleProcessStation( m.player, Guid.NewGuid(), m.stove.Id );
		Check( m.stations[^1].Running == "bread", "station: names the running process" );
		m.pawns[m.player.Id].WorldPosition = new( 240, 0, 0 );
		m.Tick();
		Check( m.Held.Processes.Count == 1, "advance: inside the leash it keeps running" );
		m.pawns[m.player.Id].WorldPosition = new( 260, 0, 0 );
		m.Tick();
		Check( m.updates[^1] is { Stage: DrnProcessStage.Refunded, Why: DrnProcessRefusal.Interrupted } && Untouched(), "advance: leaving refunds the inputs" );
		m.pawns[m.player.Id].WorldPosition = new( 50, 0, 0 );

		m.Start( "bread" );
		m.Later(); m.HandleProcessCancel( m.player, Guid.NewGuid() );
		Check( m.Why == DrnProcessRefusal.Cancelled && Untouched(), "cancel refunds" );
		m.Later(); m.HandleProcessCancel( m.player, Guid.NewGuid() );
		Check( m.Why == DrnProcessRefusal.NotRunning && Untouched(), "cancel with nothing running" );
		m.Start( "bread" );
		var pawn = m.pawns[m.player.Id];
		m.pawns.Remove( m.player.Id );
		m.Tick();
		Check( m.Why == DrnProcessRefusal.Interrupted && Untouched(), "death refunds" );
		m.pawns[m.player.Id] = pawn;
		m.Start( "bread" );
		m.stove.Destroyed = true;
		m.Tick();
		Check( m.Why == DrnProcessRefusal.Interrupted && Untouched(), "a removed station refunds" );
		m.stove.Destroyed = false;

		m.Start( "quick" );
		m.Tick();
		Check( m.Units( "food.bread" ) == 0 || m.Units( "food.bread" ) == 2, "advance: never a partial output" );
		System.Threading.Thread.Sleep( 2100 );
		m.Tick();
		Check( m.updates[^1] is { Stage: DrnProcessStage.Finished, Output: "food.bread", Units: 2 } && m.Units( "food.bread" ) == 2
			&& m.Units( "food.flour" ) == 2 && m.Held.Processes.Count == 0, "advance: the output is given when due" );
		sequence = m.Held.Sequence;
		m.Tick();
		Check( m.Held.Sequence == sequence && m.Units( "food.bread" ) == 2, "advance: and only once" );
		m = World();
		m.Start( "bread" );
		m.Tick();
		Check( m.Held.Processes.Count == 1 && m.Units( "food.bread" ) == 0, "advance: nothing before the time is up" );

		// Disconnect, then rejoin on the same host.
		m.Leave();
		m.Tick();
		m.Join();
		m.Tick();
		Check( m.Why == DrnProcessRefusal.Recovered && m.Units( "food.flour" ) == 5 && m.Held.Processes.Count == 0, "rejoin refunds an open process" );

		// Server restart: a fresh host over the same rows.
		m = World();
		m.Start( "bread" );
		var rows = Copy( m.disk );
		m = World( rows );
		Check( m.Held.Processes.Count == 1 && m.Units( "food.flour" ) == 2, "restart: the open process is on disk" );
		m.Tick();
		Check( m.Why == DrnProcessRefusal.Recovered && m.Units( "food.flour" ) == 5 && m.Units( "food.water" ) == 2 && m.Held.Processes.Count == 0, "restart refunds it" );
		var cold = Copy( m.disk ).Load( Account );
		Check( cold.Inventory["food.flour"] == 5 && cold.Processes.Count == 0, "restart: the refund replays" );

		// The start row committed but was not acknowledged.
		m = World();
		m.disk.WriteOverride = ( path, json ) => { m.disk.Data.Add( path, json ); throw new IOException( "lost acknowledgement" ); };
		m.Start( "bread" );
		m.disk.WriteOverride = null;
		Check( !m.sessions.ContainsKey( m.player.Id ), "lost acknowledgement: the session is closed for recovery" );
		m = World( Copy( m.disk ) );
		m.Tick();
		Check( m.Units( "food.flour" ) == 5 && m.Held.Processes.Count == 0, "lost acknowledgement: inputs come back" );
	}

	private int Bank => Held.Balance;
	private long Treasury => BusinessLedger.Balance( BusinessAccounts.Treasury ) ?? -1;
	private void Fund( int amount ) => BusinessLedger.Post( new BusinessEntry( Guid.NewGuid(), BusinessEntryKind.Opening,
		new[] { new BusinessLeg( BusinessLegKind.Outside, 0, -amount ), new BusinessLeg( BusinessLegKind.Business, BusinessAccounts.Treasury, amount ) }, "", 0, BusinessNow ) );
	private DrnRewardResult Pay( int amount, Guid receipt, bool city ) => ActivitiesPay( player, Account, amount, receipt, city );

	private static void Rewards()
	{
		var m = World();
		var receipt = Guid.NewGuid();
		Check( m.Pay( 100, receipt, true ) != DrnRewardResult.Paid && m.Bank == 500, "city reward: an empty treasury pays nothing" );
		m.Fund( 5000 );
		var cap = m.RewardsCap;
		Check( cap == 2000, $"city reward: the configured daily cap ({cap})" );
		receipt = Guid.NewGuid();
		Check( m.Pay( 100, receipt, true ) == DrnRewardResult.Paid && m.Bank == 600 && m.Treasury == 4900 && m.balancesPushed == 1,
			"city reward: treasury to the player's bank" );
		m.Pay( 100, receipt, true );
		Check( m.Bank == 600 && m.Treasury == 4900, "city reward: the same receipt never pays twice" );
		Check( m.Pay( 1900, Guid.NewGuid(), true ) == DrnRewardResult.Paid && m.Bank == 2500, "city reward: up to the cap" );
		Check( m.Pay( 1, Guid.NewGuid(), true ) == DrnRewardResult.OverCap && m.Bank == 2500, "city reward: over the cap waits" );
		m = World( Copy( m.disk ) );
		Check( m.Pay( 1, Guid.NewGuid(), true ) == DrnRewardResult.OverCap && m.Bank == 2500, "city reward: the cap is rebuilt after a restart" );
		receipt = Guid.NewGuid();
		Check( m.Pay( 50, receipt, false ) == DrnRewardResult.Paid && m.Bank == 2550 && m.Treasury == 3000, "server reward: from outside, not capped" );
		Check( m.Pay( 50, receipt, false ) == DrnRewardResult.Paid && m.Bank == 2550, "server reward: a retry pays nothing more" );
		Check( m.Pay( 0, Guid.NewGuid(), false ) == DrnRewardResult.Unavailable && m.Pay( 5, Guid.Empty, false ) == DrnRewardResult.Unavailable
			&& ActivitiesPay( m.player, 8, 5, Guid.NewGuid(), false ) == DrnRewardResult.Unavailable && m.Bank == 2550, "reward: no amount, receipt or account match, nothing paid" );
		var gone = m.player;
		m.Leave();
		Check( ActivitiesPay( gone, Account, 5, Guid.NewGuid(), false ) == DrnRewardResult.Unavailable, "reward: not ready, wait" );

		foreach ( var city in new[] { true, false } )
		{
			var name = city ? "city" : "server";
			m = World();
			m.Fund( 5000 );
			receipt = Guid.NewGuid();
			m.disk.WriteOverride = ( path, json ) => { m.disk.Data.Add( path, json ); throw new IOException( "lost acknowledgement" ); };
			DrnRewardResult first;
			try { first = m.Pay( 100, receipt, city ); }
			catch ( Exception ) { first = DrnRewardResult.Unavailable; }
			m.disk.WriteOverride = null;
			Check( first == DrnRewardResult.Unavailable, $"{name} reward: an unacknowledged write answers Unavailable ({first})" );
			// The server restarts; Activities retries the same receipt for the rejoined player.
			m = World( Copy( m.disk ) );
			var second = m.Pay( 100, receipt, city );
			Check( second == DrnRewardResult.Paid && m.Bank == 600, $"{name} reward: the retry answers Paid and it was paid once (bank {m.Bank}, {second})" );
		}
	}

	// ---------------------------------------------------------------- store money: Stores' calls through Business's adapter

	private readonly BusinessConfig businessConfig = new();
	internal BusinessPolicy BusinessSettings => businessConfig.Current;
	private IBankLedger BankLedger => profiles;
	partial void BusinessesLoaded();
	internal DrnBusinessRefusal BusinessJoinOpen( Connection c, string id ) => DrnBusinessRefusal.Unavailable;
	internal IEnumerable<DrnBusinessServiceRow> BusinessServiceRows( BusinessRecord b ) => [];
	private static void RaiseDuty( string id, long account, bool on ) { }

	private static BusinessBook NewBook()
	{
		var files = new Dictionary<string, string>();
		var book = new BusinessBook( new BusinessStore(
			root => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => k[(root.Length + 1)..].Split( '/' )[0] ).Distinct().ToArray(),
			folder => files.Keys.Where( k => k.StartsWith( folder + "/" ) ).Select( k => k[(folder.Length + 1)..] ).ToArray(),
			path => files[path], ( path, bytes ) => files.Add( path, System.Text.Encoding.UTF8.GetString( bytes ) ) ), () => RealTime.NowDouble );
		book.Load();
		return book;
	}

	private static void StoreMoney()
	{
		var m = World();
		var buyer = m.player;
		var owner = new Connection { SteamId = new( 9 ) };
		Connection.All.Add( owner );
		if ( !m.profiles.Open( 9, owner.Id, 500 ) ) throw new Exception( "owner session" );
		m.sessions[owner.Id] = new Session { Owner = owner };
		m.BusinessesLoaded();
		var stores = StoreBusiness.Current;
		var staff = StoreBusinessStaff.Current;
		var direct = StoreBusinessStaff.DirectSale;
		var id = stores.Register( "downtown.general_1", DrnStoreKind.General, "Corner Store", "", default );
		Check( id == "downtown.general_1" && !stores.Owned( id ), "store business: registered for the site, city owned" );
		long Account( string b ) => m.BusinessLedger.Balance( m.businessBook.Get( b ).Account ) ?? -1;
		long OwnerBank() => m.profiles.Get( owner.Id ).Balance;

		var receipt = Guid.NewGuid();
		Check( stores.CreditMarkup( id, 25, receipt ) && m.Treasury == 25, "NPC markup of a city store goes to the treasury" );
		stores.CreditMarkup( id, 25, receipt );
		Check( m.Treasury == 25, "markup: once per receipt" );
		Check( m.businessBook.SetOwner( id, 9, "Owner", m.BusinessSettings, BusinessNow ) == DrnBusinessRefusal.None && stores.Owned( id ), "store bought" );
		Check( stores.CreditMarkup( id, 25, Guid.NewGuid() ) && Account( id ) == 25 && m.Treasury == 25, "markup of an owned store goes to the business" );

		Check( !staff.CanSell( id, owner ), "staff: off duty cannot sell" );
		m.businessBook.SetDuty( id, 9, true, RealTime.NowDouble, BusinessNow );
		Check( staff.CanSell( id, owner ) && staff.CanStock( id, owner ) && staff.CanPrice( id, owner ) && !staff.CanSell( id, buyer ) && !staff.CanStock( id, buyer ),
			"staff: the on-duty owner sells, stocks and prices; a customer does not" );
		Check( stores.Staffing( id ) == DrnStoreMode.Staffed, "staffing: the store is staffed" );

		var tax = m.SalesTaxPercent;
		receipt = Guid.NewGuid();
		var before = (Business: Account( id ), City: m.Treasury);
		Check( staff.CreditSaleOnce( id, owner, 200, receipt ) == StoreCreditResult.Credited, "staffed sale credited" );
		var toCity = m.Treasury - before.City;
		var toShop = Account( id ) - before.Business;
		Check( toCity == 200 * tax / 100 && toCity + toShop == 200, $"staffed sale: {tax}% tax to the city, the rest to the business ({toCity}+{toShop})" );
		staff.CreditSaleOnce( id, owner, 200, receipt );
		Check( Account( id ) == before.Business + toShop && m.Treasury == before.City + toCity, "staffed sale: once per receipt" );

		var funds = Account( id );
		receipt = Guid.NewGuid();
		Check( staff.PayWholesale( id, owner, 100, receipt ) && Account( id ) == funds - 100, "wholesale paid from the business account" );
		staff.PayWholesale( id, owner, 100, receipt );
		Check( Account( id ) == funds - 100, "wholesale: once per receipt" );
		Check( !staff.PayWholesale( id, owner, 100000, Guid.NewGuid() ) && Account( id ) == funds - 100, "wholesale: not without funds" );

		var bank = m.Bank;
		receipt = Guid.NewGuid();
		funds = Account( id );
		Check( direct.NpcSale( id, buyer, 100, 125, receipt ) == DrnStoreRefusal.None && m.Bank == bank - 125 && Account( id ) > funds, "NPC car sale debits the buyer" );
		direct.NpcSale( id, buyer, 100, 125, receipt );
		Check( m.Bank == bank - 125, "NPC car sale: once per receipt" );
		var earned = OwnerBank();
		Check( direct.StaffSale( id, owner, buyer, 100, Guid.NewGuid() ) == DrnStoreRefusal.None && m.Bank == bank - 225 && OwnerBank() == earned, "staff car sale debits the buyer" );
		Check( direct.NpcSale( id, buyer, 100000, 125000, Guid.NewGuid() ) == DrnStoreRefusal.Funds && m.Bank == bank - 225, "sale: not without the money" );
	}
}
