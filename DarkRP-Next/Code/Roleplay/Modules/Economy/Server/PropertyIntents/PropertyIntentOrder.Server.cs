#nullable enable
namespace DarkRPNext;

/// <summary>Position projections from validated sources, including BOTH sides of each transfer.</summary>
internal readonly record struct PropertyOrderPosting( AccountPosition Before, AccountPosition After, bool IsTransfer );
internal readonly record struct PropertyOrderTransfer( int Index, Transfer Pair );
internal enum PropertyOrderStatus { Unavailable, Rejected, Unique, Ambiguous }

/// <summary>Order constraints only. A candidate cannot attest to the historical posting order.</summary>
internal sealed class PropertyOrderPlan
{
	private sealed class Node
	{
		internal readonly HashSet<Guid> Successors = new();
		internal int Incoming;
	}

	private readonly Dictionary<Guid, Node> nodes;
	internal Guid Boundary { get; }
	internal PropertyOrderStatus Status { get; }
	internal IReadOnlyList<Guid> Candidate { get; }

	private PropertyOrderPlan( PropertyOrderStatus status, Guid boundary = default,
		Dictionary<Guid, Node>? graph = null, List<Guid>? candidate = null )
	{
		Status = status;
		Boundary = boundary;
		nodes = graph ?? new();
		Candidate = (candidate ?? new List<Guid>()).AsReadOnly();
	}

	/// <summary>Check a separately supplied order, including alternatives to the deterministic candidate.</summary>
	internal bool Compatible( PropertyRecoverySnapshot<Guid> order )
	{
		if ( Boundary == Guid.Empty || order.Boundary != Boundary || order.Rows?.Count != nodes.Count ) return false;
		var seen = new HashSet<Guid>();
		foreach ( var id in order.Rows )
			if ( !nodes.TryGetValue( id, out var node ) || !seen.Add( id ) || node.Successors.Any( seen.Contains ) )
				return false;
		return true;
	}

	internal static PropertyOrderPlan Build( PropertyRecoverySnapshot<PropertyReplayAccount> accounts,
		PropertyRecoverySnapshot<PropertyOrderPosting> postings, PropertyRecoverySnapshot<PropertyOrderTransfer> transfers )
	{
		if ( accounts.Rows == null || postings.Rows == null || transfers.Rows == null
			|| accounts.Boundary != postings.Boundary || transfers.Boundary != accounts.Boundary )
			return new( PropertyOrderStatus.Unavailable );

		var positions = new Dictionary<long, AccountPosition>();
		foreach ( var account in accounts.Rows )
			if ( account.Opening is not { Valid: true, Sequence: 0 } || account.Closing?.Valid != true
				|| account.Opening.Account != account.Closing.Account || !positions.TryAdd( account.Opening.Account, account.Opening ) )
				return new( PropertyOrderStatus.Rejected );

		var graph = new Dictionary<Guid, Node>();
		void Link( Guid before, Guid after )
		{
			if ( before != Guid.Empty && graph[before].Successors.Add( after ) ) graph[after].Incoming++;
		}

		// One node per pair. The original transfer index constrains even unrelated pairs.
		var required = new HashSet<PropertyOrderPosting>();
		var previous = Guid.Empty;
		var index = 0;
		foreach ( var item in transfers.Rows.OrderBy( row => row.Index ) )
		{
			var pair = item.Pair;
			if ( item.Index != index++ || pair?.Valid != true || !graph.TryAdd( pair.Receipt, new() ) )
				return new( PropertyOrderStatus.Rejected );
			required.Add( new( pair.Debit.Before, pair.Debit.After, true ) );
			required.Add( new( pair.Credit.Before, pair.Credit.After, true ) );
			Link( previous, pair.Receipt );
			previous = pair.Receipt;
		}

		foreach ( var row in postings.Rows )
		{
			if ( row.Before?.Valid != true || row.After?.Valid != true || row.Before.Account != row.After.Account
				|| (long)row.Before.Sequence + 1 != row.After.Sequence )
				return new( PropertyOrderStatus.Rejected );
			if ( row.IsTransfer ? !required.Remove( row ) : !graph.TryAdd( row.After.Receipt, new() ) )
				return new( PropertyOrderStatus.Rejected );
		}
		if ( required.Count != 0 ) return new( PropertyOrderStatus.Rejected );

		// Sorting by local sequence only advances each account's own cursor.
		foreach ( var row in postings.Rows.OrderBy( row => row.After.Sequence ) )
		{
			if ( positions.GetValueOrDefault( row.Before.Account ) != row.Before )
				return new( PropertyOrderStatus.Rejected );
			Link( row.Before.Receipt, row.After.Receipt );
			positions[row.After.Account] = row.After;
		}
		foreach ( var account in accounts.Rows )
			if ( positions[account.Opening.Account] != account.Closing ) return new( PropertyOrderStatus.Rejected );

		var ready = new SortedSet<Guid>( graph.Keys.Where( id => graph[id].Incoming == 0 ) );
		var candidate = new List<Guid>();
		var status = PropertyOrderStatus.Unique;
		while ( ready.Count > 0 )
		{
			if ( ready.Count > 1 ) status = PropertyOrderStatus.Ambiguous;
			var id = ready.Min;
			ready.Remove( id );
			candidate.Add( id );
			foreach ( var successor in graph[id].Successors )
				if ( --graph[successor].Incoming == 0 ) ready.Add( successor );
		}

		// A cycle may leave a valid-looking prefix. Never expose that prefix.
		if ( candidate.Count != graph.Count ) return new( PropertyOrderStatus.Rejected );
		return new( status, accounts.Boundary, graph, candidate );
	}
}
