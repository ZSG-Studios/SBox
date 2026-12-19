#if !SERVER
using System;

namespace DarkRPNext.Api;

public static partial class VehicleActions
{
	/// <summary>Ask privately about guest pass duration and remaining grant budget.
	/// This grants no access and reserves no pass.</summary>
	public static void RequestGaragePassTerms( bool french ) =>
		GameManager.ReadGaragePassTerms( french );

	/// <summary>Request the next expiring timed pass issued by this session.
	/// The owner reply omits guest identities and borrower return references.</summary>
	public static void RequestNextIssuedPass( bool french ) =>
		GameManager.ReadNextIssuedPass( french );

	/// <summary>Request the next expiring timed pass borrowed by this session.
	/// The private read never returns a vehicle or changes its access.</summary>
	public static void RequestNextBorrowedPass( bool french ) =>
		GameManager.ReadNextBorrowedPass( french );

	/// <summary>Format a pasted return reference locally. Only surrounding whitespace
	/// and hex letter case may vary. This does not verify a pass or send a request.</summary>
	public static bool TryNormalizeBorrowedReference( string input, out string reference )
	{
		reference = null;
		if ( input is not { Length: >= 32 and <= 64 } ) return false;
		var text = input.Trim();
		if ( text.Length != 32 || !Guid.TryParseExact( text, "N", out var key ) || key == Guid.Empty ) return false;
		reference = key.ToString( "N" );
		return true;
	}

	/// <summary>Check one borrowed pass privately without returning it.
	/// True validates only the exact lowercase N reference. The host checks the current borrower.</summary>
	public static bool TryRequestBorrowedPass( string reference, bool french )
	{
		if ( !ValidGarageId( reference ) ) return false;
		GameManager.ReadBorrowedPass( reference, french );
		return true;
	}

	/// <summary>Check issued pass status using the owner's exact vehicle root ID.
	/// True only validates lowercase nonzero N format. The host verifies ownership.</summary>
	public static bool TryRequestIssuedPass( string vehicleId, bool french )
	{
		if ( !ValidGarageId( vehicleId ) ) return false;
		GameManager.ReadIssuedPass( vehicleId, french );
		return true;
	}

	/// <summary>Request up to three borrowed passes. Remaining time for timed passes and return
	/// references appear only in the private host reply. True indicates a valid page number.</summary>
	public static bool TryRequestBorrowedPage( int page, bool french )
	{
		if ( !ValidPage( page ) ) return false;
		GameManager.ReadBorrowedVehicles( page, french );
		return true;
	}

	/// <summary>Request up to three passes issued by this session, without guest identities.
	/// The host reports remaining time for timed passes. True only indicates a valid page.</summary>
	public static bool TryRequestIssuedPage( int page, bool french )
	{
		if ( !ValidPage( page ) ) return false;
		GameManager.ReadSharedVehicles( page, french );
		return true;
	}

	/// <summary>Request a private page of up to three active vehicle IDs with live issued
	/// passes, including occupied vehicles. True validates the page only.</summary>
	public static bool TryRequestActivePassIds( int page, bool french )
	{
		if ( !ValidPage( page ) ) return false;
		GameManager.ReadActivePassIds( page, french );
		return true;
	}

	/// <summary>Request up to three owned parked vehicle IDs with current guest passes
	/// in a private reply. True validates only the page. No pass or vehicle is changed.</summary>
	public static bool TryRequestParkedPassIds( int page, bool french )
	{
		if ( !ValidPage( page ) ) return false;
		GameManager.ReadParkedPassIds( page, french );
		return true;
	}

	/// <summary>Request the same private issued-pass directory under its original name.</summary>
	public static bool TryRequestSharedPage( int page, bool french ) => TryRequestIssuedPage( page, french );
}
#endif
