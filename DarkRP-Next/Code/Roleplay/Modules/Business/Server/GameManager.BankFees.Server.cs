using DarkRPNext;

// Banking fees go to the city treasury (R-13). A fee leaves the player in the same journal row as its deposit, withdrawal
// or transfer (as Outside); once that row has committed, Business's CreditFee posts Outside -> treasury under a receipt
// derived from the operation's receipt, so a retry is Repeated and never a second credit. A credit that cannot be posted
// right now (no business book yet, or a storage exception that may have committed) waits here and is retried with the same
// receipt. The waiting list lives in memory: a fee still waiting when the host stops is missing from the treasury (the
// player's charge stands, nothing is charged twice); each wait is logged with its receipt so an operator can post it.
public sealed partial class GameManager
{
	private readonly record struct WaitingFee( long Payer, int Amount, Guid Receipt );
	private readonly List<WaitingFee> waitingFees = new();
	private RealTimeSince sinceFeeRetry;

	/// <summary>The treasury credit's receipt for the fee of operation <paramref name="operation"/>: the same on every retry.</summary>
	internal static Guid BankFeeReceipt( Guid operation )
	{
		var hash = System.Security.Cryptography.SHA256.HashData( System.Text.Encoding.UTF8.GetBytes( $"drn.bank.fee/{operation:N}" ) );
		return new Guid( hash.AsSpan( 0, 16 ) );
	}

	/// <summary>
	/// Host: a bank fee of <paramref name="fee"/> was taken from <paramref name="payer"/> in the committed operation
	/// <paramref name="operation"/> (an ATM deposit or withdrawal, or a bank transfer). Credits it to the city treasury, or
	/// keeps it waiting for a retry. Call it only after the operation's row is Applied or Repeated.
	/// </summary>
	internal void BankFeeTaken( long payer, int fee, Guid operation )
	{
		if ( !Networking.IsHost || payer <= 0 || fee <= 0 || operation == Guid.Empty ) return;
		var waiting = new WaitingFee( payer, fee, BankFeeReceipt( operation ) );
		if ( !TryCreditFee( waiting ) ) KeepFee( waiting );
	}

	// True when the fee is settled: credited, already credited, or refused for good (logged). False means try again.
	private static bool TryCreditFee( WaitingFee waiting )
	{
		DrnBusinessRefusal result;
		try { result = Businesses.CreditFee( waiting.Payer, waiting.Amount, waiting.Receipt ); }
		catch ( Exception error )
		{
			Log.Warning( $"[drn.bank] treasury fee {waiting.Receipt:N} not posted yet: {error.Message}" );
			return false;
		}
		switch ( result )
		{
			case DrnBusinessRefusal.None:
				return true;
			case DrnBusinessRefusal.Unavailable:
				return false;
			default:
				Log.Error( $"[drn.bank] treasury fee ${waiting.Amount} from {waiting.Payer} (receipt {waiting.Receipt:N}) refused: {result}" );
				return true;
		}
	}

	private void KeepFee( WaitingFee waiting )
	{
		if ( waitingFees.Any( x => x.Receipt == waiting.Receipt ) ) return;
		waitingFees.Add( waiting );
		Log.Warning( $"[drn.bank] treasury fee ${waiting.Amount} from {waiting.Payer} (receipt {waiting.Receipt:N}) waits for a retry" );
		if ( waitingFees.Count <= BankRules.MaxPendingCash ) return;
		var oldest = waitingFees[0];
		waitingFees.RemoveAt( 0 );
		Log.Error( $"[drn.bank] treasury fee ${oldest.Amount} from {oldest.Payer} (receipt {oldest.Receipt:N}) dropped: too many waiting" );
	}

	/// <summary>Host, from AdvanceBanking: retry waiting treasury fees every few seconds, oldest first.</summary>
	private void RetryWaitingFees()
	{
		if ( waitingFees.Count == 0 || sinceFeeRetry < 5f ) return;
		sinceFeeRetry = 0;
		foreach ( var waiting in waitingFees.ToArray() )
		{
			if ( !TryCreditFee( waiting ) ) return;
			waitingFees.Remove( waiting );
		}
	}
}
