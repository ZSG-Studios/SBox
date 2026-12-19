namespace DarkRPNext.Client;

/// <summary>Stable option key and plain text shown to the voter.</summary>
public readonly record struct CivicChoice( string Id, string Label );

/// <summary>Immutable local snapshot. Contains no voters, counts or outcome.</summary>
public sealed class CivicBallotView
{
	/// <summary>Opaque ID supplied by the caller.</summary>
	public Guid Id { get; }
	/// <summary>Plain-text question shown above the choices.</summary>
	public string Question { get; }
	/// <summary>Choices in presentation order, copied at creation.</summary>
	public IReadOnlyList<CivicChoice> Choices { get; }
	/// <summary>Exclusive deadline in the local RealTime.NowDouble clock.</summary>
	public double ClosesAt { get; }

	private CivicBallotView( Guid id, string question, CivicChoice[] choices, double closesAt )
	{
		Id = id;
		Question = question;
		Choices = Array.AsReadOnly( choices );
		ClosesAt = closesAt;
	}

	/// <summary>Copies at least two distinct, ordinally keyed choices. Returns false on invalid input.</summary>
	/// <remarks>
	/// Supply a nonempty ballot GUID. Question, keys and labels must be nonblank, trimmed,
	/// and free of control characters and angle brackets. Keys are case-sensitive.
	/// Compute closesAt once as RealTime.NowDouble + remainingSeconds, accounting for transit.
	/// Use a finite positive local deadline, never an absolute remote clock reading.
	/// Creation validates the snapshot. TryOpen checks whether it is still current in time.
	/// </remarks>
	public static bool TryCreate( Guid id, string question, IReadOnlyList<CivicChoice> choices,
		double closesAt, out CivicBallotView view )
	{
		view = null;
		if ( id == Guid.Empty || !Plain( question ) || choices is not { Count: >= 2 } ||
			!double.IsFinite( closesAt ) || closesAt <= 0 ) return false;

		var copy = choices.ToArray();
		var keys = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var choice in copy )
		{
			if ( !Plain( choice.Id ) || !keys.Add( choice.Id ) || !Plain( choice.Label ) ) return false;
		}

		view = new( id, question, copy, closesAt );
		return true;
	}

	private static bool Plain( string value ) => !string.IsNullOrWhiteSpace( value ) &&
		value == value.Trim() && !value.Any( c => char.IsControl( c ) || c is '<' or '>' );
}
