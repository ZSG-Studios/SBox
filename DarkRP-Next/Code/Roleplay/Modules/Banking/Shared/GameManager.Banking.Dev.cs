using DarkRPNext;

// Editor dev session for banking (see DrnDevSession). Bank is the dev profile's wallet; cash is a number held here.
// Money moves only between in-memory numbers. Never compiled with SERVER and inert unless DrnDevSession.Active.
// rp_dev_atm places a test ATM in front of the editor player; rp_dev_cashdrop drops test cash there.
public sealed partial class GameManager
{
#if !SERVER
	private const int DevAtmDistance = 128;
	private const int DevDepositFee = 0, DevWithdrawFee = 2, DevMaxPerTransaction = 5000, DevDailyLimit = 10000;
	private long devCash = 350, devBankNotice, devSpentToday;
	private readonly List<DrnBankActivityRow> devBankActivity = new()
	{
		new( DrnBankActivityKind.Salary, 0, 150, 0, DateTimeOffset.UtcNow.AddMinutes( -12 ).ToUnixTimeSeconds() ),
		new( DrnBankActivityKind.Purchase, -40, 0, 0, DateTimeOffset.UtcNow.AddMinutes( -30 ).ToUnixTimeSeconds() ),
		new( DrnBankActivityKind.PaymentReceived, 0, 75, DevPaymentRecipient, DateTimeOffset.UtcNow.AddHours( -2 ).ToUnixTimeSeconds() ),
		new( DrnBankActivityKind.Opening, 0, 2500, 0, 0 ),
	};

	private void DevBankPush( DevProfile dev )
	{
		var local = Connection.Local;
		if ( local is null ) return;
		using ( Rpc.FilterInclude( local ) )
			ReceiveBankBalances( local.Id, local.SteamId.Value, ++devBankNotice, devCash, dev.Wallet );
		DevPushJob( dev, Player.FindLocalPlayer() );
	}

	private void DevBankResult( DevProfile dev, Guid request, DrnBankAction action, DrnBankRefusal refusal )
	{
		var local = Connection.Local;
		if ( local is not null && request != Guid.Empty )
			using ( Rpc.FilterInclude( local ) )
				ReceiveBankResult( local.Id, request, (byte)action, (byte)refusal, devCash, dev.Wallet );
		DevBankPush( dev );
	}

	private DrnBankRefusal DevBankActor( Connection caller, Guid atm, out DevProfile dev )
	{
		dev = DevSessionFor( caller );
		if ( dev is null ) return DrnBankRefusal.Unavailable;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || pawn.Health <= 0 ) return DrnBankRefusal.NotAlive;
		if ( atm == Guid.Empty ) return DrnBankRefusal.None;
		return DrnAtm.Find( Scene, atm ) is { } found && (found.WorldPosition - pawn.WorldPosition).Length <= DevAtmDistance
			? DrnBankRefusal.None : DrnBankRefusal.TooFar;
	}

	private void DevBankLog( DrnBankActivityKind kind, long cash, long bank, long counterparty = 0 )
	{
		devBankActivity.Insert( 0, new( kind, cash, bank, counterparty, DateTimeOffset.UtcNow.ToUnixTimeSeconds() ) );
		if ( devBankActivity.Count > 20 ) devBankActivity.RemoveAt( devBankActivity.Count - 1 );
	}

	partial void DevAtmOpen( Connection caller, Guid atm )
	{
		var refusal = DevBankActor( caller, atm, out var dev );
		if ( dev is null ) return;
		if ( refusal != DrnBankRefusal.None )
		{
			DevBankResult( dev, atm, DrnBankAction.Open, refusal );
			DevReply( dev, DrnBanking.Reason( refusal ) );
			return;
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveAtmOpened( Connection.Local.Id, atm, DrnAtm.Find( Scene, atm )?.Label ?? "", devCash, dev.Wallet,
				DevDepositFee, DevWithdrawFee, 0, DevMaxPerTransaction, DevDailyLimit, devSpentToday, DevAtmDistance );
		DevBankPush( dev );
	}

	partial void DevAtmMove( Connection caller, Guid atm, int amount, Guid request, bool deposit )
	{
		var refusal = DevBankActor( caller, atm, out var dev );
		if ( dev is null || request == Guid.Empty ) return;
		var fee = DrnBanking.Fee( amount, deposit ? DevDepositFee : DevWithdrawFee );
		if ( refusal == DrnBankRefusal.None )
			refusal = amount <= 0 ? DrnBankRefusal.InvalidAmount
				: amount > DevMaxPerTransaction ? DrnBankRefusal.OverTransactionLimit
				: deposit ? (amount > devCash ? DrnBankRefusal.NotEnoughCash : DrnBankRefusal.None)
				: devSpentToday + amount > DevDailyLimit ? DrnBankRefusal.OverDailyLimit
				: amount + fee > dev.Wallet ? DrnBankRefusal.NotEnoughBank : DrnBankRefusal.None;
		if ( refusal == DrnBankRefusal.None )
		{
			if ( deposit )
			{
				devCash -= amount;
				dev.Wallet += amount - fee;
				DevBankLog( DrnBankActivityKind.Deposit, -amount, amount - fee );
			}
			else
			{
				devCash += amount;
				dev.Wallet -= amount + fee;
				devSpentToday += amount;
				DevBankLog( DrnBankActivityKind.Withdraw, amount, -(amount + fee) );
			}
		}
		DevBankResult( dev, request, deposit ? DrnBankAction.Deposit : DrnBankAction.Withdraw, refusal );
	}

	partial void DevAtmHistory( Connection caller, Guid atm, Guid request )
	{
		var refusal = DevBankActor( caller, atm, out var dev );
		if ( dev is null || request == Guid.Empty ) return;
		if ( refusal != DrnBankRefusal.None )
		{
			DevBankResult( dev, request, DrnBankAction.Activity, refusal );
			return;
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveBankActivity( Connection.Local.Id, request, DrnBanking.Pack( devBankActivity ) );
	}

	partial void DevAtmPayment( Connection caller, Guid atm, string recipient, string amount, Guid request )
	{
		var refusal = DevBankActor( caller, atm, out var dev );
		if ( dev is null || request == Guid.Empty ) return;
		if ( refusal != DrnBankRefusal.None )
		{
			DevBankResult( dev, request, DrnBankAction.Transfer, refusal );
			using ( Rpc.FilterInclude( Connection.Local ) )
				ReceivePaymentRefusal( Connection.Local.Id, request, DrnBanking.Reason( refusal ) );
			return;
		}
		// The dev payment review answers with its stand-in recipient; confirming moves bank money (dev.Wallet).
		DevPaymentQuoteFor( caller, recipient, amount, request );
	}

	partial void DevGiveCash( Connection caller, string amount, Guid request, long recipient )
	{
		var refusal = DevBankActor( caller, Guid.Empty, out var dev );
		if ( dev is null ) return;
		// The editor session has no other player: a gift to 0 (aimed) or the stand-in recipient lands on the stand-in;
		// any other SteamID gives NoRecipient, so the UI can show that state.
		var valid = !string.IsNullOrEmpty( amount ) && amount.Length <= 10 && amount[0] != '0'
			&& amount.All( c => c is >= '0' and <= '9' ) && int.TryParse( amount, out var value ) && value > 0;
		value = valid ? int.Parse( amount ) : 0;
		if ( refusal == DrnBankRefusal.None )
			refusal = !valid ? DrnBankRefusal.InvalidAmount
				: recipient != 0 && recipient != DevPaymentRecipient ? DrnBankRefusal.NoRecipient
				: value > devCash ? DrnBankRefusal.NotEnoughCash : DrnBankRefusal.None;
		if ( refusal == DrnBankRefusal.None )
		{
			devCash -= value;
			DevBankLog( DrnBankActivityKind.CashGiven, -value, 0, DevPaymentRecipient );
			DevReply( dev, $"You gave {DrnBanking.Money( value )} cash to the test player {DevPaymentRecipient}." );
		}
		else DevReply( dev, DrnBanking.Reason( refusal ) );
		DevBankResult( dev, request, DrnBankAction.GiveCash, refusal );
	}

	// The editor session has the city and one stand-in business, "dev"; any other target answers NoRecipient.
	partial void DevDonate( Connection caller, string target, string amount, DrnDonateFrom from, Guid request )
	{
		if ( DrnBanking.DonateToPlayer( target ) && from != DrnDonateFrom.Bank )
		{
			DevGiveCash( caller, amount, request, 0 );
			return;
		}
		var refusal = DevBankActor( caller, Guid.Empty, out var dev );
		if ( dev is null ) return;
		var fromCash = from == DrnDonateFrom.Cash || (from == DrnDonateFrom.CashFirst && int.TryParse( amount, out var wanted ) && wanted <= devCash);
		var city = string.IsNullOrWhiteSpace( target ) || string.Equals( target, "city", StringComparison.OrdinalIgnoreCase );
		var valid = !string.IsNullOrEmpty( amount ) && amount.Length <= 10 && amount[0] != '0'
			&& amount.All( c => c is >= '0' and <= '9' ) && int.TryParse( amount, out _ );
		var value = valid ? int.Parse( amount ) : 0;
		if ( refusal == DrnBankRefusal.None )
			refusal = !valid || value <= 0 ? DrnBankRefusal.InvalidAmount
				: DrnBanking.DonateToPlayer( target ) || (!city && !string.Equals( target, "dev", StringComparison.OrdinalIgnoreCase )) ? DrnBankRefusal.NoRecipient
				: value > DevMaxPerTransaction ? DrnBankRefusal.OverTransactionLimit
				: fromCash ? (value > devCash ? DrnBankRefusal.NotEnoughCash : DrnBankRefusal.None)
				: value > dev.Wallet ? DrnBankRefusal.NotEnoughBank : DrnBankRefusal.None;
		if ( refusal == DrnBankRefusal.None )
		{
			if ( fromCash ) devCash -= value; else dev.Wallet -= value;
			DevBankLog( DrnBankActivityKind.BusinessPayment, fromCash ? -value : 0, fromCash ? 0 : -value );
			DevReply( dev, $"You donated {DrnBanking.Money( value )} to {(city ? "the city" : "the test business")}." );
		}
		else DevReply( dev, DrnBanking.Reason( refusal ) );
		DevBankResult( dev, request, DrnBankAction.Donate, refusal );
	}

	partial void DevPickup( Connection caller, Guid id )
	{
		var refusal = DevBankActor( caller, Guid.Empty, out var dev );
		if ( dev is null ) return;
		var drop = DrnCashDrop.Find( Scene, id );
		var pawn = Player.FindLocalPlayer();
		if ( refusal == DrnBankRefusal.None && (drop is null || !pawn.IsValid()
			|| (drop.WorldPosition - pawn.WorldPosition).Length > DevAtmDistance || !drop.Claim.TryClaim()) )
			refusal = DrnBankRefusal.PickupGone;
		if ( refusal == DrnBankRefusal.None )
		{
			devCash += drop.Claim.Amount;
			DevBankLog( DrnBankActivityKind.CashPickedUp, drop.Claim.Amount, 0 );
			DevReply( dev, $"You picked up {DrnBanking.Money( drop.Claim.Amount )}." );
			drop.GameObject.Destroy();
		}
		DevBankResult( dev, id, DrnBankAction.Pickup, refusal );
	}

	/// <summary>Editor dev session: mount a test ATM on the wall the local player is looking at.</summary>
	[ConCmd( "rp_dev_atm", Help = "Editor dev session only: aim at a nearby wall to mount a test ATM." )]
	public static void DevPlaceAtm()
	{
		if ( Current is not { } manager || manager.DevSessionFor( Connection.Local ) is not { } dev ) return;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) return;
		var eye = pawn.EyeTransform;
		var wall = manager.Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * 160f )
			.IgnoreDynamic().IgnoreKeyframed().WithoutTags( "player", "trigger" ).Run();
		if ( !wall.Hit || wall.StartedSolid || Math.Abs( wall.Normal.z ) > 0.01f )
		{
			Log.Info( "[drn.bank] Aim at a nearby vertical wall." );
			return;
		}
		var go = manager.Scene.CreateObject( false );
		go.Name = "drn_atm (dev)";
		go.Flags |= GameObjectFlags.NotSaved;
		go.WorldRotation = Rotation.LookAt( wall.Normal.WithZ( 0 ).Normal );
		go.WorldPosition = wall.EndPosition.WithZ( pawn.WorldPosition.z ) + go.WorldRotation.Forward * 0.04f;
		var model = Model.Load( DrnAtm.DefaultModel );
		go.Components.Create<ModelRenderer>().Model = model;
		go.Components.Create<ModelCollider>().Model = model;
		go.Components.Create<DrnAtm>().Label = "Dev ATM";
		go.Enabled = true;
		go.NetworkSpawn();
		manager.DevBankPush( dev );
		Log.Info( $"[drn.bank] dev ATM placed: {go.Id:N}" );
	}

	/// <summary>Editor dev session: drop test cash (from the dev cash, default all) 48 units in front of the local player.</summary>
	[ConCmd( "rp_dev_cashdrop", Help = "Editor dev session only: drop test cash in front of you, as a death would." )]
	public static void DevDropCash( int amount = 0 )
	{
		if ( Current is not { } manager || manager.DevSessionFor( Connection.Local ) is not { } dev ) return;
		var pawn = Player.FindLocalPlayer();
		var share = amount > 0 ? (int)Math.Min( amount, manager.devCash ) : (int)manager.devCash;
		if ( !pawn.IsValid() || share <= 0 ) return;
		var forward = pawn.EyeTransform.Forward.WithZ( 0 ).Normal;
		var drop = DrnCashDrop.Create( manager.Scene, pawn.WorldPosition + forward * 48f, share, 0 );
		if ( drop is null ) return;
		manager.devCash -= share;
		manager.DevBankLog( DrnBankActivityKind.CashDropped, -share, 0 );
		drop.Publish();
		manager.DevBankPush( dev );
	}

	private readonly List<GameObject> devSiteAtms = new();

	/// <summary>Editor dev session: place ATMs at the surveyed downtown sites exactly as the server's ReconcileAtms does.</summary>
	[ConCmd( "rp_dev_atm_sites", Help = "Editor dev session only: place the surveyed downtown street ATMs (thieves.rpdowntown3t)." )]
	public static void DevPlaceAtmSites()
	{
		if ( Current is not { } manager || manager.DevSessionFor( Connection.Local ) is not { } dev ) return;
		foreach ( var old in manager.devSiteAtms ) if ( old.IsValid() ) old.Destroy();
		manager.devSiteAtms.Clear();
		var model = Model.Load( DrnAtm.DefaultModel );
		foreach ( var site in DrnAtmSurvey.Downtown )
		{
			var go = manager.Scene.CreateObject( false );
			go.Name = "drn_atm (dev site)";
			go.Flags |= GameObjectFlags.NotSaved;
			DrnAtm.Mount( go, site.Position, site.Yaw );
			go.Components.Create<ModelRenderer>().Model = model;
			go.Components.Create<ModelCollider>().Model = model;
			go.Components.Create<DrnAtm>().Label = site.Label;
			go.Enabled = true;
			go.NetworkSpawn();
			manager.devSiteAtms.Add( go );
		}
		manager.DevBankPush( dev );
		Log.Info( $"[drn.bank] dev: {manager.devSiteAtms.Count} street ATMs placed at the {DrnAtmSurvey.MapId} survey sites; rp_dev_atm_goto 1-{DrnAtmSurvey.Downtown.Length} to visit one." );
	}

	/// <summary>Editor dev session: stand 80 units in front of surveyed ATM site n (1-based), facing it.</summary>
	[ConCmd( "rp_dev_atm_goto", Help = "Editor dev session only: stand in front of surveyed ATM site n (1-5), facing it." )]
	public static void DevGotoAtmSite( int site = 1 )
	{
		if ( Current is not { } manager || manager.DevSessionFor( Connection.Local ) is null ) return;
		if ( site < 1 || site > DrnAtmSurvey.Downtown.Length )
		{
			Log.Info( $"[drn.bank] dev: site is 1-{DrnAtmSurvey.Downtown.Length}." );
			return;
		}
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) return;
		var target = DrnAtmSurvey.Downtown[site - 1];
		// Mount can shift an anchor sideways to clear a doorway or a narrow pier.
		var mounted = manager.devSiteAtms.ElementAtOrDefault( site - 1 );
		var position = mounted.IsValid() && !mounted.IsDestroyed && mounted.Scene == manager.Scene
			? mounted.WorldPosition : target.Position;
		var outward = Rotation.FromYaw( target.Yaw ).Forward;
		pawn.WorldPosition = position + outward * 80f;
		if ( pawn.Controller.IsValid() ) pawn.Controller.EyeAngles = new Angles( 10, target.Yaw + 180f, 0 );
		Log.Info( $"[drn.bank] dev: at ATM site {site} ({target.Label}), {position}, yaw {target.Yaw}." );
	}
#endif
}
