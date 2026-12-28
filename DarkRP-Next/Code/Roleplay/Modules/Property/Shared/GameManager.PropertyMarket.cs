using System;

/// <summary>Why a property quote, purchase or release did not go ahead. <c>None</c> means it did.</summary>
public enum PropertyMarketReason
{
	None,
	/// <summary>The aimed door is not a property for sale (unbound, city-owned or a world title).</summary>
	NotForSale,
	/// <summary>Someone already owns it.</summary>
	Owned,
	/// <summary>The door has no price.</summary>
	NoPrice,
	/// <summary>Not enough money. Nothing moved.</summary>
	Funds,
	/// <summary>Titles or accounts are unreadable, or purchases are paused after a failed checkpoint check.</summary>
	Unavailable,
	/// <summary>Property, Characters or Economy is turned off, or the server allows no properties.</summary>
	Disabled,
	/// <summary>The code was already used, expired (30 s), or the door, price, title or profile changed.</summary>
	Stale,
	/// <summary>Money moved but the server could not finish; it settles automatically (refund or credit) once.</summary>
	Pending,
	/// <summary>Release only: the caller is not the owner.</summary>
	NotOwner,
	/// <summary>Purchase only: the caller already owns the most properties allowed.</summary>
	Limit,
	/// <summary>Release only: someone rents a room in the building.</summary>
	Tenanted,
}

// Property purchase and release for the M-menu Property page and door prompts. The player aims at the door.
// Host: Core/Server/GameManager.PropertyMarket.Server.cs. Design: Docs/Architecture.md, "Property purchase and release".
public sealed partial class GameManager
{
#if !SERVER
	private Guid propertyQuoteRequest;
	private Guid propertyPurchaseCode;
	private Guid propertyReleaseRequest;
	private Guid propertyReleaseCode;

	/// <summary>Token, quote code (empty unless <c>reason</c> is <c>None</c>), price, property title, reason.</summary>
	internal static event Action<Guid, Guid, int, string, PropertyMarketReason> PropertyQuoteReply;
	/// <summary>Quote code, completed, reason. Completed means the caller now owns the title and paid once.</summary>
	internal static event Action<Guid, bool, PropertyMarketReason> PropertyPurchaseResult;
	/// <summary>Token, release code (empty unless <c>reason</c> is <c>None</c>), refund, property title, reason.</summary>
	internal static event Action<Guid, Guid, int, string, PropertyMarketReason> PropertyReleaseReply;
	/// <summary>Release code, completed, refund credited, reason. Completed with <c>Pending</c> means the title
	/// was released and the refund is credited automatically later.</summary>
	internal static event Action<Guid, bool, int, PropertyMarketReason> PropertyReleaseResult;
#endif

	/// <summary>Price the aimed vacant door. Answers <c>PropertyQuoteReply</c>. A quote holds nothing.</summary>
	internal static void RequestPropertyQuote( Guid token )
	{
#if !SERVER
		if ( Current is not { } manager || token == Guid.Empty || token == manager.propertyQuoteRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.propertyQuoteRequest = token;
		manager.FetchPropertyQuote( token );
#endif
	}

	/// <summary>Buy with a quote code, still aiming at the same door. Answers <c>PropertyPurchaseResult</c>.</summary>
	internal static void ConfirmPropertyPurchase( Guid code )
	{
#if !SERVER
		if ( Current is not { } manager || code == Guid.Empty || code == manager.propertyPurchaseCode
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.propertyPurchaseCode = code;
		manager.SubmitPropertyPurchase( code );
#endif
	}

	/// <summary>Quote the refund for releasing the aimed door the caller owns. Answers <c>PropertyReleaseReply</c>.</summary>
	internal static void RequestPropertyRelease( Guid token )
	{
#if !SERVER
		if ( Current is not { } manager || token == Guid.Empty || token == manager.propertyReleaseRequest
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.propertyReleaseRequest = token;
		manager.FetchPropertyRelease( token );
#endif
	}

	/// <summary>Release with a release code, still aiming at the same door. Answers <c>PropertyReleaseResult</c>.</summary>
	internal static void ConfirmPropertyRelease( Guid code )
	{
#if !SERVER
		if ( Current is not { } manager || code == Guid.Empty || code == manager.propertyReleaseCode
			|| Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.propertyReleaseCode = code;
		manager.SubmitPropertyRelease( code );
#endif
	}

	[Rpc.Host]
	private void FetchPropertyQuote( Guid token )
	{
#if SERVER
		SendPropertyQuote( Rpc.Caller, token );
#else
		DevPropertyQuoteRequest( token );
#endif
	}

	[Rpc.Host]
	private void SubmitPropertyPurchase( Guid code )
	{
#if SERVER
		CompletePropertyPurchase( Rpc.Caller, code );
#else
		DevPropertyPurchaseRequest( code );
#endif
	}

	[Rpc.Host]
	private void FetchPropertyRelease( Guid token )
	{
#if SERVER
		SendPropertyRelease( Rpc.Caller, token );
#else
		DevPropertyReleaseRequest( token );
#endif
	}

	[Rpc.Host]
	private void SubmitPropertyRelease( Guid code )
	{
#if SERVER
		CompletePropertyRelease( Rpc.Caller, code );
#else
		DevPropertyReleaseConfirm( code );
#endif
	}

	private static bool ValidMarketReason( int reason ) => reason is >= 0 and <= (int)PropertyMarketReason.Limit;
	private static string MarketTitle( string title ) => title is { Length: <= 96 } ? title : "";

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePropertyQuote( Guid recipient, Guid token, Guid code, int price, string title, int reason )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || token == Guid.Empty || token != propertyQuoteRequest || !ValidMarketReason( reason ) ) return;
		propertyQuoteRequest = Guid.Empty;
		PropertyQuoteReply?.Invoke( token, code, Math.Max( 0, price ), MarketTitle( title ), (PropertyMarketReason)reason );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePropertyPurchase( Guid recipient, Guid code, bool completed, int reason )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || code == Guid.Empty || code != propertyPurchaseCode || !ValidMarketReason( reason ) ) return;
		propertyPurchaseCode = Guid.Empty;
		PropertyPurchaseResult?.Invoke( code, completed, (PropertyMarketReason)reason );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePropertyRelease( Guid recipient, Guid token, Guid code, int refund, string title, int reason )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || token == Guid.Empty || token != propertyReleaseRequest || !ValidMarketReason( reason ) ) return;
		propertyReleaseRequest = Guid.Empty;
		PropertyReleaseReply?.Invoke( token, code, Math.Max( 0, refund ), MarketTitle( title ), (PropertyMarketReason)reason );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePropertyReleaseResult( Guid recipient, Guid code, bool completed, int refund, int reason )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || code == Guid.Empty || code != propertyReleaseCode || !ValidMarketReason( reason ) ) return;
		propertyReleaseCode = Guid.Empty;
		PropertyReleaseResult?.Invoke( code, completed, Math.Max( 0, refund ), (PropertyMarketReason)reason );
#endif
	}

#if !SERVER
	partial void DevPropertyQuoteRequest( Guid token );
	partial void DevPropertyPurchaseRequest( Guid code );
	partial void DevPropertyReleaseRequest( Guid token );
	partial void DevPropertyReleaseConfirm( Guid code );
#endif
}
