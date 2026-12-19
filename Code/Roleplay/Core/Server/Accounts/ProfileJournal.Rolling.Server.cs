namespace DarkRPNext;

/// <summary>
/// Rolling verifier (D-78, Docs/Operations/Proposals/TransferHistoryCost.md; Coordinator ruling "Transfer history cost").
/// Payments no longer re-read every transfer and cached profile row; instead the host re-reads a few verified rows each tick
/// and compares them byte for byte, wrapping around. On the first changed or missing row the journal is marked tampered and
/// every later replay fails closed, as a mismatch at payment time did before. Cold start, first login after a restart and
/// recovery after a failed write still validate everything.
/// </summary>
internal abstract partial class ProfileJournal
{
	private bool journalTampered;
	private List<(string Path, string Json)> rollingRows;
	private int rollingRowCursor;

	/// <summary>True once a verified row was found changed; every replay then fails closed until restart.</summary>
	internal bool JournalTampered => journalTampered || (transfers?.Tampered ?? false);

	/// <summary>Re-read up to <paramref name="budget"/> verified rows (transfers first, then cached profile rows). False when a
	/// change was found (now or earlier). Skipped while the journal is writing.</summary>
	internal bool VerifyRolling( int budget )
	{
		if ( JournalTampered ) return false;
		if ( inUse || budget <= 0 ) return true;
		var left = budget;
		if ( transfers is { } journal )
		{
			if ( !journal.VerifyRolling( Math.Max( 1, left / 2 ), out var used ) ) return false;
			left -= used;
		}
		if ( left <= 0 ) return true;
		if ( rollingRows is null || rollingRowCursor >= rollingRows.Count )
		{
			rollingRows = accounts.SelectMany( pair => pair.Value.Rows.Select( row => ($"{DirectoryFor( pair.Key )}/{row.Key}", row.Value) ) ).ToList();
			rollingRowCursor = 0;
		}
		for ( ; left > 0 && rollingRowCursor < rollingRows.Count; left-- )
		{
			var (path, json) = rollingRows[rollingRowCursor++];
			string stored;
			try { stored = Read( path ); }
			catch ( Exception ) { stored = null; }
			if ( stored != json )
			{
				journalTampered = true;
				return false;
			}
		}
		return true;
	}

	// D-78 step 4: warm replays read the writer's own name sets instead of listing folders on every payment. A set is
	// seeded by one real listing, then every create this writer makes adds its name; a create that throws drops the set so the
	// next access lists again. VerifyListing compares one folder a call against a real listing and fails closed on any
	// difference, so files added or removed from outside are still caught. Cold start, frozen salary checks and recovery list.
	private readonly Dictionary<string, HashSet<string>> listed = new( StringComparer.Ordinal );
	private int listingCursor;
	internal const int ListedFoldersMax = 1024;

	private IEnumerable<string> ListedFiles( string directory )
	{
		// The set itself (no copy): callers only read it, and never across a create.
		if ( listed.TryGetValue( directory, out var known ) ) return known;
		var names = Files( directory ).ToArray();
		var set = new HashSet<string>( names, StringComparer.Ordinal );
		// Duplicates are left for the caller to refuse; never cache them.
		if ( set.Count != names.Length ) return names;
		if ( listed.Count >= ListedFoldersMax ) listed.Clear();
		listed[directory] = set;
		return names;
	}

	private void CreateTracked( string path, byte[] contents )
	{
		var slash = path.LastIndexOf( '/' );
		var directory = slash < 0 ? "" : path[..slash];
		try { Create( path, contents ); }
		catch
		{
			// The file may or may not exist now: list again next time.
			listed.Remove( directory );
			throw;
		}
		if ( listed.TryGetValue( directory, out var known ) ) known.Add( path[(slash + 1)..] );
	}

	/// <summary>List one known folder (round robin) and compare it with the writer's name set. False, and the journal tampered,
	/// when they differ or the listing fails. Skipped while the journal is writing.</summary>
	internal bool VerifyListing()
	{
		if ( JournalTampered ) return false;
		if ( inUse || listed.Count == 0 ) return true;
		if ( listingCursor >= listed.Count ) listingCursor = 0;
		var (directory, known) = listed.ElementAt( listingCursor++ );
		HashSet<string> actual;
		try { actual = new HashSet<string>( Files( directory ), StringComparer.Ordinal ); }
		catch ( Exception ) { actual = null; }
		if ( actual is not null && actual.SetEquals( known ) ) return true;
		journalTampered = true;
		return false;
	}
}
