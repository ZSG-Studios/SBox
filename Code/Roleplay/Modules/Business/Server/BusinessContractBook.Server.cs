using DarkRPNext;

/// <summary>One contract on the host. <see cref="Id"/> is also the ledger receipt of its payment.</summary>
internal sealed record BusinessContract( Guid Id, string Business, long Contractor, string ContractorName, string Title, int Pay,
	long OfferedBy, string OfferedByName, long Created, long Deadline, DrnContractState State, long Closed );

/// <summary>
/// Contracts (UI-Plan §26): a business offers a player one paid job. Pure: the caller checks the actor's business
/// permission and presence, and posts the payment (receipt = contract id) before calling <see cref="MarkPaid"/>.
/// Kept in memory: open offers end with a host restart; paid ones stay in the ledger.
/// </summary>
internal sealed class BusinessContractBook
{
	/// <summary>How long a closed contract stays listed.</summary>
	internal const long KeepClosedSeconds = 24 * 3600;

	private readonly Dictionary<Guid, BusinessContract> contracts = new();

	internal BusinessContract Get( Guid id ) => contracts.TryGetValue( id, out var c ) ? c : null;
	internal IEnumerable<BusinessContract> All => contracts.Values;

	internal IEnumerable<BusinessContract> OfBusiness( string business ) =>
		contracts.Values.Where( c => c.Business == business ).OrderByDescending( c => c.Created );

	internal IEnumerable<BusinessContract> OfContractor( long contractor ) =>
		contracts.Values.Where( c => c.Contractor == contractor ).OrderByDescending( c => c.Created );

	internal DrnBusinessRefusal Offer( string business, long by, string byName, long contractor, string contractorName, string title,
		int pay, int minutes, long unix, out Guid id )
	{
		id = Guid.Empty;
		if ( string.IsNullOrEmpty( business ) || contractor <= 0 ) return DrnBusinessRefusal.NotOnline;
		if ( contractor == by ) return DrnBusinessRefusal.NoPermission;
		if ( pay is <= 0 or > DrnBusinessRules.MaxAmount ) return DrnBusinessRefusal.InvalidAmount;
		if ( minutes is < DrnContractRules.MinMinutes or > DrnContractRules.MaxMinutes ) return DrnBusinessRefusal.OutOfBounds;
		if ( DrnContractRules.CleanTitle( title ) is not { } clean ) return DrnBusinessRefusal.InvalidName;
		Expire( unix );
		if ( contracts.Values.Count( c => c.Business == business && DrnContractRules.Open( c.State ) ) >= DrnContractRules.MaxOpenPerBusiness
			|| contracts.Values.Count( c => c.Contractor == contractor && DrnContractRules.Open( c.State ) ) >= DrnContractRules.MaxOpenPerContractor )
			return DrnBusinessRefusal.OverCap;
		id = Guid.NewGuid();
		contracts[id] = new BusinessContract( id, business, contractor, contractorName ?? "", clean, pay, by, byName ?? "", unix,
			unix + minutes * 60L, DrnContractState.Offered, 0 );
		return DrnBusinessRefusal.None;
	}

	/// <summary>The contractor accepts an offer before its deadline.</summary>
	internal DrnBusinessRefusal Accept( Guid id, long contractor, long unix )
	{
		Expire( unix );
		if ( Get( id ) is not { State: DrnContractState.Offered } c || c.Contractor != contractor ) return DrnBusinessRefusal.NoInvite;
		contracts[id] = c with { State = DrnContractState.Active };
		return DrnBusinessRefusal.None;
	}

	internal DrnBusinessRefusal Decline( Guid id, long contractor, long unix )
	{
		Expire( unix );
		if ( Get( id ) is not { State: DrnContractState.Offered } c || c.Contractor != contractor ) return DrnBusinessRefusal.NoInvite;
		contracts[id] = c with { State = DrnContractState.Declined, Closed = unix };
		return DrnBusinessRefusal.None;
	}

	/// <summary>Either side ends an open contract without pay. The business side's permission is the caller's check.</summary>
	internal DrnBusinessRefusal Cancel( Guid id, long unix )
	{
		if ( Get( id ) is not { } c || !DrnContractRules.Open( c.State ) ) return DrnBusinessRefusal.NoInvite;
		contracts[id] = c with { State = DrnContractState.Cancelled, Closed = unix };
		return DrnBusinessRefusal.None;
	}

	/// <summary>An active contract the business may pay now (overdue ones too).</summary>
	internal DrnBusinessRefusal CanPay( Guid id ) =>
		Get( id ) is { State: DrnContractState.Active } ? DrnBusinessRefusal.None : DrnBusinessRefusal.NoInvite;

	/// <summary>Record the payment the caller posted (Applied or Repeated).</summary>
	internal void MarkPaid( Guid id, long unix )
	{
		if ( Get( id ) is { } c && c.State != DrnContractState.Done ) contracts[id] = c with { State = DrnContractState.Done, Closed = unix };
	}

	/// <summary>Offers past their deadline expire; closed contracts are dropped after a day. Active ones stay until paid or cancelled.</summary>
	internal void Expire( long unix )
	{
		foreach ( var c in contracts.Values.ToArray() )
		{
			if ( c.State == DrnContractState.Offered && c.Deadline <= unix )
				contracts[c.Id] = c with { State = DrnContractState.Expired, Closed = unix };
			else if ( !DrnContractRules.Open( c.State ) && c.Closed + KeepClosedSeconds <= unix )
				contracts.Remove( c.Id );
		}
	}

	/// <summary>A business was removed: its open contracts are cancelled.</summary>
	internal void CancelBusiness( string business, long unix )
	{
		foreach ( var c in contracts.Values.Where( c => c.Business == business && DrnContractRules.Open( c.State ) ).ToArray() )
			contracts[c.Id] = c with { State = DrnContractState.Cancelled, Closed = unix };
	}
}
