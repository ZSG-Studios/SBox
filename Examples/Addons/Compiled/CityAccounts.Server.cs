using System;
using DarkRPNext;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>
/// Banking example: read business and treasury balances, and charge a player through the city journal.
/// Every charge goes through Business's journaled calls with the caller's own receipt, so a retry never pays twice.
/// Host only.
/// </summary>
internal static class CityAccounts
{
	/// <summary>"Corner Pizza: $1200 · Treasury: $50000", or null while the ledger is unavailable.</summary>
	internal static string Summary( string businessId ) =>
		Businesses.Balance( businessId ) is { } balance && Businesses.Treasury is { } treasury
			? $"{Businesses.Get( businessId )?.Name ?? businessId}: ${balance} · Treasury: ${treasury}"
			: null;

	/// <summary>"Cash $40 · Bank $1200" for a ready player, or null.</summary>
	internal static string PlayerSummary( Connection player ) =>
		Rp.Banking.TryGetBalances( player, out var cash, out var bank ) ? $"Cash ${cash} · Bank ${bank}" : null;

	/// <summary>
	/// A city charge (a parking ticket) from <paramref name="payer"/>'s bank to the treasury, logged against
	/// <paramref name="issuer"/> (SteamID64). Unavailable means retry later with the same receipt; anything else is final.
	/// </summary>
	internal static bool TryTicket( Connection payer, int amount, long issuer, Guid receipt, out string reason )
	{
		var refusal = Businesses.PayFine( payer, amount, issuer, receipt );
		reason = refusal == DrnBusinessRefusal.None ? null : DrnBusinessText.Reason( refusal );
		return refusal == DrnBusinessRefusal.None;
	}
}
