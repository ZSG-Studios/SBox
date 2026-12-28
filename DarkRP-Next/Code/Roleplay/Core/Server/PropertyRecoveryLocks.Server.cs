#nullable enable
namespace DarkRPNext;

/// <summary>Restore before admitting any account. Failure leaves the installation closed
/// and retains every restored block until explicit reconciliation.</summary>
internal sealed partial class PropertyRecoveryLocks( Profiles profiles, PropertyTitleLookup lookup,
	PropertyIntentJournal intents, PropertyFundsJournal funding )
{
	private readonly Dictionary<long, Profiles.PropertyBlock> blocked = new();
	private Func<PropertyKey, bool>? cleared;
	private bool restoring;
	private Func<PropertyContinuitySet, AccountPosition, bool>? installation;

	private bool Allows( PropertyKey key ) => !restoring && key.Valid && cleared?.Invoke( key ) == true;

	// Acquisition invalidates admission. Leave access closed even after success until
	// independent settlement evidence and profile receipts have been reconciled.
	internal bool CommitClosed( Profiles accounts, PropertyTitleLookup active, PropertyRecoveryBoundary held,
		Func<Func<bool>, bool> commit )
	{
		if ( restoring || !ReferenceEquals( accounts, profiles ) || !ReferenceEquals( active, lookup )
			|| lookup.RecoveryJournal is not { } titles || !held.IsCurrent
			|| !held.MatchesPayment( intents, titles, funding ) ) return false;
		cleared = null;
		restoring = true;
		try
		{
			bool Guard() => restoring && lookup.UsesAccessGate( Allows )
				&& ReferenceEquals( lookup.RecoveryJournal, titles ) && held.MatchesPayment( intents, titles, funding );
			return lookup.BindAccessGate( Allows ) && Guard() && commit( Guard ) && Guard();
		}
		finally
		{
			if ( !lookup.UsesAccessGate( Allows ) ) lookup.BindAccessGate( Allows );
			restoring = false;
		}
	}

	// The caller supplies independent checkpoint evidence and verifies profile
	// debits under the same exclusive boundary. No implicit release on replay.
	internal bool TryRestore( PropertyContinuitySet continuity, Func<PropertyIntent, bool> verifiedDebit ) =>
		TryRestoreCore( continuity, (titles, settled) => verifiedDebit is not null && settled.All( item =>
			verifiedDebit( item ) && continuity.IsCurrent( intents, titles, funding ) && lookup.UsesAccessGate( Allows ) ) );

	private bool TryRestoreCore( PropertyContinuitySet continuity, Func<PropertyJournal, List<PropertyIntent>, bool> verify,
		Guid releaseCancelled = default )
	{
		if ( restoring ) return false;
		installation = null;
		cleared = null;
		if ( !lookup.BindAccessGate( Allows ) || lookup.RecoveryJournal is not { } titles
			|| continuity is null ) return false;

		restoring = true;
		try
		{
			if ( !continuity.IsCurrent( intents, titles, funding ) ) return false;
			var boundary = new PropertyRecoveryBoundary( intents, titles, funding );
			var plan = boundary.Assess();
			if ( plan.BlocksAll || !boundary.IsCurrent ) return false;

			var terms = intents.Snapshot().ToDictionary( item => item.TransactionId );
			var pending = new Dictionary<long, Guid>();
			var settled = new List<PropertyIntent>();
			Profiles.PropertyBlock? cancelled = null;
			foreach ( var entry in plan.Entries )
			{
				if ( entry.Decision == PropertyPaymentDecision.Orphaned
					|| !terms.TryGetValue( entry.TransactionId, out var item ) ) return false;
				if ( entry.Decision == PropertyPaymentDecision.Settled )
				{
					settled.Add( item );
					continue;
				}
				if ( entry.Decision == PropertyPaymentDecision.Cancelled )
				{
					if ( entry.TransactionId == releaseCancelled && blocked.TryGetValue( item.Buyer, out var held )
						&& held.TransactionId == releaseCancelled ) cancelled = held;
					continue;
				}
				if ( !pending.TryAdd( item.Buyer, item.TransactionId ) ) return false;
			}

			if ( releaseCancelled != Guid.Empty && (cancelled is null || pending.ContainsKey( cancelled.Account )) )
				return false;
			if ( !verify( titles, settled ) || !boundary.IsCurrent || !lookup.UsesAccessGate( Allows )
				|| blocked.Any( pair => !ReferenceEquals( pair.Value, cancelled )
					&& pending.GetValueOrDefault( pair.Key ) != pair.Value.TransactionId ) )
				return false;
			foreach ( var (account, id) in pending )
			{
				if ( !profiles.TryRestoreProperty( account, id, out var block ) ) return false;
				blocked[account] = block;
			}

			var currentTitles = titles.CaptureAcquisitionCheck();
			var intentVersion = intents.CurrentGeneration;
			var fundsVersion = funding.CurrentGeneration;
			if ( !boundary.IsCurrent || !continuity.IsCurrent( intents, titles, funding )
				|| !lookup.UsesAccessGate( Allows ) || !ReferenceEquals( lookup.RecoveryJournal, titles ) ) return false;
			if ( cancelled is not null )
			{
				if ( !profiles.TryReleaseProperty( cancelled ) ) return false;
				blocked.Remove( cancelled.Account );
			}
			cleared = key => ReferenceEquals( lookup.RecoveryJournal, titles ) && currentTitles()
				&& intents.IsCurrent( intentVersion ) && funding.IsCurrent( fundsVersion )
				&& !plan.BlocksKey( new( key.MapId, key.GroupId ) );
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
		finally
		{
			if ( !lookup.UsesAccessGate( Allows ) ) lookup.BindAccessGate( Allows );
			restoring = false;
		}
	}
}
