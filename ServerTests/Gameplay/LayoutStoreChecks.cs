using System.Text;
using DarkRPNext;

// U2-35: a failed layout save leaves the old layout and revision readable. U2-13: DrnLayoutReconcile.RetireGoneGear
// clears only gear that is truly gone, judged against the complete inventory. Runs the real DrnRevisionStore and
// DrnLayoutStore against the suite's in-memory FileSystem.Data stand-in.
internal static class LayoutStoreChecks
{
	// Captures a write and lands it (whole or torn) when the store disposes the stream.
	private sealed class Landing( SamplerStorage data, string path, int keep ) : MemoryStream
	{
		protected override void Dispose( bool disposing )
		{
			if ( disposing )
			{
				var bytes = ToArray();
				data.Rows[path] = Encoding.UTF8.GetString( bytes, 0, keep < 0 ? bytes.Length : Math.Min( keep, bytes.Length ) );
			}
			base.Dispose( disposing );
		}
	}

	internal static void Run( Action<bool, string> check, Func<string, string> source )
	{
		var data = FileSystem.Data;
		var dedicated = Application.IsDedicatedServer;
		var directories = data.AllowDirectories;
		// Off the dedicated host the writer lock always lets a commit through, so the lock's own state can't decide these.
		Application.IsDedicatedServer = false;
		data.AllowDirectories = true;
		var torn = -1;
		var failOpen = false;
		data.OnWrite = ( path, mode ) => failOpen ? throw new IOException( "disk full" ) : new Landing( data, path, torn );
		try
		{
			const long account = 0x0110_0000_0000_3535;
			var first = new DrnLayout().Edit( "assign", 0, 0, "t:weld", _ => true ).Encode();
			var second = new DrnLayout().Edit( "assign", 1, 0, "t:rope", _ => true ).Encode();
			var third = new DrnLayout().Edit( "assign", 2, 0, "t:balloon", _ => true ).Encode();
			check( DrnLayoutStore.TryRead( account, out var none, out var empty ) && none == 0 && empty == "", "U2-35: an account with no layout reads as revision 0" );
			check( DrnLayoutStore.TryCommit( account, 0, first, out var r1 ) && r1 == 1 && DrnLayoutStore.TryCommit( account, 1, second, out var r2 ) && r2 == 2,
				"U2-35: two saves land as revisions 1 and 2" );

			bool Unchanged( string what )
			{
				var ok = DrnLayoutStore.TryRead( account, out var revision, out var payload ) && revision == 2 && payload == second;
				check( ok, $"U2-35: {what}; the layout still reads revision 2 with the old layout" );
				return ok;
			}

			failOpen = true;
			check( !DrnLayoutStore.TryCommit( account, 2, third, out var r3 ) && r3 == 0, "U2-35: a save whose file can't be opened reports failure" );
			Unchanged( "after the failed open" );
			failOpen = false;

			check( !DrnLayoutStore.TryCommit( account, 1, third, out _ ), "U2-35: a save against a stale revision is refused" );
			Unchanged( "after the stale save" );

			check( !DrnLayoutStore.TryCommit( account, 2, new string( 'x', 4097 ), out _ ) && !DrnLayoutStore.TryCommit( account, 2, "", out _ ),
				"U2-35: an empty or oversized payload is refused before anything is written" );
			Unchanged( "after the refused payloads" );

			// A save torn part-way only ever hits the older slot (revision 1's), never the current one.
			var currentSlot = data.Rows.Keys.Single( k => k.EndsWith( "/0.layout" ) );
			var before = data.Rows[currentSlot];
			torn = 40;
			check( !DrnLayoutStore.TryCommit( account, 2, third, out _ ), "U2-35: a torn save is not acknowledged" );
			check( data.Rows[currentSlot] == before, "U2-35: a torn save never touches the current slot" );
			torn = -1;
			var readable = DrnLayoutStore.TryRead( account, out var tornRevision, out var tornPayload );
			check( !readable || (tornRevision == 2 && tornPayload == second),
				"U2-35: after a torn save the store reads the old layout or reports storage unavailable; it never serves the torn one" );
		}
		finally
		{
			data.OnWrite = null;
			data.AllowDirectories = directories;
			Application.IsDedicatedServer = dedicated;
			foreach ( var key in data.Rows.Keys.Where( k => k.StartsWith( "drn_layouts/" ) ).ToList() ) data.Rows.Remove( key );
		}

		// The host's callers: a failed commit answers "Save unconfirmed" and never adopts the unsaved layout or revision.
		var host = source( "GameManager.Loadouts.Server" );
		check( host.Contains( "if(!DrnLayoutStore.TryCommit(account,current,edited.Encode(),out var saved))\n        {Send(-1,null,\"Save unconfirmed · Reload before editing\");return;}" )
				&& host.Contains( "if(!DrnLayoutStore.TryCommit(account,current,retired.Encode(),out var saved))return;\n            current=saved;layout=retired;" )
				&& host.Contains( "else {Send(-1,null,\"Save unconfirmed · Reload before editing\");return;}" ),
			"U2-35: edits and gear retirement adopt the new layout only after TryCommit succeeds; a failure sends Save unconfirmed" );

		// U2-13: RetireGoneGear against the complete inventory.
		var layout = new DrnLayout();
		string[] keys = ["g:armor.vest", "g:armor.kept", "g:mod.unknown", "w:weapon.pistol", "t:weld", "i:food.apple", "g:armor.helmet"];
		for ( var i = 0; i < keys.Length; i++ ) layout = layout.Edit( "assign", i, 0, keys[i], _ => true );
		check( layout is not null && Enumerable.Range( 0, keys.Length ).All( i => layout[i] == keys[i] ), "U2-13: fixture layout holds every shortcut kind" );
		var owned = new Dictionary<string, int> { ["armor.kept"] = 1, ["armor.helmet"] = 0 };
		bool Known( string product ) => product != "mod.unknown";
		var retired = DrnLayoutReconcile.RetireGoneGear( layout, owned, Known, out var count );
		check( retired is not null && count == 2 && retired[0] == "" && retired[6] == "",
			"U2-13: gear with a known definition and none left (missing or zero) is cleared" );
		check( retired is not null && retired[1] == "g:armor.kept" && retired[2] == "g:mod.unknown" && retired[3] == "w:weapon.pistol"
				&& retired[4] == "t:weld" && retired[5] == "i:food.apple",
			"U2-13: owned gear, gear with no current definition, weapons, tools and consumables are kept" );
		var full = new Dictionary<string, int> { ["armor.vest"] = 1, ["armor.kept"] = 2, ["armor.helmet"] = 1 };
		check( DrnLayoutReconcile.RetireGoneGear( layout, full, Known, out var none2 ) is null && none2 == 0, "U2-13: nothing gone means no change (null)" );
		check( DrnLayoutReconcile.RetireGoneGear( layout, null, Known, out _ ) is null && DrnLayoutReconcile.RetireGoneGear( null, owned, Known, out _ ) is null,
			"U2-13: a missing inventory or layout retires nothing" );
		check( host.Contains( "retired=DrnLayoutReconcile.RetireGoneGear(layout,profile?.Inventory," ) && !host.Contains( "RetireGoneGear(layout,bag" ),
			"U2-13: the host judges gear against the complete saved inventory (profile.Inventory), never a filtered page or the pawn's bag" );
		check( host.Contains( "if(current>0 && RetireGoneGear(session,profile,layout,out var retired,out var count) && CurrentOwner())" )
				&& host.Contains( "if(current>0 && RetireGoneGear(session,profile,layout,out var retired,out _))" ),
			"U2-13: retirement runs only on a saved layout (revision > 0), never on the unsaved starting layout" );
	}
}
