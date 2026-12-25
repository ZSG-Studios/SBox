using System.Text.RegularExpressions;

// Repo-wide source rules over Code/Roleplay (Server v2's P-38 and P-39). They run in this net11.0 suite, so they need no
// pwsh and no Roslyn: plain text scans with a parse-count guard, so a declaration the scan cannot read fails instead
// of passing unseen.
internal static class RepoRuleChecks
{
	// Host RPCs whose long or GameObject parameter names a target, never the caller (reviewed 2026-12-19, Server v2).
	// A new long or GameObject parameter fails until it is reviewed and added here.
	static readonly HashSet<string> ReviewedTargets =
	[
		"RegisterEvent:start", "CancelEvent:start", "RequestCashGift:recipient", "ReportTarget:target",
		"RequestBusinessAct:player", "Act:player", "EquipmentRequest:expected", "LayoutRequest:expected",
		"MedicalRequest:target", "RequestPartyAct:player", "RequestPropertyAccessWrite:account",
		"Change:target", "RevokeAll:target",
		// Room rentals: the player offered a room or given rights, and the rent interval (a number, not an identity). The actor is Rpc.Caller.
		"RequestTenancyOnHost:player", "RequestTenancyOnHost:intervalSeconds",
		// Reviewed 2026-12-22: the door to clear. The host takes the player from Rpc.Caller and checks aim, Remover and ownership.
		"RequestRemove:root",
		// Reviewed 2026-12-23: the object on the C card. The host takes the player from Rpc.Caller and checks a live pawn, the
		// scene, city and ownership, then the physgun or tool right (DrnCardActions.Apply; ServerTests/CardActions).
		"Request:target",
		// Reviewed 2026-12-24: the prop whose shares are read. The actor is Rpc.Caller; the host requires a ready builder, rate
		// limits, refuses players, other scenes and props the caller does not own, and replies to the caller alone.
		"RequestShares:target",
	];

	internal static string FindRoot()
	{
		foreach ( var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory } )
			for ( var dir = new DirectoryInfo( start ); dir is not null; dir = dir.Parent )
				if ( Directory.Exists( Path.Combine( dir.FullName, "Code", "Roleplay" ) ) ) return dir.FullName;
		throw new DirectoryNotFoundException( "Code/Roleplay not found above the working or output directory" );
	}

	internal static void Run( Action<bool, string> check )
	{
		var roleplay = Path.Combine( FindRoot(), "Code", "Roleplay" );
		var files = Directory.EnumerateFiles( roleplay, "*.cs", SearchOption.AllDirectories )
			.Where( f => !f.Contains( $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}" ) )
			.ToDictionary( f => Path.GetRelativePath( roleplay, f ).Replace( '\\', '/' ), f => StripComments( File.ReadAllText( f ) ) );

		// P-38: saves go through FileSystem.Data only. No System.IO file or directory API touches disk, and the read-only
		// mounted file system is never written.
		var diskApi = new Regex( @"\b(?:System\.IO\.)?(?:File|Directory)\.(?:Write|Append|Create|Delete|Move|Copy|Open|Replace|Exists|Read|Enumerate|Get)\w*\s*\(|\bnew\s+(?:System\.IO\.)?(?:FileStream|StreamWriter|FileInfo|DirectoryInfo)\s*\(" );
		var mountedWrite = new Regex( @"\bFileSystem\.Mounted\.(?:Write\w*|OpenWrite|CreateDirectory|Delete\w*)\s*\(" );
		var otherRoot = new Regex( @"\bFileSystem\.(?!Data\b|Mounted\b)(\w+)" );
		var disk = files.SelectMany( f => diskApi.Matches( f.Value ).Select( m => $"{f.Key}: {m.Value}" ) ).ToList();
		check( disk.Count == 0, "P-38: no System.IO file or directory API in Code/Roleplay; saves use FileSystem.Data: " + string.Join( "; ", disk ) );
		var mounted = files.SelectMany( f => mountedWrite.Matches( f.Value ).Select( m => $"{f.Key}: {m.Value}" ) ).ToList();
		check( mounted.Count == 0, "P-38: nothing writes to FileSystem.Mounted: " + string.Join( "; ", mounted ) );
		var roots = files.SelectMany( f => otherRoot.Matches( f.Value ).Select( m => $"{f.Key}: {m.Value}" ) ).ToList();
		check( roots.Count == 0, "P-38: only FileSystem.Data (saves) and FileSystem.Mounted (reads) are used: " + string.Join( "; ", roots ) );
		check( files.Values.Count( v => v.Contains( "FileSystem.Data" ) ) >= 10, "P-38: the scan sees the save stores (FileSystem.Data users)" );

		// P-39: a host RPC takes its actor from Rpc.Caller, never from a parameter. No [Rpc.Host] method declares a
		// Connection parameter or a caller-named one, and every long or GameObject parameter is a reviewed target.
		var attribute = new Regex( @"\[Rpc\.Host\b" );
		var method = new Regex( @"\[Rpc\.Host\b[^\]]*\]\s*(?:\[[^\]]*\]\s*)*[\w\s<>]*?\bvoid\s+(?<name>\w+)\s*\((?<args>[^)]*)\)" );
		var declared = files.Sum( f => attribute.Matches( f.Value ).Count );
		var parsed = files.SelectMany( f => method.Matches( f.Value ).Select( m => (File: f.Key, Name: m.Groups["name"].Value, Args: m.Groups["args"].Value) ) ).ToList();
		check( declared > 100 && parsed.Count == declared, $"P-39: every [Rpc.Host] method is read ({parsed.Count} of {declared})" );
		var parameters = parsed.SelectMany( m => m.Args.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries )
			.Select( p => Regex.Match( p, @"^(?:(?:ref|out|in|params)\s+)?(?<type>[\w\.<>\[\]\?]+)\s+(?<name>\w+)" ) )
			.Select( p => (m.File, m.Name, Type: p.Groups["type"].Value, Param: p.Groups["name"].Value) ) ).ToList();
		var connections = parameters.Where( p => p.Type.EndsWith( "Connection" ) ).Select( p => $"{p.File} {p.Name}({p.Param})" ).ToList();
		check( connections.Count == 0, "P-39: no host RPC takes a Connection parameter; the caller is Rpc.Caller: " + string.Join( ", ", connections ) );
		var callerNamed = parameters.Where( p => p.Type is not ("byte" or "bool" or "int" or "float") && Regex.IsMatch( p.Param, "^(caller|actor|sender|requester|invoker|self|me|from)$", RegexOptions.IgnoreCase ) )
			.Select( p => $"{p.File} {p.Name}({p.Param})" ).ToList();
		check( callerNamed.Count == 0, "P-39: no identity-typed host RPC parameter is named as the caller (a byte 'from', like RequestDonation's cash-or-bank source, is not one): " + string.Join( ", ", callerNamed ) );
		var unreviewed = parameters.Where( p => p.Type is "long" or "ulong" or "SteamId" or "GameObject" && !ReviewedTargets.Contains( $"{p.Name}:{p.Param}" ) )
			.Select( p => $"{p.File} {p.Name}({p.Type} {p.Param})" ).ToList();
		check( unreviewed.Count == 0, "P-39: a new account or object parameter on a host RPC must be reviewed as a target, not the caller (RepoRuleChecks.ReviewedTargets): " + string.Join( ", ", unreviewed ) );
	}

	// Comments can name APIs without using them.
	static string StripComments( string text ) =>
		Regex.Replace( text, @"/\*.*?\*/|//[^\n]*", "", RegexOptions.Singleline );
}
