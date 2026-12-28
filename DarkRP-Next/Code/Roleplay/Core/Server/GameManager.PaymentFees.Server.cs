/// <summary>Routes a committed payment's fee to Banking's treasury credit (R-13). Kept apart from
/// GameManager.Payments.Server.cs so suites that compile payments without Banking drop the call.</summary>
public sealed partial class GameManager
{
	partial void PaymentFeeTaken( long payer, int fee, Guid receipt ) => BankFeeTaken( payer, fee, receipt );
}
