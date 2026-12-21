using DarkRPNext;

// U4-07 private receipts on the host (Server APIs). The account is the caller's own ready profile, never a
// client-supplied id; the reply goes only to the caller. One request per second per player; a page is cut from the
// newest (page + 1) * PageSize receipt rows of one validating journal read.
public sealed partial class GameManager
{
	private readonly Dictionary<Guid, double> receiptsNextRequest = new();

	private void MyReceiptsOnHost( Connection caller, int page, Guid request )
	{
		if ( request == Guid.Empty || caller is null ) return;
		page = DrnReceipts.Page( page );
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller ) )
		{
			SendMyReceipts( caller, request, DrnReceiptsStatus.Unavailable, page, false, "" );
			return;
		}
		var now = RealTime.NowDouble;
		if ( receiptsNextRequest.TryGetValue( caller.Id, out var next ) && now < next )
		{
			SendMyReceipts( caller, request, DrnReceiptsStatus.Busy, page, false, "" );
			return;
		}
		if ( receiptsNextRequest.Count > 256 )
			foreach ( var stale in receiptsNextRequest.Where( x => x.Value <= now ).Select( x => x.Key ).ToArray() ) receiptsNextRequest.Remove( stale );
		receiptsNextRequest[caller.Id] = now + DrnReceipts.RequestInterval;

		var wanted = (page + 1) * DrnReceipts.PageSize;
		var rows = profiles.RecentReceipts( caller.Id, wanted + 1 );
		if ( rows is null )
		{
			SendMyReceipts( caller, request, DrnReceiptsStatus.Unavailable, page, false, "" );
			return;
		}
		var names = new Dictionary<long, string>();
		var receipts = rows.Skip( page * DrnReceipts.PageSize ).Take( DrnReceipts.PageSize )
			.Select( row => ReceiptFor( row, names ) ).Where( x => x is not null ).Select( x => x.Value ).ToArray();
		SendMyReceipts( caller, request, DrnReceiptsStatus.Ok, page, page < DrnReceipts.MaxPage && rows.Count > wanted, DrnReceipts.Pack( receipts ) );
	}

	private void SendMyReceipts( Connection caller, Guid request, DrnReceiptsStatus status, int page, bool more, string rows )
	{
		using ( Rpc.FilterInclude( caller ) ) ReceiveMyReceipts( caller.Id, request, (byte)status, page, more, rows ?? "" );
	}

	private DrnReceipt? ReceiptFor( ProfileJournal.ReceiptActivity row, Dictionary<long, string> names )
	{
		var cash = (long)row.CashDelta;
		var bank = (long)row.BankDelta;
		switch ( row.Version )
		{
			case 0:
				var other = ReceiptPlayerName( row.Counterparty, names );
				var kind = row.Kind == 1
					? (cash < 0 ? DrnReceiptKind.CashGiven : DrnReceiptKind.CashReceived)
					: (bank < 0 ? DrnReceiptKind.PaymentSent : DrnReceiptKind.PaymentReceived);
				return new DrnReceipt( row.Sequence, kind, "", "", other, cash, bank, row.UnixSeconds );
			case 2 or 6:
				return new DrnReceipt( row.Sequence, DrnReceiptKind.Purchase, ReceiptProductName( row.ProductId ),
					DrnReceipts.Clean( row.ProductId ), "City shop", cash, bank, row.UnixSeconds );
			case 3:
				return new DrnReceipt( row.Sequence, DrnReceiptKind.Property, "", "", "City", cash, bank, row.UnixSeconds );
			case 7:
				var net = cash + bank;
				if ( net == 0 ) return null;
				// Business entry kinds (BusinessLedger.Server.cs): 1 Sale, 2 Service, 3 NpcSale; 7 Deposit, 8 Registration,
				// 11 Fine, 13 Fee, 15 Donation are payments out; any credit is income (wage, cut, withdrawal, refund).
				DrnReceiptKind? business = net > 0 ? DrnReceiptKind.BusinessIncome : row.Kind switch
				{
					1 or 3 => DrnReceiptKind.StorePurchase,
					2 => DrnReceiptKind.Service,
					7 or 8 or 11 or 13 or 15 => DrnReceiptKind.BusinessPayment,
					_ => null
				};
				if ( business is null ) return null;
				return new DrnReceipt( row.Sequence, business.Value, "", "", ReceiptBusinessName( row.Business ), cash, bank, row.UnixSeconds );
			default:
				return null;
		}
	}

	// An online player's character name (or Steam name); an offline one is shown without a name.
	private string ReceiptPlayerName( long account, Dictionary<long, string> names )
	{
		if ( account <= 0 ) return "";
		if ( names.TryGetValue( account, out var known ) ) return known;
		var online = Connection.All.FirstOrDefault( c => c.SteamId.Value == account );
		var name = online is null ? "Offline player" : characterNames.Get( online.Id ) is { Length: > 0 } character ? character : online.DisplayName;
		names[account] = DrnReceipts.Clean( name );
		return names[account];
	}

	private string ReceiptProductName( string id )
	{
		if ( string.IsNullOrEmpty( id ) ) return "";
		if ( ShopStartup.Get( Scene ) is { } shop && shop.TryGet( id, out var product, out _ ) && product.DisplayName is { Length: > 0 } listed )
			return DrnReceipts.Clean( listed );
		var compiled = CompiledProducts.Entries.FirstOrDefault( p => p.Id == id );
		return DrnReceipts.Clean( compiled.DisplayName is { Length: > 0 } name ? name : id );
	}

	private string ReceiptBusinessName( string id )
	{
		if ( string.IsNullOrEmpty( id ) ) return "City";
		return DrnReceipts.Clean( businessBook?.Get( id )?.Name is { Length: > 0 } name ? name : "A business" );
	}
}
