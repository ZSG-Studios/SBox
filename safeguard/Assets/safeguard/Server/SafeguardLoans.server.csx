/// <summary>A part a guest with a share of one build has hold of, and what it was joined to when they took it.</summary>
public sealed class SafeguardLoan
{
	public GameObject Part;
	public Guid Guest;
	public Guid Owner;
	/// <summary>The shared build it came from.</summary>
	public GameObject From;
	public List<GameObject> Group;
	public double Until;
}

/// <summary>Picking up a placed part undoes its weld, and with it what a share of one build covers. So that a guest
/// can finish the move, they may go on grabbing that part, and only that: no tool, nothing joined to it.</summary>
public sealed class SafeguardLoans
{
	/// <summary>How long after they last held it.</summary>
	public const double Seconds = 60;

	readonly List<SafeguardLoan> loans = new();

	SafeguardLoan Find( GameObject part, Guid guest ) => loans.FirstOrDefault( x => x.Part == part && x.Guest == guest );

	/// <summary>The guest took hold of a part the share covers now.</summary>
	public void Give( GameObject part, Guid guest, Guid owner, GameObject from, List<GameObject> group, double now )
	{
		var loan = Find( part, guest );
		if ( loan is null ) loans.Add( loan = new SafeguardLoan { Part = part, Guest = guest } );
		loan.Owner = owner;
		loan.From = from;
		loan.Group = group;
		loan.Until = now + Seconds;
	}

	/// <summary>The part with what its owner still has on it, or null when the guest may not grab it. It ends when the
	/// owner joins it to anything that was not on the shared build. <paramref name="stands"/>: share and owner are
	/// as they were.</summary>
	public List<GameObject> Take( GameObject part, Guid guest, SafeguardGroups groups, System.Func<SafeguardLoan, bool> stands, double now )
	{
		if ( Find( part, guest ) is not { } loan ) return null;
		if ( Good( loan, groups, stands, now ) )
		{
			loan.Until = now + Seconds;
			return groups.Of( part, loan.Owner );
		}
		loans.Remove( loan );
		return null;
	}

	/// <summary>Drop what has ended and add the ids of the rest to what this guest's own machine lets them grab.</summary>
	public void Open( Guid guest, SafeguardGroups groups, System.Func<SafeguardLoan, bool> stands, double now, HashSet<Guid> open )
	{
		loans.RemoveAll( x => x.Guest == guest && !Good( x, groups, stands, now ) );
		foreach ( var loan in loans )
			if ( loan.Guest == guest ) open.Add( loan.Part.Id );
	}

	/// <summary>Forget parts that are gone and loans that ran out, also those of players who left.</summary>
	public void Trim( double now ) => loans.RemoveAll( x => !x.Part.IsValid() || now >= x.Until );

	static bool Good( SafeguardLoan loan, SafeguardGroups groups, System.Func<SafeguardLoan, bool> stands, double now ) =>
		loan.Part.IsValid() && loan.From.IsValid() && now < loan.Until && stands( loan ) &&
		groups.Of( loan.Part, loan.Owner ).All( x => loan.Group.Contains( x ) );
}
