using DarkRPNext.Api;

namespace DarkRPNext;

// Synchronous storage keeps one writer per account. Hold the lease across callbacks,
// including a disconnect during a load or save.
internal sealed partial class Profiles( IProfileStore store ) : IProfileSession, IPropertyDebitAuthority, IInventoryDebitSession
{
	private readonly Dictionary<long, Guid> owners = new();
	private readonly Dictionary<Guid, Profile> ready = new();
	private readonly HashSet<long> busy = new();
	private readonly Dictionary<long, PropertyBlock> propertyBlocks = new();

	private bool exclusiveWrite;
	private PropertyDebit? posting;

	partial void NotifyWallet( Guid id, long account );

	public Profile Get( Guid id ) => ready.GetValueOrDefault( id );

	internal bool CanChangeJob( Guid session, Profile expected ) =>
		session != Guid.Empty && expected is not null && !exclusiveWrite
		&& !busy.Contains( expected.Account ) && !IsPropertyBlocked( expected.Account )
		&& owners.TryGetValue( expected.Account, out var owner ) && owner == session
		&& ReferenceEquals( Get( session ), expected );

	internal bool CanRestoreFrom( IProfileStore writer ) => ReferenceEquals( store, writer )
		&& !exclusiveWrite && busy.Count == 0 && owners.Count == 0 && ready.Count == 0;

	/// <summary>Retain this exact token until the transaction has a verified terminal outcome.
	/// Disconnect and failed storage operations do not release it.</summary>
	internal sealed class PropertyBlock
	{
		internal AccountPosition Before { get; }
		internal long Account { get; }
		internal Guid TransactionId { get; }
		internal bool Restored { get; }

		public PropertyBlock( long account, Guid transactionId, bool restored, AccountPosition before = null )
		{
			Before = before;
			Account = account;
			TransactionId = transactionId;
			Restored = restored;
		}
	}

	internal bool IsPropertyBlocked( long account ) => propertyBlocks.ContainsKey( account );

	internal bool HoldsPropertyBlock( PropertyBlock block ) => block is not null
		&& ReferenceEquals( propertyBlocks.GetValueOrDefault( block.Account ), block );

	// A repeated historical receipt does not refresh an attached session. Never
	// unblock a stale balance. Offline accounts will reload from the journal.
	internal bool TryReleasePostedProperty( PropertyBlock block, PropertyDebit debit )
	{
		if ( !HoldsPropertyBlock( block ) || block.Restored || !debit.Valid
			|| block.Before != debit.Before || block.TransactionId != debit.TransactionId ) return false;
		if ( owners.TryGetValue( block.Account, out var session ) )
		{
			var current = Get( session );
			if ( current is null || current.Account != block.Account || current.Receipt != debit.PostingId
				|| current.Sequence != debit.Before.Sequence + 1
				|| current.Balance != debit.Before.Balance - debit.Price ) return false;
		}
		return TryReleaseProperty( block );
	}

	internal bool TryBeginProperty( Guid session, Profile expected, Guid transactionId, out PropertyBlock block )
	{
		block = null;
		if ( session == Guid.Empty || expected is null || !ReferenceEquals( Get( session ), expected )
			|| !owners.TryGetValue( expected.Account, out var owner ) || owner != session ) return false;

		return TryBlockProperty( expected.Account, transactionId, false, out block,
			new AccountPosition( expected.Account, expected.Sequence, expected.Balance, expected.Receipt ) );
	}

	/// <summary>Restore verified unresolved transactions before admitting the account.
	/// A conflict must halt admission. An exact retry returns the same recovery token.</summary>
	internal bool TryRestoreProperty( long account, Guid transactionId, out PropertyBlock block )
	{
		block = null;
		if ( owners.ContainsKey( account ) ) return false;
		return TryBlockProperty( account, transactionId, true, out block );
	}

	private bool TryBlockProperty( long account, Guid transactionId, bool restoring, out PropertyBlock block,
		AccountPosition before = null )
	{
		block = null;
		if ( exclusiveWrite || busy.Count != 0 || account <= 0 || transactionId == Guid.Empty ) return false;
		if ( propertyBlocks.TryGetValue( account, out var current ) )
		{
			if ( !restoring || !current.Restored || current.TransactionId != transactionId ) return false;
			block = current;
			return true;
		}
		if ( propertyBlocks.Values.Any( held => held.TransactionId == transactionId ) ) return false;

		block = new( account, transactionId, restoring, before );
		propertyBlocks.Add( account, block );
		return true;
	}

	internal bool TryReleaseProperty( PropertyBlock block ) =>
		!exclusiveWrite && busy.Count == 0 && HoldsPropertyBlock( block )
		&& propertyBlocks.Remove( block.Account );

	bool IPropertyDebitAuthority.Authorizes( IPropertyDebitStore target, PropertyDebit request ) =>
		exclusiveWrite && ReferenceEquals( store, target ) && posting == request;

	/// <summary>Trusted settlement only. Keep the exclusion through independent reconciliation,
	/// including disconnects, duplicate requests and ambiguous acknowledgements.</summary>
	internal PropertyDebitResult PostPropertyDebit( PropertyBlock block, PropertyDebit request )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not IPropertyDebitStore journal )
			return PropertyDebitResult.Unavailable;
		if ( !request.Valid || block is null || block.Account != request.Before.Account
			|| block.TransactionId != request.TransactionId
			|| !ReferenceEquals( propertyBlocks.GetValueOrDefault( block.Account ), block ) )
			return PropertyDebitResult.Rejected;

		var session = owners.GetValueOrDefault( block.Account );
		var before = Get( session );
		exclusiveWrite = true;
		// A newer live position still permits an exact historical lookup, never a new debit.
		if ( before is null || request.Before == new AccountPosition( before.Account, before.Sequence, before.Balance, before.Receipt ) )
			posting = request;
		try
		{
			var result = journal.PostPropertyDebit( request, this );
			if ( result == PropertyDebitResult.Applied && before is not null && ReferenceEquals( before, Get( session ) ) )
			{
				ready[session] = before with
				{
					Balance = request.Before.Balance - request.Price,
					Sequence = request.Before.Sequence + 1,
					Receipt = request.PostingId
				};
				NotifyWallet( session, before.Account );
			}
			return result;
		}
		catch
		{
			Close( block.Account, session );
			throw;
		}
		finally
		{
			posting = null;
			exclusiveWrite = false;
		}
	}

	/// <summary>Returns an immutable snapshot. No holdings are exposed for inactive sessions.</summary>
	internal IReadOnlyDictionary<string, int> GetInventory( Guid session ) =>
		Get( session )?.Inventory ?? Profile.EmptyInventory;

	/// <summary>
	/// Buy one unit using a trusted server quote and receipt. Stock limits apply to the
	/// account's holdings of this product. Reload after an ambiguous storage exception.
	/// </summary>
	public bool TryPurchase( Guid session, string productId, int cost, int stockLimit, Guid receipt )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not IPurchaseStore journal ) return false;
		var before = Get( session );
		if ( before is null || IsPropertyBlocked( before.Account ) ) return false;

		exclusiveWrite = true;
		try
		{
			var after = journal.TryPurchase( before, productId, cost, stockLimit, receipt );
			if ( after is null ) return false;
			// A durable grant survives a disconnect without restoring an old session.
			if ( ReferenceEquals( Get( session ), before ) )
			{
				ready[session] = after;
				NotifyWallet( session, before.Account );
			}
			return true;
		}
		catch
		{
			Close( before.Account, session );
			throw;
		}
		finally { exclusiveWrite = false; }
	}

	/// <summary>
	/// Return a new debit sequence only to the original ready session. A committed debit can
	/// outlive disconnect, so always retry the same intent with its original receipt.
	/// </summary>
	public int TryDebitItem( Guid session, Profile before, string productId, Guid receipt )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not IInventoryDebitStore journal
			|| before is null || !ReferenceEquals( Get( session ), before ) || IsPropertyBlocked( before.Account )
			|| receipt == Guid.Empty || !Purchase.ValidProduct( productId )
			|| before.Inventory.GetValueOrDefault( productId ) <= 0
			|| (long)before.Inventory.GetValueOrDefault( productId ) - Reserved( before.Account, productId ) <= 0 ) return 0;

		exclusiveWrite = true;
		try
		{
			var after = journal.TryDebitItem( before, productId, receipt );
			if ( after is null || !ReferenceEquals( Get( session ), before ) ) return 0;

			ready[session] = after;
			return after.Sequence;
		}
		catch
		{
			// A complete row may already exist. Require recovery before any retry.
			Close( before.Account, session );
			throw;
		}
		finally { exclusiveWrite = false; }
	}

	internal void Close( long account, Guid id )
	{
		if ( !owners.TryGetValue( account, out var owner ) || owner != id ) return;
		owners.Remove( account );
		if ( ready.Remove( id ) ) NotifyWallet( id, account );
	}

	internal bool Open( long account, Guid id, int startingBalance )
	{
		if ( exclusiveWrite || account <= 0 || id == Guid.Empty || startingBalance < 0
			|| busy.Contains( account ) || IsPropertyBlocked( account ) ) return false;
		if ( owners.ContainsKey( account ) || ready.ContainsKey( id ) ) return Get( id )?.Account == account;
		// A load callback may try to reuse this session before its profile is ready.
		if ( owners.ContainsValue( id ) ) return false;

		owners.Add( account, id );
		busy.Add( account );
		try
		{
			var profile = store.Load( account );
			if ( !owners.ContainsKey( account ) ) return false;
			if ( profile is null )
			{
				profile = new( 1, account, JobId.Citizen, startingBalance );
				store.Save( profile );
			}
			if ( !profile.ValidFor( account ) || !owners.ContainsKey( account ) ) return false;
			ready.Add( id, profile with { Job = JobId.Citizen } );
			return true;
		}
		finally
		{
			busy.Remove( account );
			if ( !ready.ContainsKey( id ) ) Close( account, id );
		}
	}

	// Internal only. The caller must resolve the sender from its authenticated session.
	internal bool TryTransfer( Guid sender, Guid recipient, int amount, Guid receipt, int fee = 0, long unixSeconds = 0 )
	{
		if ( exclusiveWrite || busy.Count != 0 || store is not ITransferStore journal ) return false;
		var from = Get( sender );
		var to = Get( recipient );
		if ( from is null || to is null || IsPropertyBlocked( from.Account ) || IsPropertyBlocked( to.Account ) ) return false;
		static AccountPosition Position( Profile p ) => new( p.Account, p.Sequence, p.Balance, p.Receipt );
		var pair = Transfer.Plan( Position( from ), Position( to ), amount, receipt, fee, unixSeconds );
		if ( pair is null ) return false;

		exclusiveWrite = true;
		try
		{
			if ( !journal.TryAppend( pair ) ) return false;

			// A disconnect during storage cannot resurrect the old session.
			void Publish( Guid id, Profile before, AccountPosition after )
			{
				if ( ReferenceEquals( Get( id ), before ) )
					ready[id] = before with { Balance = after.Balance, Sequence = after.Sequence, Receipt = receipt };
			}
			Publish( sender, from, pair.Debit.After );
			Publish( recipient, to, pair.Credit.After );
			NotifyWallet( sender, from.Account );
			NotifyWallet( recipient, to.Account );
			return true;
		}
		catch
		{
			Close( from.Account, sender );
			Close( to.Account, recipient );
			throw;
		}
		finally { exclusiveWrite = false; }
	}

	public bool Commit( Guid id, Profile before, Profile after )
	{
		if ( exclusiveWrite || before is null || IsPropertyBlocked( before.Account )
			|| !ReferenceEquals( Get( id ), before ) || !after.ValidFor( before.Account )
			|| !ReferenceEquals( before.Inventory, after.Inventory ) || !busy.Add( before.Account ) ) return false;
		try
		{
			if ( before.Job == after.Job )
			{
				if ( after.Sequence <= before.Sequence || after.Sequence - before.Sequence != 1
					|| after.Receipt == before.Receipt || after.Balance <= before.Balance ) return false;
				store.Save( after );
			}
			else if ( after != (before with { Job = after.Job }) ) return false;
			if ( !ReferenceEquals( Get( id ), before ) ) return false;
			ready[id] = after;
			if ( before.Balance != after.Balance ) NotifyWallet( id, before.Account );
			return true;
		}
		catch
		{
			// A failed write may have reached disk. Require a fresh load before retry.
			Close( before.Account, id );
			throw;
		}
		finally { busy.Remove( before.Account ); }
	}
}
