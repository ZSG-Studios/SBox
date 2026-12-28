using DarkRPNext;
using Sandbox;

internal static class AddonReplacementChecks
{
	private sealed class Entry( string id, string replaces = null )
	{
		internal string Id { get; } = id;
		internal string Replaces { get; } = replaces;
	}

	internal static void Run( Action<bool, string> check )
	{
		const string id = "harbor.crate";
		const string approved = """{"Approved":["product:harbor.crate"]}""";
		var path = AddonReplacements.ApprovalPath;
		var files = FileSystem.Data.Files;
		var hadFile = files.TryGetValue( path, out var previous );
		var original = new Entry( id );
		var winner = new Entry( id, id );
		var first = new Entry( "harbor.first" );
		var middle = new Entry( "harbor.middle" );
		var last = new Entry( "harbor.last" );
		Entry[] candidates = [first, original, middle, winner, last];

		void ExpectRejected( string kind, Entry[] entries, string detail, string label )
		{
			var result = AddonReplacements.Apply( kind, entries, x => x.Id, x => x.Replaces, out var error );
			check( result is null && error?.Contains( detail, StringComparison.Ordinal ) == true, label );
		}

		try
		{
			files[path] = "{";
			Entry[] undeclared = [first, original, last];
			var unchanged = AddonReplacements.Apply( "product", undeclared, x => x.Id, x => x.Replaces, out var error );
			check( error is null && unchanged?.SequenceEqual( undeclared ) == true,
				"undeclared addon entries keep their order even with a malformed approval file" );

			files.Remove( path );
			ExpectRejected( "product", candidates, "hasn't approved", "missing file refuses declared addon replacement" );
			files[path] = approved;
			var resolved = AddonReplacements.Apply( "product", candidates, x => x.Id, x => x.Replaces, out error );
			check( error is null && resolved?.SequenceEqual( new[] { first, middle, winner, last } ) == true,
				"exact approval replaces only the original and keeps the winner in its mounted order" );

			ExpectRejected( "product", [winner], "nothing to replace", "a declaration requires an original" );
			ExpectRejected( "product", [original, winner, new Entry( id )], "More than one",
				"one declaration cannot replace two originals" );
			ExpectRejected( "product", [winner, new Entry( id, id )], "More than one",
				"multiple declarations cannot replace the same addon entry" );
			ExpectRejected( "product", [original, new Entry( id, "harbor.other" )], "must equal its own ID",
				"mismatched replacement ID is rejected despite approval" );
			ExpectRejected( "vehicle", candidates, "hasn't approved", "approval for the same ID in another kind does not authorize replacement" );

			files[path] = """{"Approved":[]}""";
			ExpectRejected( "product", candidates, "hasn't approved", "revocation applies at the next replacement resolution" );
			files[path] = "{";
			ExpectRejected( "product", candidates, "is not valid JSON", "malformed approval file rejects replacement" );
			files[path] = """{"Approved":["unknown:harbor.crate"]}""";
			ExpectRejected( "unknown", candidates, "with a known kind", "unsupported addon replacement kind is rejected" );
		}
		finally
		{
			if ( hadFile ) files[path] = previous;
			else files.Remove( path );
		}
	}
}
