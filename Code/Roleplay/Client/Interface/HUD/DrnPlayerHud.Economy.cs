using System;
using Sandbox;

namespace DarkRPNext.Client;

public sealed partial class DrnPlayerHud
{
#if !SERVER
	static partial void ReadEconomy( ref Economy pay )
	{
		var current = GameManager.LocalHudEconomy;
		// The wallet alone is the bank balance on a server with cash: never show it as cash before the host has said which.
		var (cash, bank) = MoneyWaiting ? default : DrnMoneySnapshot.Read( current.Wallet ).Hud;
		if ( cash is null && bank is null && (current.Gross is null || current.IntervalSeconds is not > 0) ) return;

		var french = Game.Language?.SelectedCode?.StartsWith( "fr", StringComparison.OrdinalIgnoreCase ) == true;
		pay = new Economy( cash, current.Gross, current.IntervalSeconds, french, GameManager.LocalJobRevision, bank );
	}
#endif

#if !SERVER
	private bool askedPayClock;

	// The public job comes with the player itself, so the name stands before the private title arrives.
	private static string PublicTitle( Connection local ) =>
		PlayerData.For( local )?.PublicJobLabel is { Length: > 0 } title ? title : null;

	private const double MoneyWaitSeconds = 8;
	private static readonly WeakReference moneyWaitFor = new( null );
	private static double moneyWaitUntil;
#endif

	// The host has not told this session's first amounts yet. Its join state also ends when there are none to show; one
	// that never comes is not waited for longer than MoneyWaitSeconds.
	private static bool MoneyWaiting
	{
		get
		{
#if !SERVER
			if ( GameManager.Current is not { } manager || GameManager.JoinStateReady || GameManager.LocalBankBalances.Cash is not null ) return false;
			if ( !ReferenceEquals( moneyWaitFor.Target, manager ) )
			{
				moneyWaitFor.Target = manager;
				moneyWaitUntil = RealTime.NowDouble + MoneyWaitSeconds;
			}
			return RealTime.NowDouble < moneyWaitUntil;
#else
			return false;
#endif
		}
	}

	private static bool MoneyHidden()
	{
#if !SERVER
		return DrnHudChoices.Current is not { } choices || (choices.Display & DrnHudChoices.Option.HideWallet) != 0;
#else
		return true;
#endif
	}

	// How far the wait for the next salary has run, 0 to 1, on the host's pay clock: the job cards' ring reads the same.
	private float PayProgress( Economy pay )
	{
#if !SERVER
		if ( pay.Seconds is not > 0 ) return 0;
		if ( GameManager.TryGetPayClock( out var left, out var interval ) )
		{
			askedPayClock = false;
			return Math.Clamp( 1 - left / interval, 0, 1 );
		}
		// A clock the host pushed before this card was mounted is asked for again, once.
		if ( !askedPayClock )
		{
			askedPayClock = true;
			GameManager.RequestPayClock();
		}
#endif
		return 0;
	}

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
			ApplyOptions( ref pay );
			if ( pay == default ) return default;

			// A private update can retire a quote after BuildHash without changing jobs.
			// Revalidate each visible row independently. A fresh value must arrive via ReadLocal.
			var current = GameManager.LocalHudEconomy;
			var money = DrnMoneySnapshot.Read( current.Wallet ).Hud;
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
