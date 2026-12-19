using DarkRPNext.Api;

namespace DarkRPNext;

internal sealed record Profile( int Version, long Account, JobId Job, int Balance, int Sequence = 0, Guid Receipt = default )
{
	internal static readonly IReadOnlyDictionary<string, int> EmptyInventory =
		new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>( new Dictionary<string, int>( StringComparer.Ordinal ) );
	internal IReadOnlyDictionary<string, int> Inventory { get; init; } = EmptyInventory;
	/// <summary>Carried cash. Only version 5 cash rows change it; accounts without any have 0. <see cref="Balance"/> is bank money.</summary>
	internal int Cash { get; init; }
	/// <summary>Processes this account started and has not yet finished or been refunded (version 9 rows), by process id.</summary>
	internal IReadOnlyDictionary<Guid, OpenProcess> Processes { get; init; } = NoProcesses;
	internal static readonly IReadOnlyDictionary<Guid, OpenProcess> NoProcesses =
		new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, OpenProcess>( new Dictionary<Guid, OpenProcess>() );

	internal bool ValidFor( long account ) => Version == 1 && Account == account && Balance >= 0 && Cash >= 0
		&& Sequence >= 0 && (Sequence == 0) == (Receipt == Guid.Empty)
		&& Rp.Jobs.GetAll().Any( j => j.Id == Job );
}

internal interface IPurchaseStore
{
	Profile TryPurchase( Profile before, string productId, int cost, int stockLimit, Guid receipt );
}

internal interface IInventoryDebitStore
{
	// Returns a new snapshot only for a newly committed, single-item removal.
	Profile TryDebitItem( Profile before, string productId, Guid receipt );
}

internal interface IInventoryDebitSession
{
	// A positive sequence identifies a fresh commitment. Zero means refused or repeated.
	int TryDebitItem( Guid session, Profile before, string productId, Guid receipt );
}

internal interface ITransferStore
{
	bool TryAppend( Transfer pair );
}

// Before is the profile position, independent of the funds journal's hold sequence.
internal readonly record struct PropertyDebit( AccountPosition Before, Guid TransactionId, Guid PostingId, int Price )
{
	internal bool Valid => Before?.Valid == true && Before.Sequence < int.MaxValue - 1
		&& Price > 0 && Price <= Before.Balance && TransactionId != Guid.Empty && PostingId != Guid.Empty
		&& TransactionId != PostingId && Before.Receipt != TransactionId && Before.Receipt != PostingId;
}

// Trusted offline salary calculations only. The caller keeps this ordered plan
// across a restart so an uncertain receipt can be reconciled independently.
internal readonly record struct SalaryPosting( AccountPosition Before, int Net, Guid Receipt )
{
	internal bool Valid => Before?.Valid == true && Before.Sequence < int.MaxValue - 1
		&& Net > 0 && Net <= int.MaxValue - Before.Balance
		&& Receipt != Guid.Empty && Receipt != Before.Receipt;
}

internal enum SalaryBatchStatus { Rejected, Completed, Reconcile, Stopped, Audited }

internal readonly record struct SalaryBatchResult( SalaryBatchStatus Status, int ConfirmedPrefix, Guid UncertainReceipt );

internal enum PropertyDebitResult { Unavailable, Rejected, Missing, Conflict, Applied, Repeated }

internal interface IPropertyDebitAuthority
{
	bool Authorizes( IPropertyDebitStore target, PropertyDebit request );
}

internal interface IPropertyDebitStore
{
	PropertyDebitResult PostPropertyDebit( PropertyDebit request, IPropertyDebitAuthority authority );
}

internal interface IProfileStore
{
	Profile Load( long account );
	void Save( Profile profile );
}


internal interface IProfileReader
{
	Profile Get( Guid id );
}

internal interface IProfileSession : IProfileReader
{
	bool Commit( Guid id, Profile before, Profile after );
	bool TryPurchase( Guid session, string productId, int cost, int stockLimit, Guid receipt );
}
