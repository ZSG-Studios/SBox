using DarkRPNext.Api;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DarkRPNext;

// Version 1 stores opening balances and credits. Each version 2 purchase
// debits one item and grants it in the same immutable, create-only row.
// Version 3 posts one property settlement without an inventory grant.
// Version 4 removes one held unit without changing money. Version 5 is one cash movement and
// version 6 a purchase paid from cash first, then bank (ProfileJournal.Cash.Server.cs). Version 8 credits picked-up
// items (ProfileJournal.Items.Server.cs); version 9 is processing (ProfileJournal.Processing.Server.cs). No previous row is rewritten.
// A complete, consistent entry is committed even if the caller missed the reply.
internal abstract partial class ProfileJournal : IProfileStore, ITransferStore, IPurchaseStore, IPropertyDebitStore, IInventoryDebitStore
{
	// Required init properties preserve missing-field rejection without buffering and
	// boxing every constructor argument during replay of historical rows.
	private sealed record Entry
	{
		public required int Version { get; init; }
		public required long Account { get; init; }
		public required int Sequence { get; init; }
		public required Guid Receipt { get; init; }
		public required int Balance { get; init; }
		public required int Credit { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public int? Debit { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public string ProductId { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public Guid? PropertyTransaction { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public AccountPosition PropertyBefore { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public string PropertyDigest { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public string InventoryDigest { get; init; }
		// Version 5 only (one cash movement, see ProfileJournal.Cash.Server.cs).
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public int? CashKind { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public int? Amount { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public int? Fee { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public Guid? Reference { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public int? Cash { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public long? Time { get; init; }
		// Version 9 only (processing, see ProfileJournal.Processing.Server.cs).
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public int? Stage { get; init; }
		[JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )]
		public string Items { get; init; }
	}

	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNameCaseInsensitive = true,
		NumberHandling = JsonNumberHandling.AllowReadingFromString,
		RespectRequiredConstructorParameters = true,
		AllowDuplicateProperties = false
	};

	protected abstract IEnumerable<string> Files( string directory );
	protected abstract string Read( string path );
	protected abstract void Create( string path, byte[] contents );
	// Property identities span offline accounts. A store without a complete roster cannot post.
	protected virtual IEnumerable<string> PropertyAccountDirectories() => null;

	private static string DirectoryFor( long account ) => $"drn_profiles/{account}";
	private static string PathFor( long account, int sequence ) => $"{DirectoryFor( account )}/{sequence}.json";

	private sealed class AccountIndex
	{
		internal readonly Dictionary<string, string> Rows = new();
		internal readonly HashSet<Guid> Receipts = new();
		internal readonly Dictionary<Guid, PropertyDebit> PropertyDebits = new();
		internal readonly Dictionary<string, int> Holdings = new( StringComparer.Ordinal );
		internal IReadOnlyDictionary<string, int> Snapshot() => Holdings.Count == 0 ? Profile.EmptyInventory
			: new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>( new Dictionary<string, int>( Holdings, StringComparer.Ordinal ) );
		internal AccountPosition Last;
		internal int IntentCount;
		// Cash is kept beside Last, never inside AccountPosition, so stored transfer and property
		// positions still compare equal. Only version 5 rows change it.
		internal int Cash;
		internal readonly Dictionary<Guid, CashRow> CashRows = new();
		internal readonly HashSet<(int Kind, Guid Reference)> CashReferences = new();
		// Version 9: processes still open (inputs taken, output not yet given), and every process id ever started.
		internal readonly Dictionary<Guid, OpenProcess> Processes = new();
		internal readonly HashSet<Guid> ProcessIds = new();
		internal IReadOnlyDictionary<Guid, OpenProcess> ProcessSnapshot() => Processes.Count == 0 ? Profile.NoProcesses
			: new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, OpenProcess>( new Dictionary<Guid, OpenProcess>( Processes ) );
	}

	private readonly Dictionary<long, AccountIndex> accounts = new();
	private TransferHistory indexedHistory;
	private TransferJournal transfers;
	private TransferJournal Transfers => transfers ??= new( Files, Read, CreateTracked, ValidateStoredIdentity, ListedFiles );
	private bool inUse;
	private int decodedEntries;
	internal int DecodedRows => decodedEntries + (transfers?.Decoded ?? 0);

	// A single append-only writer owns this directory for its lifetime. Reservations
	// outlive the bounded account cache and never replace validation of affected rows.
	private readonly HashSet<Guid> propertyIds = new();
	private bool propertyRosterChecked;
	private bool propertyRosterRequired;

	private HashSet<long> PropertyRoster()
	{
		if ( PropertyAccountDirectories() is not { } directories ) return null;
		propertyRosterRequired = true;
		var roster = new HashSet<long>();
		foreach ( var name in directories )
			if ( !long.TryParse( name, out var id ) || id <= 0 || id.ToString() != name || !roster.Add( id ) )
				throw new InvalidOperationException( "Invalid property debit account roster." );
		return roster;
	}

	// The coordinator pauses admission and supplies an independently trusted roster.
	// A failed explicit verification cannot fall back to lazy discovery on a write.
	private enum Verification { Lazy, Roster, Positions, Complete, Reserved }
	private HashSet<Guid> reservedIds;
	private Verification requiredVerification;
	private bool salaryReconciliationRequired;
	private bool RosterBlocked => salaryReconciliationRequired || requiredVerification != Verification.Lazy && !propertyRosterChecked;

	// Only a successful three-array verification creates a generation. Each pass
	// builds a new private map even when the supplied evidence is identical.
	private Dictionary<long, AccountPosition> verifiedPositions;
	private int verifiedTransferCount;
	private SalaryBatch pendingSalaryProof;

	internal Func<bool> CapturePropertyCheckpoint()
	{
		if ( inUse || !propertyRosterChecked || verifiedPositions is not { } observed ) return () => false;
		return () => !inUse && propertyRosterChecked && ReferenceEquals( verifiedPositions, observed );
	}

	internal bool TryVerifyPropertyRoster( long[] expectedAccounts ) =>
		VerifyRoster( Verification.Roster, expectedAccounts, null, null );

	// Evidence comes from outside the journal under inspection. A weaker scan
	// cannot clear this writer's recovery gate after a stronger check is requested.
	internal bool TryVerifyProfileCheckpoint( AccountPosition[] expectedPositions ) =>
		VerifyRoster( Verification.Positions, null, expectedPositions, null );

	internal bool TryVerifyProfileCheckpoint( AccountPosition[] positions, PropertyDebit[] approved ) =>
		VerifyRoster( Verification.Complete, null, positions, approved );

	// Include identities that must never become a posting on this writer, even
	// when they appear in no profile or transfer row. An empty set is explicit.
	internal bool TryVerifyProfileCheckpoint( AccountPosition[] positions, PropertyDebit[] approved, Guid[] nonPostableIds ) =>
		VerifyRoster( Verification.Reserved, null, positions, approved, nonPostableIds );

	private bool VerifyRoster( Verification level, long[] expectedAccounts, AccountPosition[] expectedPositions,
		PropertyDebit[] approved, Guid[] nonPostableIds = null )
	{
		verifiedPositions = null;
		pendingSalaryProof = null;
		if ( inUse || salaryReconciliationRequired ) return false;
		propertyRosterChecked = false;
		if ( level < requiredVerification ) return false;
		requiredVerification = level;
		inUse = true;
		try
		{
			var expected = new Dictionary<long, AccountPosition>();
			if ( level >= Verification.Positions )
			{
				if ( expectedPositions is null ) return false;
				foreach ( var position in expectedPositions )
					if ( position?.Valid != true || !expected.TryAdd( position.Account, position ) ) return false;
			}
			else
			{
				if ( expectedAccounts is null ) return false;
				foreach ( var account in expectedAccounts )
					if ( account <= 0 || !expected.TryAdd( account, null ) ) return false;
			}
			Dictionary<Guid, PropertyDebit> remaining = null;
			if ( level >= Verification.Complete )
			{
				if ( approved is null ) return false;
				remaining = new();
				foreach ( var debit in approved )
					if ( !debit.Valid || !expected.ContainsKey( debit.Before.Account )
						|| !remaining.TryAdd( debit.TransactionId, debit ) ) return false;
			}
			HashSet<Guid> pending = null;
			if ( level == Verification.Reserved )
			{
				if ( nonPostableIds is null ) return false;
				pending = new( nonPostableIds );
				if ( pending.Count != nonPostableIds.Length || pending.Contains( Guid.Empty )
					|| (reservedIds is not null && !pending.IsSupersetOf( reservedIds )) ) return false;
			}
			if ( PropertyRoster() is not { } roster || !roster.SetEquals( expected.Keys ) ) return false;

			var seen = new HashSet<Guid>();
			var valid = true;
			ReplayMany( roster, (account, index, _) =>
			{
				if ( index.Last is null || !expected.TryGetValue( account, out var position )
					|| (level >= Verification.Positions && index.Last != position) ) valid = false;
				// Paired transfer receipts appear on both endpoints. Only a collision
				// involving a property identity is a cross-profile conflict here.
				foreach ( var receipt in index.Receipts )
					if ( !seen.Add( receipt ) && propertyIds.Contains( receipt ) ) valid = false;
				foreach ( var (transaction, actual) in index.PropertyDebits )
				{
					if ( !seen.Add( transaction ) ) valid = false;
					if ( remaining is not null && (!remaining.Remove( transaction, out var match ) || match != actual) )
						valid = false;
				}
			} );
			if ( !valid || remaining?.Count > 0 || !roster.IsSupersetOf( indexedHistory.Accounts ) ) return false;
			if ( pending is not null )
			{
				if ( pending.Overlaps( seen ) || pending.Any( indexedHistory.Contains ) ) return false;
				reservedIds = pending;
				verifiedTransferCount = indexedHistory.Count;
				verifiedPositions = expected;
			}
			propertyRosterChecked = true;
			return true;
		}
		finally { inUse = false; }
	}

	// A newly discovered row must also respect the last published reservations.
	// Fail before extending the replay cursor or exposing a conflicting position.
	private void ValidateStoredIdentity( Guid id )
	{
		if ( reservedIds?.Contains( id ) != true ) return;
		propertyRosterChecked = false;
		throw new InvalidOperationException( "Stored posting conflicts with a non-postable identity." );
	}

	private HashSet<long> MutationRoster()
	{
		var roster = PropertyRoster();
		// Legacy-only adapters cannot create property debits.
		if ( roster is null && (propertyRosterRequired || propertyIds.Count != 0) )
			throw new InvalidOperationException( "Property roster unavailable." );
		return roster;
	}

	private bool IsPropertyIdentity( Guid receipt ) =>
		propertyIds.Contains( receipt ) || reservedIds?.Contains( receipt ) == true;

	private Entry Decode( int sequence, string json )
	{
		decodedEntries++;
		try
		{
			var entry = JsonSerializer.Deserialize<Entry>( json, Options )
				?? throw new InvalidOperationException( $"Empty profile receipt at {sequence}" );
			if ( entry.Version is 3 or 4 or 5 or 6 or 8 or 9 && JsonSerializer.Serialize( entry, Options ) != json )
				throw new InvalidOperationException( $"Noncanonical profile debit at {sequence}" );
			return entry;
		}
		catch ( JsonException e )
		{
			throw new InvalidOperationException( $"Unreadable profile receipt at {sequence}", e );
		}
	}

	private static Entry DebitEntry( PropertyDebit request ) =>
		new()
		{
			Version = 3, Account = request.Before.Account, Sequence = checked(request.Before.Sequence + 1),
			Receipt = request.PostingId, Balance = request.Before.Balance - request.Price,
			Credit = 0, Debit = request.Price, PropertyTransaction = request.TransactionId, PropertyBefore = request.Before,
			PropertyDigest = Convert.ToBase64String( SHA256.HashData( JsonSerializer.SerializeToUtf8Bytes( request, Options ) ) )
		};

	private readonly record struct ItemDebit( AccountPosition Before, string ProductId, int Held, Guid Receipt );

	private static Entry InventoryEntry( AccountPosition before, string productId, int held, Guid receipt ) =>
		new()
		{
			Version = 4, Account = before.Account, Sequence = checked(before.Sequence + 1), Receipt = receipt,
			Balance = before.Balance, Credit = 0, ProductId = productId,
			InventoryDigest = Convert.ToBase64String( SHA256.HashData( JsonSerializer.SerializeToUtf8Bytes(
				new ItemDebit( before, productId, held, receipt ), Options ) ) )
		};

	private static void Validate( Entry entry, long account, int sequence, AccountIndex index )
	{
		var previous = index.Last?.Balance ?? 0;
		var legacy = entry.PropertyTransaction is null && entry.PropertyBefore is null && entry.PropertyDigest is null && entry.InventoryDigest is null
			&& entry.CashKind is null && entry.Amount is null && entry.Fee is null && entry.Reference is null && entry.Cash is null && entry.Time is null && entry.Stage is null && entry.Items is null;
		bool valid = entry.Version switch
		{
			1 => legacy && entry.Debit is null && entry.ProductId is null && entry.Credit >= 0
				&& (sequence == 0 || entry.Credit > 0) && entry.Balance - entry.Credit == previous,
			// A bank-only purchase is valid only when the account held no cash (cash always pays first).
			2 => legacy && sequence > 0 && entry.Credit == 0 && entry.Debit is > 0 && index.Cash == 0
				&& entry.Balance == previous - entry.Debit.Value && Purchase.ValidProduct( entry.ProductId ),
			3 => entry.PropertyBefore == index.Last && entry.PropertyTransaction is { } id
				&& entry.Debit is { } price && !index.PropertyDebits.ContainsKey( id ) && !index.Receipts.Contains( id )
				&& new PropertyDebit( entry.PropertyBefore, id, entry.Receipt, price ) is { Valid: true } debit
				&& DebitEntry( debit ) == entry,
			4 => sequence > 0 && index.Last is not null && Purchase.ValidProduct( entry.ProductId )
				&& index.Holdings.TryGetValue( entry.ProductId, out var held ) && held > 0
				&& InventoryEntry( index.Last, entry.ProductId, held, entry.Receipt ) == entry,
			5 => sequence > 0 && index.Last is not null && entry.CashKind is { } kind && entry.Amount is { } amount
				&& entry.Fee is { } fee && entry.Reference is { } reference && entry.Time is { } time
				&& CashEntry( index, kind, amount, fee, entry.Receipt, reference, time ) == entry,
			6 => sequence > 0 && entry.Amount is { } cashShare && entry.Debit is { } bankShare
				&& PurchaseEntry( index, entry.ProductId, (long)cashShare + bankShare, entry.Receipt ) is { Version: 6 } rebuilt && rebuilt == entry,
			8 => ValidItemCredit( entry, sequence, index ),
			9 => ValidProcess( entry, sequence, index ),
			_ => false
		};
		if ( !valid || entry.Account != account || entry.Sequence != sequence || entry.Balance < 0
			|| (sequence == 0) != (entry.Receipt == Guid.Empty) || index.PropertyDebits.ContainsKey( entry.Receipt )
			|| !index.Receipts.Add( entry.Receipt ) )
			throw new InvalidOperationException( $"Invalid or repeated profile receipt at {sequence}" );
	}

	private void Publish( AccountIndex index, Entry entry, string json )
	{
		index.Rows.Add( $"{entry.Sequence}.json", json );
		if ( entry.Version == 4 )
		{
			var remaining = index.Holdings[entry.ProductId] - 1;
			if ( remaining == 0 ) index.Holdings.Remove( entry.ProductId );
			else index.Holdings[entry.ProductId] = remaining;
		}
		if ( entry.Version is 2 or 6 )
			index.Holdings[entry.ProductId] = checked(index.Holdings.GetValueOrDefault( entry.ProductId ) + 1);
		if ( entry.Version == 6 ) index.Cash = entry.Cash.Value;
		if ( entry.Version == 3 )
		{
			var id = entry.PropertyTransaction.Value;
			propertyIds.Add( id );
			propertyIds.Add( entry.Receipt );
			index.PropertyDebits.Add( id, new( entry.PropertyBefore, id, entry.Receipt, entry.Debit.Value ) );
		}
		if ( entry.Version == 5 ) PublishCash( index, entry );
		if ( entry.Version == 8 ) PublishItemCredit( index, entry );
		if ( entry.Version == 9 ) PublishProcess( index, entry );
		index.Last = new( entry.Account, entry.Sequence, entry.Balance, entry.Receipt );
	}

	// v1 files remain unchanged. A transfer consumes one logical sequence in each
	// account, backed by the same intent file instead of independent profile writes.
	private AccountIndex Replay( long account, TransferHistory history, Dictionary<long, AccountIndex> staged = null )
	{
		if ( account <= 0 ) throw new InvalidOperationException( "Invalid profile account" );
		if ( journalTampered ) throw new InvalidOperationException( "Profile journal changed during session" );
		if ( staged is null && !ReferenceEquals( indexedHistory, history ) )
		{
			accounts.Clear();
			indexedHistory = history;
		}
		var directory = DirectoryFor( account );
		var listing = ListedFiles( directory );
		// A writer-kept set is used as is; it only changes by this writer's creates (outside changes fail VerifyListing).
		var warm = listing is IReadOnlySet<string>;
		IReadOnlySet<string> files;
		if ( listing is IReadOnlySet<string> set ) files = set;
		else
		{
			var names = listing.ToArray();
			var listed = new HashSet<string>( names, StringComparer.Ordinal );
			if ( listed.Count != names.Length ) throw new InvalidOperationException( "Duplicate profile filenames" );
			files = listed;
		}

		if ( accounts.TryGetValue( account, out var cached ) )
		{
			// Rows verified this session are trusted here (their names must still exist); the rolling verifier re-reads them
			// a few per tick and fails closed on any change (D-78, Docs/Operations/Proposals/TransferHistoryCost.md).
			if ( !warm )
			foreach ( var (name, _) in cached.Rows )
			{
				if ( !files.Contains( name ) )
					throw new InvalidOperationException( "Changed profile receipt during session" );
			}

			// Every stored row matched. Only transfer intents can have changed this
			// account. Check every intervening receipt, including unrelated payments,
			// before advancing the cursor past it.
			// A batch must not advance a cached cursor until its final peer has passed.
			if ( files.Count == cached.Rows.Count && (staged is null || cached.IntentCount == history.Count) )
			{
				while ( cached.IntentCount < history.Count )
				{
					var intent = history.IntentAt( cached.IntentCount );
					if ( cached.Receipts.Contains( intent.Receipt ) || cached.PropertyDebits.ContainsKey( intent.Receipt ) )
						throw new InvalidOperationException( "Repeated transfer receipt" );
					var leg = intent.LegFor( account );
					if ( leg is not null ) Apply( cached, leg );
					cached.IntentCount++;
				}
				return cached;
			}
		}

		var index = new AccountIndex { IntentCount = history.Count };
		var legs = history.For( account );
		var count = checked(files.Count + (legs?.Count ?? 0));
		for ( int sequence = 0; sequence < count; sequence++ )
		{
			var name = $"{sequence}.json";
			var present = files.Contains( name );
			if ( legs is not null && legs.TryGetValue( sequence, out var leg ) )
			{
				if ( present ) throw new InvalidOperationException( $"Conflicting sequence at {sequence}" );
				Apply( index, leg );
				continue;
			}

			if ( !present ) throw new InvalidOperationException( $"Missing profile receipt at {sequence}" );
			// A new local row requires ordered replay. Reuse only text that was
			// already compared to storage during this very call.
			var json = cached is not null && cached.Rows.TryGetValue( name, out var verified )
				? verified : Read( $"{directory}/{name}" );
			ReplayEntry( account, sequence, json, index, history );
		}
		Remember( staged ?? accounts, account, index );
		return index;
	}

	private void ReplayEntry( long account, int sequence, string json, AccountIndex index, TransferHistory history )
	{
		var next = Decode( sequence, json );
		ValidateStoredIdentity( next.Receipt );
		if ( next.PropertyTransaction is { } transaction ) ValidateStoredIdentity( transaction );
		Validate( next, account, sequence, index );
		if ( history.Contains( next.Receipt ) || (next.PropertyTransaction is { } id && history.Contains( id )) )
			throw new InvalidOperationException( "Transfer receipt reused for profile entry" );
		Publish( index, next, json );
	}

	private static void Remember( Dictionary<long, AccountIndex> cache, long account, AccountIndex index )
	{
		if ( cache.Count >= 256 ) cache.Clear();
		cache[account] = index;
	}

	private static void Apply( AccountIndex index, TransferLeg leg )
	{
		if ( index.Last != leg.Before || !index.Receipts.Add( leg.After.Receipt ) )
			throw new InvalidOperationException( "Transfer conflicts with profile" );
		// A cash leg (version 2 intent) moves carried cash; Transfer.PlanCash already kept the bank balance. A business
		// leg (version 3) moves bank by Delta, already in After, and cash by CashDelta.
		if ( leg.CashChange != 0 )
		{
			var cash = (long)index.Cash + leg.CashChange;
			if ( cash is < 0 or > int.MaxValue ) throw new InvalidOperationException( "Cash transfer exceeds held cash" );
			index.Cash = (int)cash;
		}
		index.Last = leg.After;
	}

	public bool TryAppend( Transfer pair ) => pair?.Valid == true && TryAppendLinked( LinkedIntent.From( pair ) );

	// Activity log (Docs/Logging.md); compiles away where not implemented.
	partial void LogRow( Entry entry );
	partial void LogLinked( LinkedIntent pair );

	private bool TryAppendLinked( LinkedIntent pair )
	{
		var done = AppendLinked( pair );
		if ( done ) LogLinked( pair );
		return done;
	}
	// One pair or business entry. Every profile leg must follow its account's current position.
	private bool AppendLinked( LinkedIntent pair )
	{
		if ( inUse || RosterBlocked || pair is null ) return false;
		inUse = true;
		try
		{
			if ( !propertyRosterChecked && pair.Receipt != Guid.Empty && MutationRoster() is { } roster )
				return AppendWithRoster( pair, roster );
			if ( IsPropertyIdentity( pair.Receipt ) ) return false;
			verifiedPositions = null;
			return Transfers.Append( pair, history =>
			{
				var seen = new HashSet<long>();
				foreach ( var leg in pair.Legs )
					foreach ( var account in history.LinkedAccounts( leg.Before.Account ) )
						if ( seen.Add( account ) ) Replay( account, history );
			} );
		}
		finally { inUse = false; }
	}

	// The first unswept transfer already needs a complete roster replay. Keep
	// only the endpoints and potential collisions through this exclusive call.
	private bool AppendWithRoster( LinkedIntent pair, HashSet<long> roster )
	{
		var endpoints = new Dictionary<long, AccountIndex>();
		foreach ( var leg in pair.Legs )
		{
			roster.Add( leg.Before.Account );
			endpoints[leg.Before.Account] = null;
		}
		var collisions = new HashSet<long>();
		var staged = new Dictionary<long, AccountIndex>();
		if ( !Transfers.IsCurrent( indexedHistory ) ) accounts.Clear();

		return Transfers.AppendWithRoster( pair, roster, (account, history) =>
		{
			var index = Replay( account, history, staged );
			if ( endpoints.ContainsKey( account ) ) endpoints[account] = index;
			if ( index.Receipts.Contains( pair.Receipt ) ) collisions.Add( account );
		}, history =>
		{
			indexedHistory = history;
			foreach ( var (account, index) in staged ) Remember( accounts, account, index );
			propertyRosterChecked = true;
			return !IsPropertyIdentity( pair.Receipt );
		}, history =>
		{
			// Only the proposed intent joins its components. Reject an existing
			// receipt on any side, including non-endpoint peers.
			if ( collisions.Count != 0 && pair.Legs.Any( leg => collisions.Overlaps( history.LinkedAccounts( leg.Before.Account ) ) ) )
				throw new InvalidOperationException( "Repeated transfer receipt" );
			foreach ( var leg in pair.Legs )
			{
				var index = endpoints[leg.Before.Account];
				Apply( index, leg );
				index.IntentCount = history.Count;
			}
		} );
	}

	// A first credit or purchase may need a full property identity scan. Use
	// the position validated by that same scan, even if the bounded cache
	// evicts it before the last peer is checked. Null means a reserved ID.
	private AccountIndex RecoverForMutation( long account, Guid receipt, out TransferHistory history )
	{
		if ( inUse ) throw new InvalidOperationException( "Profile journal already in use" );
		history = null;
		if ( propertyRosterChecked && IsPropertyIdentity( receipt ) ) return null;

		inUse = true;
		try
		{
			verifiedPositions = null;
			AccountIndex position = null;
			if ( !propertyRosterChecked && receipt != Guid.Empty && MutationRoster() is { } roster )
			{
				roster.Add( account );
				ReplayMany( roster, (id, index, _) =>
				{
					if ( id == account ) position = index;
				} );
				propertyRosterChecked = true;
				history = indexedHistory;
			}
			else
			{
				history = Transfers.Recover( pending =>
				{
					foreach ( var peer in pending.LinkedAccounts( account ) )
						if ( peer != account ) Replay( peer, pending );
					position = Replay( account, pending );
				} );
			}
			return IsPropertyIdentity( receipt ) ? null : position;
		}
		finally { inUse = false; }
	}

	public Profile Load( long account ) => LoadMany( account )[account];

	/// <summary>One exclusive recovery. Missing accounts have null values. No caller sees
	/// any snapshots until every requested account and all its linked peers validate.</summary>
	internal IReadOnlyDictionary<long, Profile> LoadMany( params long[] requested )
	{
		if ( inUse ) throw new InvalidOperationException( "Profile journal already in use" );
		if ( requested is null || requested.Length == 0 ) throw new ArgumentException( "Missing profile accounts" );
		var result = new Dictionary<long, Profile>( requested.Length );
		foreach ( var account in requested )
			if ( account <= 0 || !result.TryAdd( account, null ) )
				throw new InvalidOperationException( "Invalid or repeated profile account" );

		inUse = true;
		try
		{
			ReplayMany( result.Keys.ToArray(), (account, index, _) =>
			{
				if ( result.ContainsKey( account ) ) result[account] = Snapshot( index );
			} );
			return result;
		}
		catch
		{
			verifiedPositions = null;
			throw;
		}
		finally { inUse = false; }
	}

	private void ReplayMany( IReadOnlyCollection<long> requested, Action<long, AccountIndex, TransferHistory> collect )
	{
		var staged = new Dictionary<long, AccountIndex>();
		// Keep exact prefix checks unless a failed append invalidated the cached history.
		if ( !Transfers.IsCurrent( indexedHistory ) ) accounts.Clear();
		indexedHistory = Transfers.RecoverAccounts( requested, (account, history) =>
		{
			var index = Replay( account, history, staged );
			if ( verifiedPositions is not null && (history.Count != verifiedTransferCount
				|| verifiedPositions.GetValueOrDefault( account ) != index.Last) ) verifiedPositions = null;
			collect( account, index, history );
		} );
		foreach ( var (account, index) in staged ) Remember( accounts, account, index );
	}

	private static Profile Snapshot( AccountIndex index )
	{
		var last = index.Last;
		return last is null ? null : new Profile( 1, last.Account, JobId.Citizen, last.Balance, last.Sequence, last.Receipt )
		{
			Inventory = index.Snapshot(),
			Cash = index.Cash,
			Processes = index.ProcessSnapshot()
		};
	}

	public void Save( Profile profile )
	{
		if ( RosterBlocked ) throw new InvalidOperationException( "Profile roster verification required." );
		var index = RecoverForMutation( profile.Account, profile.Receipt, out var history )
			?? throw new InvalidOperationException( "Reserved property identity" );
		var last = index.Last;
		if ( history.Contains( profile.Receipt ) ) throw new InvalidOperationException( "Reserved transfer receipt" );
		var sequence = index.Receipts.Count;
		var previous = last?.Balance ?? 0;
		if ( profile.Balance < previous ) throw new InvalidOperationException( "Invalid credit" );
		var entry = new Entry
		{
			Version = profile.Version, Account = profile.Account, Sequence = profile.Sequence,
			Receipt = profile.Receipt, Balance = profile.Balance, Credit = profile.Balance - previous
		};
		Append( index, entry );
	}

	public Profile TryPurchase( Profile before, string productId, int cost, int stockLimit, Guid receipt )
	{
		if ( before is null || inUse || RosterBlocked ) return null;
		var index = RecoverForMutation( before.Account, receipt, out var history );
		if ( index is null ) return null;
		var current = index.Last;
		if ( current != new AccountPosition( before.Account, before.Sequence, before.Balance, before.Receipt ) || index.Cash != before.Cash
			|| !Purchase.CanBuy( current, index.Holdings, productId, cost, stockLimit, receipt, index.Cash )
			|| history.Contains( receipt ) || index.Receipts.Contains( receipt ) || index.PropertyDebits.ContainsKey( receipt ) ) return null;

		var entry = PurchaseEntry( index, productId, cost, receipt );
		if ( entry is null ) return null;
		Append( index, entry );
		return before with
		{
			Balance = entry.Balance, Sequence = entry.Sequence, Receipt = receipt, Inventory = index.Snapshot(), Cash = index.Cash
		};
	}

	public Profile TryDebitItem( Profile before, string productId, Guid receipt )
	{
		if ( inUse || RosterBlocked || before is null || !before.ValidFor( before.Account )
			|| before.Account <= 0 || before.Sequence >= int.MaxValue - 1 || receipt == Guid.Empty
			|| !Purchase.ValidProduct( productId ) || before.Inventory is null
			|| !before.Inventory.TryGetValue( productId, out var held ) || held <= 0 ) return null;

		var index = RecoverForMutation( before.Account, receipt, out var history );
		if ( index is null || index.Last != new AccountPosition( before.Account, before.Sequence, before.Balance, before.Receipt )
			|| index.Holdings.GetValueOrDefault( productId ) != held
			|| history.Contains( receipt ) || index.Receipts.Contains( receipt ) || index.PropertyDebits.ContainsKey( receipt ) ) return null;

		var entry = InventoryEntry( index.Last, productId, held, receipt );
		Append( index, entry );
		return before with { Sequence = entry.Sequence, Receipt = receipt, Inventory = index.Snapshot() };
	}

	private static PropertyDebitResult CompareDebit( PropertyDebit request, AccountIndex index, TransferHistory history )
	{
		if ( index.PropertyDebits.TryGetValue( request.TransactionId, out var saved ) )
			return saved == request ? PropertyDebitResult.Repeated : PropertyDebitResult.Conflict;
		if ( history.Contains( request.TransactionId ) || history.Contains( request.PostingId )
			|| index.Receipts.Contains( request.TransactionId ) || index.Receipts.Contains( request.PostingId )
			|| index.PropertyDebits.ContainsKey( request.PostingId ) ) return PropertyDebitResult.Conflict;
		return PropertyDebitResult.Missing;
	}

	/// <summary>Exact historical lookup, independent of subsequent postings. Never creates a row.</summary>
	internal PropertyDebitResult CheckPropertyDebit( PropertyDebit request ) => RecoverDebit( request, out _ );

	/// <summary>Compare against one paused, exclusive replay. Results are observations
	/// in input order. They never authorize writes or survive as a journal cache.</summary>
	internal IReadOnlyList<PropertyDebitResult> CheckPropertyDebits( params PropertyDebit[] requests )
	{
		if ( requests is null || requests.Length is < 1 or > 256 )
			throw new ArgumentException( "Expected 1 to 256 property debit checks.", nameof( requests ) );
		return Array.AsReadOnly( RecoverDebits( requests.ToArray(), out _ ) );
	}

	private PropertyDebitResult RecoverDebit( PropertyDebit request, out AccountIndex buyer ) =>
		RecoverDebits( new[] { request }, out buyer )[0];

	private PropertyDebitResult[] RecoverDebits( PropertyDebit[] requests, out AccountIndex buyer )
	{
		buyer = null;
		var results = new PropertyDebitResult[requests.Length];
		if ( inUse ) return results; // Unavailable
		var anyValid = false;
		for ( var i = 0; i < requests.Length; i++ )
		{
			if ( requests[i].Valid ) anyValid = true;
			else results[i] = PropertyDebitResult.Rejected;
		}
		if ( !anyValid ) return results;

		inUse = true;
		try
		{
			var wasBlocked = RosterBlocked;
			propertyRosterChecked = false;
			if ( PropertyRoster() is not { } roster ) return results;
			if ( verifiedPositions is not null && !roster.SetEquals( verifiedPositions.Keys ) ) verifiedPositions = null;

			for ( var i = 0; i < requests.Length; i++ )
			{
				if ( results[i] == PropertyDebitResult.Rejected ) continue;
				roster.Add( requests[i].Before.Account );
				results[i] = reservedIds is not null && (reservedIds.Contains( requests[i].TransactionId )
					|| reservedIds.Contains( requests[i].PostingId ))
					? PropertyDebitResult.Conflict : PropertyDebitResult.Missing;
			}
			AccountIndex current = null;
			ReplayMany( roster, (account, index, history) =>
			{
				if ( requests.Length == 1 && account == requests[0].Before.Account ) current = index;
				for ( var i = 0; i < requests.Length; i++ )
				{
					if ( results[i] is PropertyDebitResult.Rejected or PropertyDebitResult.Conflict ) continue;
					var request = requests[i];
					var match = CompareDebit( request, index, history );
					if ( match != PropertyDebitResult.Missing )
						results[i] = account == request.Before.Account ? match : PropertyDebitResult.Conflict;
				}
			} );
			propertyRosterChecked = !wasBlocked;
			buyer = current;
			return results;
		}
		finally { inUse = false; }
	}

	PropertyDebitResult IPropertyDebitStore.PostPropertyDebit( PropertyDebit request, IPropertyDebitAuthority authority )
	{
		if ( authority is null || !request.Valid ) return PropertyDebitResult.Rejected;
		if ( inUse || RosterBlocked ) return PropertyDebitResult.Unavailable;
		var authorized = authority.Authorizes( this, request );
		var status = RecoverDebit( request, out var index );
		if ( status != PropertyDebitResult.Missing ) return status;
		if ( !authorized || request.Before != index.Last ) return PropertyDebitResult.Rejected;
		Append( index, DebitEntry( request ) );
		return PropertyDebitResult.Applied;
	}

	// Dormant. The host pauses all other owners (including maintenance) and
	// supplies a non-renewable generation check covering every approved session.
	// Advance and cancellation run on the same serialized host thread.
	internal SalaryBatch BeginSalaryBatch( SalaryPosting[] plan, Func<bool> generationCurrent ) =>
		SalaryBatch.Begin( this, plan, generationCurrent );

	// A fresh, paused writer only. The caller independently authenticates all
	// three arrays before submission and retains the ordered plan for recovery.
	internal SalaryBatch BeginColdSalaryBatch( SalaryPosting[] plan, Func<bool> generationCurrent,
		AccountPosition[] positions, PropertyDebit[] approved, Guid[] nonPostableIds ) =>
		SalaryBatch.BeginCold( this, plan, generationCurrent, positions, approved, nonPostableIds );

	// Read-only recovery on a fresh writer. The host independently authenticates
	// the attempted order, expected paid prefix and complete cold positions.
	// Audited describes this observation only. It never authorizes another write.
	internal SalaryBatch BeginColdSalaryAudit( SalaryPosting[] plan, int paidPrefix, Func<bool> generationCurrent,
		AccountPosition[] positions, PropertyDebit[] approved, Guid[] nonPostableIds ) =>
		SalaryBatch.BeginCold( this, plan, generationCurrent, positions, approved, nonPostableIds, paidPrefix );

	internal sealed class SalaryBatch : IDisposable
	{
		private readonly ProfileJournal journal;
		private readonly SalaryPosting[] plan;
		private readonly int? auditPrefix;
		private readonly Func<bool> generationCurrent;
		private readonly Dictionary<long, AccountPosition> signed;
		private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
		private IEnumerator<TransferJournal.ReplayStep> validation;
		private int confirmed;
		private Guid uncertain;
		private bool advancing;
		private bool cancelled;
		private SalaryBatchResult result;

		internal bool IsDrained { get; private set; }
		internal int ConfirmedPrefix => confirmed;
		internal SalaryBatchResult Result => IsDrained ? result : throw new InvalidOperationException( "Salary batch still active." );

		private SalaryBatch( ProfileJournal journal, SalaryPosting[] plan, Func<bool> generationCurrent, Evidence proof = null, int? auditPrefix = null )
		{
			this.journal = journal;
			this.plan = plan.ToArray();
			this.auditPrefix = auditPrefix;
			this.generationCurrent = generationCurrent;
			signed = journal.verifiedPositions ?? new();
			validation = Verify( proof ).GetEnumerator();
		}

		internal static SalaryBatch Begin( ProfileJournal journal, SalaryPosting[] plan, Func<bool> generationCurrent )
		{
			if ( journal.inUse || journal.RosterBlocked || journal.verifiedPositions is not { } signed
				|| plan is not { Length: > 0 and <= 64 } || generationCurrent is null ) return null;

			// Larger rosters may have evicted part of the exact checkpoint. Never
			// substitute a count, timestamp or final balance for the missing rows.
			if ( signed.Count > journal.accounts.Count || !signed.Keys.All( journal.accounts.ContainsKey ) ) return null;
			var batch = new SalaryBatch( journal, plan, generationCurrent );
			journal.inUse = true;
			return batch;
		}

		private sealed record Evidence( AccountPosition[] Positions, PropertyDebit[] Approved, Guid[] Reserved );

		internal static SalaryBatch BeginCold( ProfileJournal journal, SalaryPosting[] plan, Func<bool> generationCurrent,
			AccountPosition[] positions, PropertyDebit[] approved, Guid[] reserved, int? auditPrefix = null )
		{
			// This path never discards an existing cursor, reservation or stronger requirement.
			if ( journal.inUse || journal.RosterBlocked || journal.transfers is not null
				|| journal.requiredVerification != Verification.Lazy || journal.propertyRosterRequired
				|| plan is not { Length: > 0 and <= 64 } || generationCurrent is null
				|| positions is not { Length: > 0 and <= 256 } || positions.Length < plan.Length
				|| approved is null || reserved is null || auditPrefix < 0 || auditPrefix > plan.Length ) return null;

			var proof = new Evidence( positions.ToArray(), approved.ToArray(), reserved.ToArray() );
			var batch = new SalaryBatch( journal, plan, generationCurrent, proof, auditPrefix );
			journal.inUse = true;
			journal.requiredVerification = Verification.Reserved;
			journal.propertyRosterRequired = true;
			journal.pendingSalaryProof = batch;
			return batch;
		}

		private IEnumerable<TransferJournal.ReplayStep> Prepare( Evidence proof, Dictionary<long, SalaryPosting> paid )
		{
			foreach ( var position in proof.Positions )
				yield return new( position?.Valid == true && signed.TryAdd( position.Account, position ) );
			var remaining = new Dictionary<Guid, PropertyDebit>();
			foreach ( var debit in proof.Approved )
				yield return new( debit.Valid && signed.ContainsKey( debit.Before.Account )
					&& remaining.TryAdd( debit.TransactionId, debit ) );
			var reserved = new HashSet<Guid>();
			foreach ( var id in proof.Reserved )
				yield return new( id != Guid.Empty && reserved.Add( id ) );

			foreach ( var step in VerifyDirectories() ) yield return step;
			var transfers = new TransferJournal( journal.Files, journal.Read, journal.CreateTracked, journal.ValidateStoredIdentity, journal.ListedFiles );
			var history = new TransferHistory();
			foreach ( var step in transfers.ReplayCold( history ) ) yield return step;
			foreach ( var account in history.Accounts ) yield return new( signed.ContainsKey( account ) );

			var seen = new HashSet<Guid>();
			var staged = new Dictionary<long, AccountIndex>();
			foreach ( var (account, position) in signed )
			{
				var directory = DirectoryFor( account );
				var names = new HashSet<string>( StringComparer.Ordinal );
				foreach ( var name in journal.Files( directory ) ) yield return new( names.Add( name ) );
				var index = new AccountIndex { IntentCount = history.Count };
				var legs = history.For( account );
				var count = checked(names.Count + (legs?.Count ?? 0));
				yield return new( count > 0 && count - 1 == position.Sequence );
				for ( var sequence = 0; sequence < count; sequence++ )
				{
					var name = $"{sequence}.json";
					var present = names.Contains( name );
					if ( legs is not null && legs.TryGetValue( sequence, out var leg ) )
					{
						if ( present ) { yield return new( false ); yield break; }
						Apply( index, leg );
					}
					else
					{
						if ( !present ) { yield return new( false ); yield break; }
						var json = journal.Read( $"{directory}/{name}" );
						if ( paid is not null && sequence == position.Sequence && paid.TryGetValue( account, out var salary ) )
						{
							if ( index.Last != salary.Before || json != JsonSerializer.Serialize( SalaryEntry( salary ), Options ) )
							{
								yield return new( false, ReadRow: true );
								yield break;
							}
							paid.Remove( account );
						}
						journal.ReplayEntry( account, sequence, json, index, history );
					}
					yield return new( true, ReadRow: true );
				}

				yield return new( index.Last == position );
				foreach ( var receipt in index.Receipts )
					yield return new( !reserved.Contains( receipt ) && (seen.Add( receipt ) || !journal.propertyIds.Contains( receipt )) );
				foreach ( var (transaction, actual) in index.PropertyDebits )
					yield return new( !reserved.Contains( transaction ) && seen.Add( transaction )
						&& remaining.Remove( transaction, out var expected ) && actual == expected );
				staged.Add( account, index );
			}
			yield return new( remaining.Count == 0 && (paid is null || paid.Count == 0) );

			// The exclusive operation still owns the writer. Recheck every stored
			// row via the ordinary bounded preflight before allowing any create.
			foreach ( var (account, index) in staged ) journal.accounts.Add( account, index );
			journal.transfers = transfers;
			journal.indexedHistory = history;
			journal.verifiedTransferCount = history.Count;
			journal.reservedIds = reserved;
			journal.propertyRosterChecked = true;
			journal.verifiedPositions = signed;
			journal.pendingSalaryProof = null;
		}

		private IEnumerable<TransferJournal.ReplayStep> VerifyDirectories()
		{
			var roster = new HashSet<long>();
			foreach ( var name in journal.PropertyAccountDirectories() )
				yield return new( long.TryParse( name, out var account ) && account.ToString() == name
					&& signed.ContainsKey( account ) && roster.Add( account ) );
			yield return new( roster.Count == signed.Count );
		}

		// Each step checks at most one name or row. All cached postings and
		// transfer legs were validated together by the three-array checkpoint.
		private IEnumerable<TransferJournal.ReplayStep> Verify( Evidence proof )
		{
			Dictionary<long, SalaryPosting> paid = null;
			if ( auditPrefix is int count )
			{
				paid = new();
				for ( var i = 0; i < count; i++ )
					yield return new( plan[i].Valid && paid.TryAdd( plan[i].Before.Account, plan[i] ) );
			}
			if ( proof is not null )
				foreach ( var step in Prepare( proof, paid ) ) yield return step;
			var receipts = new HashSet<Guid>();
			var buyers = new HashSet<long>();
			for ( var i = 0; i < plan.Length; i++ )
			{
				var posting = plan[i];
				if ( !posting.Valid ) { yield return new( false ); yield break; }
				var before = posting.Before;
				var expected = i < auditPrefix
					? new AccountPosition( before.Account, before.Sequence + 1, before.Balance + posting.Net, posting.Receipt )
					: before;
				yield return new( buyers.Add( before.Account )
					&& signed.GetValueOrDefault( before.Account ) == expected
					&& receipts.Add( posting.Receipt ) && !journal.IsPropertyIdentity( posting.Receipt )
					&& !journal.indexedHistory.Contains( posting.Receipt ) );
			}

			foreach ( var step in VerifyDirectories() ) yield return step;

			foreach ( var step in journal.Transfers.VerifyFrozenRows( journal.indexedHistory, journal.verifiedTransferCount ) )
				yield return step;

			foreach ( var (account, position) in signed )
			{
				var index = journal.accounts[account];
				yield return new( index.Last == position && index.IntentCount == journal.verifiedTransferCount );
				if ( auditPrefix is int prefix )
				{
					for ( var i = 0; i < plan.Length; i++ )
						if ( i >= prefix || plan[i].Before.Account != account )
							yield return new( !index.Receipts.Contains( plan[i].Receipt ) );
				}
				else yield return new( !index.Receipts.Overlaps( receipts ) );

				var directory = DirectoryFor( account );
				var names = new HashSet<string>( StringComparer.Ordinal );
				foreach ( var name in journal.Files( directory ) )
					yield return new( index.Rows.ContainsKey( name ) && names.Add( name ) );
				yield return new( names.Count == index.Rows.Count );
				foreach ( var (name, json) in index.Rows )
					yield return new( journal.Read( $"{directory}/{name}" ) == json, ReadRow: true );
			}
		}

		private bool Current() => !cancelled && generationCurrent() && !cancelled
			&& (journal.pendingSalaryProof == this || ReferenceEquals( journal.verifiedPositions, signed ));

		// Recheck at the actual create boundary and before readback. A loss
		// between these calls leaves precisely this receipt uncertain.
		private void CheckWrite( Guid receipt )
		{
			if ( !Current() ) throw new OperationCanceledException();
			uncertain = receipt;
		}

		internal void Advance()
		{
			if ( advancing || IsDrained ) return;
			advancing = true;
			try
			{
				if ( validation is not null )
				{
					var start = clock.Elapsed;
					// Names consume elapsed time. Only content reads spend row slots.
					var rows = 0;
					while ( rows < 32 )
					{
						if ( !Current() ) { cancelled = true; return; }
						if ( !validation.MoveNext() )
						{
							validation.Dispose();
							validation = null;
							if ( auditPrefix is int prefix )
							{
								if ( !Current() ) { cancelled = true; return; }
								confirmed = prefix;
								Finish( SalaryBatchStatus.Audited );
							}
							return;
						}
						var step = validation.Current;
						if ( !step.Valid ) { Finish( SalaryBatchStatus.Rejected ); return; }
						if ( step.ReadRow ) rows++;
						if ( cancelled || (clock.Elapsed - start).TotalMilliseconds >= 2 ) return;
					}
					return;
				}

				if ( !Current() ) { cancelled = true; return; }
				var posting = plan[confirmed];
				journal.AppendExclusive( journal.accounts[posting.Before.Account], SalaryEntry( posting ), CheckWrite );
				uncertain = Guid.Empty;
				confirmed++;
				if ( confirmed == plan.Length ) Finish( SalaryBatchStatus.Completed );
			}
			catch ( Exception )
			{
				cancelled = true;
			}
			finally
			{
				if ( cancelled && !IsDrained )
					Finish( uncertain == Guid.Empty ? SalaryBatchStatus.Stopped : SalaryBatchStatus.Reconcile );
				advancing = false;
			}
		}

		private void Finish( SalaryBatchStatus status )
		{
			advancing = true;
			try { validation?.Dispose(); }
			catch ( Exception ) { status = SalaryBatchStatus.Stopped; }
			validation = null;
			result = new( status, confirmed, uncertain );
			journal.verifiedPositions = null;
			journal.pendingSalaryProof = null;
			if ( status != SalaryBatchStatus.Completed )
			{
				journal.propertyRosterChecked = false;
				journal.salaryReconciliationRequired = true;
			}
			journal.inUse = false;
			IsDrained = true;
			advancing = false;
		}

		internal void Cancel()
		{
			if ( IsDrained ) return;
			cancelled = true;
			if ( !advancing ) Finish( SalaryBatchStatus.Stopped );
		}

		public void Dispose() => Cancel();
	}

	private static Entry SalaryEntry( SalaryPosting posting ) => new()
	{
		Version = 1, Account = posting.Before.Account, Sequence = posting.Before.Sequence + 1,
		Receipt = posting.Receipt, Balance = posting.Before.Balance + posting.Net, Credit = posting.Net
	};

	// Paused, exclusive writer only. Salary policy, eligibility and session state
	// stay outside storage. Never carry a validated graph into another operation.
	internal SalaryBatchResult PostSalaryBatch( SalaryPosting[] plan )
	{
		if ( inUse || RosterBlocked || verifiedPositions is not { } signed
			|| plan is not { Length: > 0 and <= 64 } ) return default;

		inUse = true;
		try
		{
			var postings = plan.ToArray();
			var targets = new Dictionary<long, AccountIndex>();
			var receipts = new HashSet<Guid>();
			foreach ( var posting in postings )
			{
				if ( !posting.Valid || !targets.TryAdd( posting.Before.Account, null )
					|| signed.GetValueOrDefault( posting.Before.Account ) != posting.Before
					|| !receipts.Add( posting.Receipt ) ) return default;
			}

			if ( PropertyRoster() is not { } roster || !roster.SetEquals( signed.Keys ) ) return default;
			var collision = false;
			ReplayMany( roster, (account, index, _) =>
			{
				if ( targets.ContainsKey( account ) ) targets[account] = index;
				if ( receipts.Overlaps( index.Receipts ) ) collision = true;
			} );
			if ( !ReferenceEquals( verifiedPositions, signed ) || collision
				|| receipts.Overlaps( propertyIds ) || receipts.Overlaps( reservedIds )
				|| receipts.Any( indexedHistory.Contains ) || !roster.IsSupersetOf( indexedHistory.Accounts )
				|| targets.ContainsValue( null ) ) return default;

			for ( var i = 0; i < postings.Length; i++ )
			{
				var posting = postings[i];
				try
				{
					AppendExclusive( targets[posting.Before.Account], SalaryEntry( posting ) );
				}
				catch
				{
					// A create may have committed despite a missing acknowledgement.
					// Retire this writer. Only cold replay can distinguish the two prefixes.
					salaryReconciliationRequired = true;
					propertyRosterChecked = false;
					return new( SalaryBatchStatus.Reconcile, i, posting.Receipt );
				}
			}
			return new( SalaryBatchStatus.Completed, postings.Length, Guid.Empty );
		}
		finally
		{
			verifiedPositions = null;
			inUse = false;
		}
	}

	private void Append( AccountIndex index, Entry entry )
	{
		verifiedPositions = null;
		inUse = true;
		try { AppendExclusive( index, entry ); }
		finally { inUse = false; }
	}

	private void AppendExclusive( AccountIndex index, Entry entry, Action<Guid> checkWrite = null )
	{
		try
		{
			var sequence = index.Receipts.Count;
			Validate( entry, entry.Account, sequence, index );
			var path = PathFor( entry.Account, sequence );
			var bytes = JsonSerializer.SerializeToUtf8Bytes( entry, Options );
			checkWrite?.Invoke( entry.Receipt );
			CreateTracked( path, bytes );
			checkWrite?.Invoke( entry.Receipt );
			// No reopen of the new file (D-78 follow-up): the written text is trusted; the rolling verifier re-reads it within one cycle.
			var json = System.Text.Encoding.UTF8.GetString( bytes );
			checkWrite?.Invoke( entry.Receipt );
			if ( Decode( sequence, json ) != entry ) throw new InvalidOperationException( "Profile write failed" );
			Publish( index, entry, json );
			LogRow( entry );
		}
		catch
		{
			// An unacknowledged create may have persisted both identities.
			if ( entry.Version == 3 ) propertyRosterChecked = false;
			accounts.Remove( entry.Account );
			throw;
		}
	}
}
