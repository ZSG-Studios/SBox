using DarkRPNext;

// Banking's client API (Modules/Banking/Shared/GameManager.Banking.cs, f88b3b6 and 5474406) for pages that read it:
// Payments, Shop and the ATM screen. DrnBanking.cs (enums, reasons, fees, wire) is compiled as it is.
public sealed partial class GameManager
{
	/// <summary>Null, null: one balance (the pages behave as before). Set both to test cash and bank.</summary>
	internal static (long? Cash, long? Bank) LocalBankBalances { get; set; }
	internal static event Action BankBalancesChanged;
	internal static event Action<DrnAtmSnapshot> AtmOpened;
	internal static event Action<Guid, DrnBankAction, DrnBankRefusal, long, long> BankResultReply;
	internal static event Action<Guid, IReadOnlyList<DrnBankActivityRow>> BankActivityReply;

	internal static void SetBankBalances( long? cash, long? bank ) { LocalBankBalances = (cash, bank); BankBalancesChanged?.Invoke(); }
	internal static void RaiseAtmOpened( DrnAtmSnapshot snapshot ) => AtmOpened?.Invoke( snapshot );
	internal static void RaiseBankResult( Guid request, DrnBankAction action, DrnBankRefusal refusal, long cash, long bank ) =>
		BankResultReply?.Invoke( request, action, refusal, cash, bank );
	internal static void RaiseBankActivity( Guid request, IReadOnlyList<DrnBankActivityRow> rows ) => BankActivityReply?.Invoke( request, rows );

	internal static readonly List<(string Kind, Guid Atm, string Recipient, string Amount, Guid Request)> BankRequests = new();
	internal static void RequestAtmDeposit( Guid atm, int amount, Guid request ) => BankRequests.Add( ("deposit", atm, "", amount.ToString(), request) );
	internal static void RequestAtmWithdraw( Guid atm, int amount, Guid request ) => BankRequests.Add( ("withdraw", atm, "", amount.ToString(), request) );
	internal static void RequestAtmActivity( Guid atm, Guid request ) => BankRequests.Add( ("activity", atm, "", "", request) );
	internal static void RequestAtmTransfer( Guid atm, string recipientSteamId, string amount, Guid request ) =>
		BankRequests.Add( ("transfer", atm, recipientSteamId, amount, request) );
	internal static void RequestAtmOpen( Guid atm ) => BankRequests.Add( ("open", atm, "", "", Guid.Empty) );
	internal static void RequestGiveCash( string amount, Guid request, long recipient = 0 ) =>
		BankRequests.Add( ("give", Guid.Empty, recipient.ToString(), amount, request) );
	internal static void RequestCashPickup( Guid drop ) => BankRequests.Add( ("pickup", drop, "", "", Guid.Empty) );

	internal static List<Player> GiveCandidates { get; } = new();
	internal static IReadOnlyList<Player> LocalGiveCandidates() => GiveCandidates;
	internal static Player LocalGiveTarget() => GiveCandidates.FirstOrDefault();
}
