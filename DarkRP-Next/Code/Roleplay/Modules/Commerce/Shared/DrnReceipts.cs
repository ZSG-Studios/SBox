using System;
using System.Collections.Generic;
using System.Globalization;

namespace DarkRPNext;

// U4-07 private receipts (Server APIs). One page of the caller's own purchases and payments, newest first, read from
// the profile and transfer journals. The host resolves every name; the client only formats. Wire: one line per row,
// tab-separated, names stripped of tabs and newlines.

/// <summary>What one receipt row records.</summary>
public enum DrnReceiptKind : byte
{
	/// <summary>A city shop purchase (rp_buy / Shop page): <see cref="DrnReceipt.Item"/> is the product.</summary>
	Purchase = 0,
	/// <summary>A store counter purchase (staffed or NPC): <see cref="DrnReceipt.Other"/> is the business.</summary>
	StorePurchase = 1,
	/// <summary>A paid service (treatment, repair, fare): <see cref="DrnReceipt.Other"/> is the business.</summary>
	Service = 2,
	/// <summary>A property purchase or rent debit.</summary>
	Property = 3,
	/// <summary>A bank payment to another player.</summary>
	PaymentSent = 4,
	/// <summary>A bank payment from another player.</summary>
	PaymentReceived = 5,
	/// <summary>Cash handed to another player.</summary>
	CashGiven = 6,
	/// <summary>Cash handed over by another player.</summary>
	CashReceived = 7,
	/// <summary>A payment to a business or the city (deposit, registration, fine, fee, donation).</summary>
	BusinessPayment = 8,
	/// <summary>Money from a business (wage, sales cut, withdrawal, refund).</summary>
	BusinessIncome = 9
}

/// <summary>How the host answered one receipts request.</summary>
public enum DrnReceiptsStatus : byte
{
	Ok = 0,
	/// <summary>Asked again within the request interval; try again in a second.</summary>
	Busy = 1,
	/// <summary>No ready profile, not a dedicated host, or the journal is being written; Retry later.</summary>
	Unavailable = 2
}

/// <summary>
/// One receipt. Amounts are signed changes to the caller's own cash and bank (negative = money left).
/// <paramref name="Item"/> is the product's display name (purchases only, else empty), <paramref name="ItemId"/> its
/// product id for icons; <paramref name="Other"/> the other party's display name (player, business or "City"), empty
/// when there is none. <paramref name="UnixSeconds"/> is 0 for rows written before the journal kept times.
/// </summary>
public readonly record struct DrnReceipt( int Sequence, DrnReceiptKind Kind, string Item, string ItemId, string Other,
	long CashDelta, long BankDelta, long UnixSeconds );

internal static class DrnReceipts
{
	/// <summary>Rows per page.</summary>
	internal const int PageSize = 20;
	/// <summary>Highest page index served (so at most 500 receipts are reachable).</summary>
	internal const int MaxPage = 24;
	/// <summary>Seconds between two requests from one player.</summary>
	internal const double RequestInterval = 1.0;
	private const int MaxName = 64, MaxText = 16384;

	internal static string Pack( IEnumerable<DrnReceipt> rows )
	{
		var text = new System.Text.StringBuilder();
		var count = 0;
		foreach ( var row in rows )
		{
			if ( count++ == PageSize ) break;
			if ( text.Length > 0 ) text.Append( '\n' );
			text.Append( row.Sequence.ToString( CultureInfo.InvariantCulture ) ).Append( '\t' )
				.Append( ((byte)row.Kind).ToString( CultureInfo.InvariantCulture ) ).Append( '\t' )
				.Append( Clean( row.Item ) ).Append( '\t' )
				.Append( Clean( row.ItemId ) ).Append( '\t' )
				.Append( Clean( row.Other ) ).Append( '\t' )
				.Append( row.CashDelta.ToString( CultureInfo.InvariantCulture ) ).Append( '\t' )
				.Append( row.BankDelta.ToString( CultureInfo.InvariantCulture ) ).Append( '\t' )
				.Append( row.UnixSeconds.ToString( CultureInfo.InvariantCulture ) );
		}
		return text.ToString();
	}

	internal static IReadOnlyList<DrnReceipt> Unpack( string text )
	{
		var rows = new List<DrnReceipt>();
		if ( string.IsNullOrEmpty( text ) || text.Length > MaxText ) return rows;
		foreach ( var line in text.Split( '\n' ) )
		{
			if ( rows.Count == PageSize ) break;
			var f = line.Split( '\t' );
			if ( f.Length != 8
				|| !int.TryParse( f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence ) || sequence < 0
				|| !byte.TryParse( f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var kind )
				|| !Enum.IsDefined( typeof( DrnReceiptKind ), kind )
				|| !long.TryParse( f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var cash )
				|| !long.TryParse( f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bank )
				|| !long.TryParse( f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var time ) || time < 0 ) continue;
			rows.Add( new DrnReceipt( sequence, (DrnReceiptKind)kind, Clean( f[2] ), Clean( f[3] ), Clean( f[4] ), cash, bank, time ) );
		}
		return rows;
	}

	internal static string Clean( string value )
	{
		if ( string.IsNullOrEmpty( value ) ) return "";
		var text = value.Replace( '\t', ' ' ).Replace( '\n', ' ' ).Replace( '\r', ' ' ).Trim();
		return text.Length <= MaxName ? text : text[..MaxName];
	}

	/// <summary>Clamp a requested page index to the served range.</summary>
	internal static int Page( int page ) => Math.Clamp( page, 0, MaxPage );
}
