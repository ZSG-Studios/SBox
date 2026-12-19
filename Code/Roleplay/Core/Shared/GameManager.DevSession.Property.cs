using DarkRPNext;
using System;

// Editor dev session: property purchase and release (see GameManager.DevSession.cs). One test property in memory,
// no aiming needed: "Dev test apartment", $1,000, released at a 50% refund. Never compiled with SERVER, inert
// unless DrnDevSession.Active, and the host's handlers are untouched.
public sealed partial class GameManager
{
#if !SERVER
	private const int DevPropertyPrice = 1000;
	private const string DevPropertyTitle = "Dev test apartment";
	private bool devPropertyOwned;
	private Guid devPropertyQuote, devReleaseQuote;
	private double devPropertyQuotedAt, devReleaseQuotedAt;

	partial void DevPropertyQuoteRequest( Guid token ) => DevPropertyQuote( Rpc.Caller, token );
	partial void DevPropertyPurchaseRequest( Guid code ) => DevPropertyPurchase( Rpc.Caller, code );
	partial void DevPropertyReleaseRequest( Guid token ) => DevPropertyRelease( Rpc.Caller, token );
	partial void DevPropertyReleaseConfirm( Guid code ) => DevPropertyReleaseResult( Rpc.Caller, code );

	private void DevPropertyQuote( Connection caller, Guid token )
	{
		if ( DevSessionFor( caller ) is not { } dev || token == Guid.Empty || !DevPaced( dev ) ) return;
		devPropertyQuote = Guid.Empty;
		var reason = devPropertyOwned ? PropertyMarketReason.Owned
			: dev.Wallet < DevPropertyPrice ? PropertyMarketReason.Funds : PropertyMarketReason.None;
		if ( reason == PropertyMarketReason.None )
		{
			devPropertyQuote = Guid.NewGuid();
			devPropertyQuotedAt = RealTime.NowDouble;
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceivePropertyQuote( Connection.Local.Id, token, devPropertyQuote, DevPropertyPrice, DevPropertyTitle, (int)reason );
	}

	private void DevPropertyPurchase( Connection caller, Guid code )
	{
		if ( DevSessionFor( caller ) is not { } dev || code == Guid.Empty || !DevPaced( dev ) ) return;
		var current = code == devPropertyQuote && RealTime.NowDouble - devPropertyQuotedAt is >= 0 and < 30;
		devPropertyQuote = Guid.Empty;
		var reason = !current || devPropertyOwned ? PropertyMarketReason.Stale
			: dev.Wallet < DevPropertyPrice ? PropertyMarketReason.Funds : PropertyMarketReason.None;
		if ( reason == PropertyMarketReason.None )
		{
			dev.Wallet -= DevPropertyPrice;
			devPropertyOwned = true;
			DevPushJob( dev, Player.FindLocalPlayer() );
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceivePropertyPurchase( Connection.Local.Id, code, reason == PropertyMarketReason.None, (int)reason );
	}

	private void DevPropertyRelease( Connection caller, Guid token )
	{
		if ( DevSessionFor( caller ) is not { } dev || token == Guid.Empty || !DevPaced( dev ) ) return;
		devReleaseQuote = devPropertyOwned ? Guid.NewGuid() : Guid.Empty;
		devReleaseQuotedAt = RealTime.NowDouble;
		var reason = devPropertyOwned ? PropertyMarketReason.None : PropertyMarketReason.NotOwner;
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceivePropertyRelease( Connection.Local.Id, token, devReleaseQuote, devPropertyOwned ? DevPropertyPrice / 2 : 0,
				DevPropertyTitle, (int)reason );
	}

	private void DevPropertyReleaseResult( Connection caller, Guid code )
	{
		if ( DevSessionFor( caller ) is not { } dev || code == Guid.Empty || !DevPaced( dev ) ) return;
		var current = code == devReleaseQuote && RealTime.NowDouble - devReleaseQuotedAt is >= 0 and < 30;
		devReleaseQuote = Guid.Empty;
		var reason = !current ? PropertyMarketReason.Stale : !devPropertyOwned ? PropertyMarketReason.NotOwner : PropertyMarketReason.None;
		var refund = 0;
		if ( reason == PropertyMarketReason.None )
		{
			devPropertyOwned = false;
			refund = DevPropertyPrice / 2;
			dev.Wallet += refund;
			DevPushJob( dev, Player.FindLocalPlayer() );
		}
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceivePropertyReleaseResult( Connection.Local.Id, code, reason == PropertyMarketReason.None, refund, (int)reason );
	}
#endif
}
