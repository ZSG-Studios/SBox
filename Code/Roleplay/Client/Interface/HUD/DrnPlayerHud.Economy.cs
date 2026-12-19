using System;
using Sandbox;

namespace DarkRPNext.Client;

public sealed partial class DrnPlayerHud
{
#if !SERVER
	static partial void ReadEconomy( ref Economy pay )
	{
		var current = GameManager.LocalHudEconomy;
		var (cash, bank) = LocalMoney( current.Wallet );
		if ( cash is null && bank is null && (current.Gross is null || current.IntervalSeconds is not > 0) ) return;

		var french = Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
		pay = new Economy( cash, current.Gross, current.IntervalSeconds, french, GameManager.LocalJobRevision, bank );
	}

	// Cash and bank. With banking on (Banking's LocalBankBalances non-null) the HUD economy wallet is the bank
	// balance, so cash comes from Banking; with one balance (Modules.Bank off) the wallet shows alone, as before.
	private static (long? Cash, long? Bank) LocalMoney( long? wallet )
	{
		var balances = GameManager.LocalBankBalances;
		return balances.Bank is null ? (wallet, null) : (balances.Cash, balances.Bank);
	}
#endif

	// A job or owner can change between BuildHash and the Razor tree update.
	private Economy CurrentPay( Readout data )
	{
#if !SERVER
		if ( data.Pay.Revision != null && ReferenceEquals( data.Pay.Revision, GameManager.LocalJobRevision ) &&
			ReferenceEquals( data.Manager, GameManager.Current ) && Eligible( out var pawn, out var local ) &&
			ReferenceEquals( data.Pawn, pawn ) && ReferenceEquals( data.Recipient, local ) &&
			data.RecipientId == local.Id && data.Account == local.SteamId.Value )
		{
			// A setting may have changed since BuildHash. Only remove values here.
			var pay = data.Pay;
			var compact = data.Compact;
			ApplyOptions( ref pay, ref compact );
			if ( pay == default ) return default;

			// A private update can retire a quote after BuildHash without changing jobs.
			// Revalidate each visible row independently. A fresh value must arrive via ReadLocal.
			var current = GameManager.LocalHudEconomy;
			var money = LocalMoney( current.Wallet );
			if ( pay.Wallet != money.Cash ) pay = pay with { Wallet = null };
			if ( pay.Bank != money.Bank ) pay = pay with { Bank = null };
			if ( pay.Gross != current.Gross || pay.Seconds != current.IntervalSeconds )
				pay = pay with { Gross = null, Seconds = null };
			return pay.Empty ? default : pay;
		}
#endif
		return default;
	}
}
