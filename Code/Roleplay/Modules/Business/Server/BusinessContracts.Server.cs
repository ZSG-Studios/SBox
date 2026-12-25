using DarkRPNext;

// Contracts (UI-Plan §26): a business offers a player one paid job. Offering commits business money, so it needs Hire and
// Withdraw; marking it done (which pays it) or cancelling it for the business needs Hire. The contractor accepts,
// declines or cancels their own. Payment: business account -> contractor's bank, receipt = contract id, exactly once.
public sealed partial class GameManager
{
	private readonly BusinessContractBook businessContracts = new();

	private DrnBusinessRefusal ContractAct( Connection caller, long account, string name, DrnBusinessAction kind, string business,
		long player, int pay, int minutes, string text, long unix )
	{
		var book = businessBook;
		var head = CityHead;
		if ( kind == DrnBusinessAction.ContractOffer )
		{
			var refusal = book.Check( business, account, head, DrnBusinessPermission.Hire | DrnBusinessPermission.Withdraw, out var record, out _ );
			if ( refusal != DrnBusinessRefusal.None ) return refusal;
			if ( !record.Open ) return DrnBusinessRefusal.Closed;
			if ( OnlineAccount( player ) is not { } target ) return DrnBusinessRefusal.NotOnline;
			refusal = businessContracts.Offer( record.Id, account, name, player, DrnBusinessRules.CleanName( target.DisplayName ) ?? "Player",
				text, pay, minutes, unix, out var id );
			if ( refusal == DrnBusinessRefusal.None && businessContracts.Get( id ) is { } offered )
				Reply( target, $"{record.Name} offers you a contract: {offered.Title}, {DrnMoney.Text( pay )}. Open the Business page to accept or decline it." );
			return refusal;
		}

		if ( !Guid.TryParse( text, out var contractId ) || businessContracts.Get( contractId ) is not { } c ) return DrnBusinessRefusal.NoInvite;
		var businessName = book.Get( c.Business )?.Name ?? "The business";
		switch ( kind )
		{
			case DrnBusinessAction.ContractAccept:
			{
				var refusal = businessContracts.Accept( contractId, account, unix );
				if ( refusal == DrnBusinessRefusal.None && OnlineAccount( c.OfferedBy ) is { } by )
					Reply( by, $"{c.ContractorName} accepted the contract: {c.Title}." );
				return refusal;
			}
			case DrnBusinessAction.ContractDecline:
			{
				var refusal = businessContracts.Decline( contractId, account, unix );
				if ( refusal == DrnBusinessRefusal.None && OnlineAccount( c.OfferedBy ) is { } by )
					Reply( by, $"{c.ContractorName} declined the contract: {c.Title}." );
				return refusal;
			}
			case DrnBusinessAction.ContractCancel:
			{
				var contractorSide = c.Contractor == account;
				if ( !contractorSide )
				{
					var allowed = book.Check( c.Business, account, head, DrnBusinessPermission.Hire, out _, out _ );
					if ( allowed != DrnBusinessRefusal.None ) return allowed;
				}
				var refusal = businessContracts.Cancel( contractId, unix );
				if ( refusal == DrnBusinessRefusal.None && OnlineAccount( contractorSide ? c.OfferedBy : c.Contractor ) is { } other )
					Reply( other, contractorSide ? $"{c.ContractorName} cancelled the contract: {c.Title}." : $"{businessName} cancelled your contract: {c.Title}." );
				return refusal;
			}
			case DrnBusinessAction.ContractDone:
				return ContractPay( account, name, c, unix );
			default:
				return DrnBusinessRefusal.Unavailable;
		}
	}

	private DrnBusinessRefusal ContractPay( long account, string name, BusinessContract c, long unix )
	{
		if ( BusinessLedger is null ) return DrnBusinessRefusal.Unavailable;
		var refusal = businessBook.Check( c.Business, account, CityHead, DrnBusinessPermission.Hire, out var record, out _ );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		if ( RetryUncertain( c.Id ) is { } retried )
		{
			if ( retried == DrnBusinessRefusal.None ) businessContracts.MarkPaid( c.Id, unix );
			return retried;
		}
		if ( (refusal = businessContracts.CanPay( c.Id )) != DrnBusinessRefusal.None ) return refusal;
		if ( OnlineAccount( c.Contractor ) is not { } contractor || !ProfileReady( contractor ) ) return DrnBusinessRefusal.NotOnline;
		var entry = BusinessPayouts.Contract( record, c.Contractor, c.Pay, c.Id, account, unix );
		if ( entry is null ) return DrnBusinessRefusal.InvalidAmount;
		var result = PostBusiness( entry );
		refusal = Refusal( result, DrnBusinessRefusal.NotEnoughFunds );
		if ( refusal != DrnBusinessRefusal.None ) return refusal;
		businessContracts.MarkPaid( c.Id, unix );
		if ( result == BankPostResult.Applied )
		{
			businessBook.Log( record.Id, DrnBusinessLogKind.Contract, c.Pay, account, name, c.Title, unix );
			AfterPay( entry );
			Reply( contractor, $"{record.Name} paid {DrnMoney.Text( c.Pay )} to your bank for the contract: {c.Title}." );
		}
		return DrnBusinessRefusal.None;
	}

	/// <summary>
	/// Contract rows: with no business, the caller's own contracts as contractor; with a business, its contracts for a
	/// member with Hire. Null when refused (the refusal is in <paramref name="refusal"/>).
	/// </summary>
	private IEnumerable<DrnBusinessContractRow> ContractRows( long account, string business, out DrnBusinessRefusal refusal )
	{
		refusal = DrnBusinessRefusal.None;
		businessContracts.Expire( BusinessUnix );
		IEnumerable<BusinessContract> list;
		if ( string.IsNullOrEmpty( business ) ) list = businessContracts.OfContractor( account );
		else
		{
			refusal = businessBook.Check( business, account, CityHead, DrnBusinessPermission.Hire, out _, out _ );
			if ( refusal != DrnBusinessRefusal.None ) return null;
			list = businessContracts.OfBusiness( business );
		}
		return list.Select( c => new DrnBusinessContractRow( c.Id, c.Business, businessBook.Get( c.Business )?.Name ?? c.Business, c.Contractor,
			c.ContractorName, c.Title, c.Pay, c.Deadline, c.State, c.OfferedByName ) ).ToArray();
	}
}
