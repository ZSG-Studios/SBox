using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Donation card (Status P-23): <c>GameManager.RequestDonate( target, amount, from, request )</c>, answered by
/// <c>BankResultReply</c> with action Donate and this request. <see cref="Target"/> is "city" or a business id. Used by
/// the Payments page's Donate view and the store counter screen. A gift to a player is Payments' Give cash instead.
/// </summary>
public partial class DrnDonateCard
{
	/// <summary>"city" or a business id, as Banking's donate takes it.</summary>
	[Parameter] public string Target
	{
		get => target;
		set
		{
			if ( target == value ) return;
			target = value;
			// A reply or click can run after a parameter change but before the next Tick.
			ResetCard();
		}
	}
	/// <summary>Shown in the title and the result: "the city", a business name.</summary>
	[Parameter] public string TargetName { get; set; }
	/// <summary>Optional: shows a Close button.</summary>
	[Parameter] public Action Closed { get; set; }

	private const double ReplySeconds = 6;
	private static readonly int[] Presets = { 10, 50, 100, 500 };

	private string amount = "";
	private DrnDonateFrom from = DrnDonateFrom.CashFirst;
	private Guid pending;
	private double pendingSince;
	private int pendingAmount;
	private string target;
	private string pendingName;
	private CityOverlay.Audience audience;
	private long account;
	private bool Bound => audience is { IsBound: true } && audience.Local.SteamId.Value == account;
#if !SERVER
	private bool subscribed;
#endif

	private static readonly IReadOnlyList<DrnTabs.Tab> PresetTabs =
		Presets.Select( p => new DrnTabs.Tab( p.ToString( System.Globalization.CultureInfo.InvariantCulture ), DrnFormat.Money( p ) ) ).ToList();

	private static readonly IReadOnlyList<DrnTabs.Tab> SourceTabs = new List<DrnTabs.Tab>
	{
		new( nameof( DrnDonateFrom.CashFirst ), "Cash first", "payments" ),
		new( nameof( DrnDonateFrom.Cash ), "Cash", "money" ),
		new( nameof( DrnDonateFrom.Bank ), "Bank", "account_balance" ),
	};

#if !SERVER
	private static (long? Cash, long? Bank) Balances => GameManager.LocalBankBalances;
	private static bool BalanceKnown => (Balances.Bank ?? GameManager.LocalHudEconomy.Wallet) != null;
#else
	private static (long? Cash, long? Bank) Balances => default;
	private static bool BalanceKnown => false;
#endif

	private static bool CashOn => Balances.Cash != null;

	private int? Amount => DrnBusinessRules.ParseAmount( amount );

	private bool Waiting => pending != Guid.Empty;

	private bool CanDonate => Bound && !IsDeleting && !Waiting && BalanceKnown && Amount is not null &&
		!string.IsNullOrWhiteSpace( Target ) && !DrnBanking.DonateToPlayer( Target );

	private string ButtonText => Waiting ? "Donating…"
		: Amount is { } value ? $"Donate {DrnFormat.Money( value )}" : "Donate";

	private string SourceHint => Balances switch
	{
		{ Cash: { } cash, Bank: { } bank } => from switch
		{
			DrnDonateFrom.Cash => $"From your cash: {DrnFormat.Money( cash )}",
			DrnDonateFrom.Bank => $"From your bank: {DrnFormat.Money( bank )}",
			_ => $"Cash first ({DrnFormat.Money( cash )}), else your bank ({DrnFormat.Money( bank )})",
		},
		_ => BalanceKnown ? "From your wallet" : "Waiting for your balance",
	};

	private void ChooseSource( string id )
	{
		if ( Enum.TryParse<DrnDonateFrom>( id, out var next ) ) from = next;
	}

	private void Donate()
	{
		if ( !CanDonate ) return;
		Subscribe();
		pending = Guid.NewGuid();
		pendingSince = RealTime.NowDouble;
		pendingAmount = Amount.Value;
		pendingName = TargetName;
#if !SERVER
		GameManager.RequestDonate( Target, pendingAmount.ToString( System.Globalization.CultureInfo.InvariantCulture ), CashOn ? from : DrnDonateFrom.CashFirst, pending );
#endif
	}

	private void ReceiveResult( Guid request, DrnBankAction action, DrnBankRefusal refusal, long cash, long bank )
	{
		if ( !Bound || IsDeleting || action != DrnBankAction.Donate || request != pending || request == Guid.Empty ) return;
		pending = Guid.Empty;
		var good = refusal == DrnBankRefusal.None;
		DrnNotify.Show( good ? DrnNotifyKind.Money : DrnNotifyKind.Warning,
			good ? $"Thank you. You gave {DrnFormat.Money( pendingAmount )} to {pendingName}." : DrnBanking.Reason( refusal ), key: "donate" );
		if ( good && Amount == pendingAmount ) amount = "";
	}

	private void ResetCard()
	{
		amount = "";
		from = DrnDonateFrom.CashFirst;
		pendingName = null;
		pending = Guid.Empty;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !Bound )
		{
			ResetCard();
			audience = null;
			if ( Connection.Local is not { } local || !CityOverlay.HasSession( GameManager.Current, local.Id ) ) return;
			audience = new( GameManager.Current, local, local.Id );
			account = local.SteamId.Value;
		}
		if ( Waiting && RealTime.NowDouble - pendingSince >= ReplySeconds )
		{
			pending = Guid.Empty;
			// No reply does not imply refusal. A fresh request ID could charge a second gift.
			if ( Amount == pendingAmount ) amount = "";
			DrnNotify.Show( DrnNotifyKind.Error, "No answer from the bank. Check your balance before trying again.", key: "donate" );
		}
	}

	protected override int BuildHash() =>
		HashCode.Combine( Target, TargetName, amount, from, pending, Balances, HashCode.Combine( Bound, Closed != null, BalanceKnown ) );

	public override void OnDeleted()
	{
		Unsubscribe();
		audience = null;
		ResetCard();
		base.OnDeleted();
	}

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.BankResultReply += ReceiveResult;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.BankResultReply -= ReceiveResult;
#endif
	}
}
