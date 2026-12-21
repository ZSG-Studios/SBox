using DarkRPNext;
using Sandbox;
using System.Text.Json;

internal static class ChangesNoticeChecks
{
	internal static void Run( Action<bool, string> check )
	{
		const string path = "darkrp/changes.json";
		const string privateDetail = "qa_private_changes_detail";
		var data = FileSystem.Data;
		var hadFile = data.Files.TryGetValue( path, out var previous );
		var previousNextRead = data.NextRead;
		var previousAfterProbe = data.AfterProbe;
		var previousReads = data.Reads;
		var previousProbes = data.Probes;
		var hadProbe = data.ProbedPaths.Contains( path );
		try
		{
			data.NextRead = null;
			data.AfterProbe = null;
			data.Files.Remove( path );
			check( DrnChangesNotice.Read( out var error ) is null && error is null && data.Reads == previousReads,
				"missing changes file gives no notice, no error and no content read" );

			data.Files[path] = """{"Id":"civic_2.1-patch","Lines":["   First line   ","Second line  "]}""";
			var defaults = DrnChangesNotice.Read( out error );
			check( error is null && defaults is not null && defaults.Id == "civic_2.1-patch"
				&& defaults.Date == "" && defaults.Help == "help"
				&& defaults.Lines.SequenceEqual( new[] { "First line", "Second line" } ),
				"changes notice trims lines and supplies the default Help and Date" );

			var maxId = new string( 'a', 32 );
			var maxDate = new string( 'd', 32 );
			var maxLine = new string( 'x', 160 );
			var optional = JsonSerializer.Serialize( new {
				Id = maxId, Date = " " + maxDate + " ", Help = "city.help",
				Lines = new[] { " " + maxLine + " ", "Two", "Three" }
			} );
			data.Files[path] = optional;
			var bounded = DrnChangesNotice.Read( out error );
			check( error is null && bounded is not null && bounded.Id == maxId && bounded.Date == maxDate
				&& bounded.Help == "city.help" && bounded.Lines.SequenceEqual( new[] { maxLine, "Two", "Three" } ),
				"changes notice accepts the exact limits and a custom Help page" );

			foreach ( var (label, invalid) in new[] {
				("missing ID", """{"Lines":["One"]}"""),
				("uppercase ID", """{"Id":"Civic","Lines":["One"]}"""),
				("long ID", JsonSerializer.Serialize( new { Id = maxId + "a", Lines = new[] { "One" } } )),
				("zero lines", """{"Id":"civic","Lines":[]}"""),
				("four lines", """{"Id":"civic","Lines":["One","Two","Three","Four"]}"""),
				("blank line", """{"Id":"civic","Lines":["   "]}"""),
				("long line", JsonSerializer.Serialize( new { Id = "civic", Lines = new[] { maxLine + "x" } } )),
				("markup", """{"Id":"civic","Lines":["<b>qa_private_changes_detail</b>"]}"""),
				("embedded newline", """{"Id":"civic","Lines":["First\nSecond"]}"""),
				("Unicode line separator", """{"Id":"civic","Lines":["First\u2028Second"]}"""),
				("invalid help page", """{"Id":"civic","Help":"city/help","Lines":["One"]}"""),
				("long date", JsonSerializer.Serialize( new { Id = "civic", Date = maxDate + "d", Lines = new[] { "One" } } )),
				("markup in date", """{"Id":"civic","Date":"<b>Today</b>","Lines":["One"]}"""),
				("duplicate field", """{"Id":"civic","Id":"again","Lines":["One"]}"""),
				("malformed JSON", """{"Id":"civic","Lines":["qa_private_changes_detail"]""")
			} )
			{
				data.Files[path] = invalid;
				check( DrnChangesNotice.Read( out error ) is null && error?.StartsWith( $"Invalid {path}.", StringComparison.Ordinal ) == true
					&& !error.Contains( privateDetail, StringComparison.Ordinal ),
					$"invalid changes notice rejects {label} without exposing file contents or returning a stale notice" );
			}

			data.Files[path] = optional;
			data.NextRead = () => throw new IOException( privateDetail );
			check( DrnChangesNotice.Read( out error ) is null && error == $"Cannot read {path}.",
				"failed storage read returns no notice and a generic error" );
			data.Files[path] = """{"Id":"x","Date":" ","Lines":["x"]}""";
			var repaired = DrnChangesNotice.Read( out error );
			check( error is null && repaired is not null && repaired.Id == "x" && repaired.Date == ""
				&& repaired.Help == "help" && repaired.Lines.SequenceEqual( new[] { "x" } ),
				"a repaired changes file returns only fresh data and clears the error" );
		}
		finally
		{
			if ( hadFile ) data.Files[path] = previous;
			else data.Files.Remove( path );
			data.NextRead = previousNextRead;
			data.AfterProbe = previousAfterProbe;
			data.Reads = previousReads;
			data.Probes = previousProbes;
			if ( !hadProbe ) data.ProbedPaths.Remove( path );
		}
	}
}
