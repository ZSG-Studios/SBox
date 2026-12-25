namespace DarkRPNext;

// Room rent (DrnTenancy): one business-journal entry of kind Rent, two bank legs, exactly once per receipt.
internal sealed partial class Profiles
{
	internal DrnCharge PayRent( long payer, long payee, int amount, Guid receipt, long unixSeconds )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not ProfileJournal journal || amount <= 0 || payer <= 0 || payee <= 0
			|| payer == payee || receipt == Guid.Empty ) return DrnCharge.Unavailable;
		try
		{
			var entry = new BusinessEntry( receipt, BusinessEntryKind.Rent, new[]
			{
				new BusinessLeg( BusinessLegKind.PlayerBank, payer, -amount ),
				new BusinessLeg( BusinessLegKind.PlayerBank, payee, amount )
			}, "", payer, unixSeconds );
			// A receipt already on record answers first: the money moved, whatever the balance is now.
			if ( journal.FindBusiness( receipt ) is null )
			{
				var from = owners.TryGetValue( payer, out var session ) ? Get( session ) : journal.Load( payer );
				if ( from is null || from.Account != payer ) return DrnCharge.Unavailable;
				if ( from.Balance < amount ) return DrnCharge.Insufficient;
			}
			return ((IBusinessLedger)this).Post( entry ) is BankPostResult.Applied or BankPostResult.Repeated
				? DrnCharge.Paid : DrnCharge.Unavailable;
		}
		catch ( Exception error )
		{
			// May be committed. The same receipt is asked again and answers Paid if it was.
			Log.Warning( $"Rent payment unconfirmed. {error.Message}" );
			return DrnCharge.Unavailable;
		}
	}
}
