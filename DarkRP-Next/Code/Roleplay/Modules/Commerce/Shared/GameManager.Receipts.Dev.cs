using DarkRPNext;

// Editor dev session for U4-07 receipts (see DrnDevSession). Answers through the same reply RPC and codec as the
// host, from a fixed sample of every receipt kind. Never compiled with SERVER and inert unless DrnDevSession.Active.
// rp_dev_receipts empty|busy|unavailable|full switches the next answers, to see each page state.
public sealed partial class GameManager
{
#if !SERVER
	private static string devReceiptsMode = "full";
	private double devReceiptsNext;

	[ConCmd( "rp_dev_receipts", Help = "Editor dev session: receipts answer full (default), empty, busy or unavailable." )]
	public static void DevReceiptsMode( string mode = "full" )
	{
		if ( !DrnDevSession.Active ) return;
		devReceiptsMode = mode is "empty" or "busy" or "unavailable" ? mode : "full";
		Log.Info( $"[drn.dev] receipts: {devReceiptsMode}" );
	}

	private static DrnReceipt[] DevReceiptSample()
	{
		var now = DateTimeOffset.UtcNow;
		long Ago( double minutes ) => now.AddMinutes( -minutes ).ToUnixTimeSeconds();
		var rows = new List<DrnReceipt>
		{
			new( 40, DrnReceiptKind.Purchase, "Apple", "goods.apple", "City shop", -5, 0, Ago( 3 ) ),
			new( 39, DrnReceiptKind.StorePurchase, "", "", "Dev Corner Shop", -12, -20, Ago( 9 ) ),
			new( 38, DrnReceiptKind.PaymentSent, "", "", "Alex Mercer", 0, -150, Ago( 25 ) ),
			new( 37, DrnReceiptKind.PaymentReceived, "", "", "Offline player", 0, 75, Ago( 70 ) ),
			new( 36, DrnReceiptKind.CashGiven, "", "", "Jordan Pike", -40, 0, Ago( 95 ) ),
			new( 35, DrnReceiptKind.CashReceived, "", "", "Jordan Pike", 20, 0, Ago( 130 ) ),
			new( 34, DrnReceiptKind.Service, "", "", "City Hospital", 0, -60, Ago( 200 ) ),
			new( 33, DrnReceiptKind.BusinessPayment, "", "", "City", 0, -250, Ago( 320 ) ),
			new( 32, DrnReceiptKind.BusinessIncome, "", "", "Dev Corner Shop", 0, 180, Ago( 400 ) ),
			new( 31, DrnReceiptKind.Property, "", "", "City", 0, -1200, Ago( 900 ) ),
			new( 30, DrnReceiptKind.Purchase, "Notebook", "goods.notebook", "City shop", 0, -25, 0 ),
		};
		// A second page, so paging and the end of the list can be seen.
		for ( var i = 0; i < 14; i++ )
			rows.Add( new( 29 - i, DrnReceiptKind.Purchase, "Bread", "goods.bread", "City shop", -4, 0, Ago( 1000 + i * 60 ) ) );
		return rows.ToArray();
	}

	partial void DevMyReceipts( Connection caller, int page, Guid request )
	{
		if ( DevSessionFor( caller ) is null || request == Guid.Empty ) return;
		page = DrnReceipts.Page( page );
		var now = RealTime.NowDouble;
		var status = devReceiptsMode switch
		{
			"busy" => DrnReceiptsStatus.Busy,
			"unavailable" => DrnReceiptsStatus.Unavailable,
			_ => now < devReceiptsNext ? DrnReceiptsStatus.Busy : DrnReceiptsStatus.Ok
		};
		if ( status == DrnReceiptsStatus.Ok ) devReceiptsNext = now + 0.25;
		var all = devReceiptsMode == "empty" ? Array.Empty<DrnReceipt>() : DevReceiptSample();
		var rows = status == DrnReceiptsStatus.Ok ? all.Skip( page * DrnReceipts.PageSize ).Take( DrnReceipts.PageSize ) : Enumerable.Empty<DrnReceipt>();
		var more = status == DrnReceiptsStatus.Ok && all.Length > (page + 1) * DrnReceipts.PageSize;
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveMyReceipts( Connection.Local.Id, request, (byte)status, page, more, DrnReceipts.Pack( rows ) );
	}
#endif
}
