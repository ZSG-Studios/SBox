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
		var write = data.OnWrite;
		const long account = 0x0110_0000_0000_3535;
		const long earlyAccount = 0x0110_0000_0000_3435;
		string Slot( long owner, int slot ) => $"drn_layouts/{owner:X16}/{slot}.layout";
		string[] paths = [Slot( account, 0 ), Slot( account, 1 ), Slot( earlyAccount, 0 ), Slot( earlyAccount, 1 )];
		var previousRows = paths.Where( data.Rows.ContainsKey ).ToDictionary( path => path, path => data.Rows[path] );
		// Off the dedicated host the writer lock always lets a commit through, so the lock's own state can't decide these.
		Application.IsDedicatedServer = false;
		data.AllowDirectories = true;
		var torn = -1;
		var failOpen = false;
		var opens = new List<(string Path, FileMode Mode)>();
		data.OnWrite = ( path, mode ) =>
		{
			opens.Add( (path, mode) );
			if ( failOpen ) throw new IOException( "disk full" );
			if ( mode == FileMode.CreateNew && data.Rows.ContainsKey( path ) ) throw new IOException( "file exists" );
			if ( mode != FileMode.CreateNew && mode != FileMode.Create ) throw new InvalidOperationException( "unexpected layout write mode" );
			return new Landing( data, path, torn );
		};
		try
		{
			foreach ( var path in paths ) data.Rows.Remove( path );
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
			var currentSlot = Slot( account, 0 );
			var olderSlot = Slot( account, 1 );
			var before = data.Rows[currentSlot];
			var older = data.Rows[olderSlot];
			torn = 40;
			check( !DrnLayoutStore.TryCommit( account, 2, third, out var unconfirmed ) && unconfirmed == 0,
				"U2-35: a torn save is not acknowledged" );
			var damaged = data.Rows[olderSlot];
			check( data.Rows[currentSlot] == before && damaged != older && damaged.Length == torn,
				"U2-35: a torn save damages only the older slot" );
			Unchanged( "after the torn save" );
			torn = -1;
			opens.Clear();
			check( !DrnLayoutStore.TryCommit( account, 1, third, out var rejected ) && rejected == 0
				&& opens.Count == 0 && data.Rows[currentSlot] == before && data.Rows[olderSlot] == damaged,
				"U2-35: stale save after a torn write opens neither slot and changes neither row" );
			check( DrnLayoutStore.TryCommit( account, 2, third, out var repaired ) && repaired == 3
				&& opens.SequenceEqual( new[] { (olderSlot, FileMode.Create) } )
				&& data.Rows[currentSlot] == before && data.Rows[olderSlot] != damaged
				&& DrnLayoutStore.TryRead( account, out var repairedRevision, out var repairedPayload )
				&& repairedRevision == 3 && repairedPayload == third,
				"U2-35: retry repairs the torn slot and advances exactly one revision" );

			opens.Clear();
			var earlyCurrentSlot = Slot( earlyAccount, 1 );
			var earlyNextSlot = Slot( earlyAccount, 0 );
			check( DrnLayoutStore.TryCommit( earlyAccount, 0, first, out var earlyFirst ) && earlyFirst == 1
				&& opens.SequenceEqual( new[] { (earlyCurrentSlot, FileMode.CreateNew) } ),
				"U2-35: the first save creates a fresh odd slot" );
			var earlyCurrent = data.Rows[earlyCurrentSlot];
			opens.Clear();
			torn = 40;
			check( !DrnLayoutStore.TryCommit( earlyAccount, 1, second, out var earlyTorn ) && earlyTorn == 0
				&& opens.SequenceEqual( new[] { (earlyNextSlot, FileMode.CreateNew) } )
				&& data.Rows[earlyNextSlot].Length == torn && data.Rows[earlyCurrentSlot] == earlyCurrent
				&& DrnLayoutStore.TryRead( earlyAccount, out var earlyIntact, out var earlyPayload )
				&& earlyIntact == 1 && earlyPayload == first,
				"U2-35: a torn second save leaves revision one intact and readable" );
			opens.Clear();
			torn = -1;
			check( DrnLayoutStore.TryCommit( earlyAccount, 1, second, out var earlyRepair ) && earlyRepair == 2
				&& opens.SequenceEqual( new[] { (earlyNextSlot, FileMode.Create) } )
				&& data.Rows[earlyCurrentSlot] == earlyCurrent
				&& DrnLayoutStore.TryRead( earlyAccount, out var earlySaved, out var earlySavedPayload )
				&& earlySaved == 2 && earlySavedPayload == second,
				"U2-35: retrying the second save overwrites the torn slot and advances to revision two" );

			// With the writer lock held this server is the only writer, so a verified save is served from memory.
			var cached = earlyAccount + 1;
			paths = [.. paths, Slot( cached, 0 ), Slot( cached, 1 )];
			var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
			void DropClaim()
			{
				foreach ( var name in new[] { "held", "refused" } ) typeof( DrnWriterLock ).GetField( name, flags ).SetValue( null, false );
				typeof( DrnWriterLock ).GetField( "blocked", flags ).SetValue( null, null );
				data.Rows.Remove( DrnWriterLock.Path );
			}
			Application.IsDedicatedServer = true;
			try
			{
				DropClaim();
				var made = DrnLayoutStore.TryCommit( cached, 0, first, out _ );
				// The stand-in throws on CreateDirectory while this is off: a later save must not ask for the folder again.
				data.AllowDirectories = false;
				var again = DrnLayoutStore.TryCommit( cached, 1, second, out _ );
				data.AllowDirectories = true;
				check( made && again, "layout cache: two saves under the claim; only the first makes the account's folder" );
				var even = data.Rows[Slot( cached, 0 )];
				var odd = data.Rows[Slot( cached, 1 )];
				data.Rows[Slot( cached, 0 )] = data.Rows[Slot( cached, 1 )] = "garbage";
				check( DrnLayoutStore.TryRead( cached, out var kept, out var keptPayload ) && kept == 2 && keptPayload == second,
					"layout cache: a verified save is read back without opening its files" );
				(data.Rows[Slot( cached, 0 )], data.Rows[Slot( cached, 1 )]) = (even, odd);
				torn = 40;
				check( !DrnLayoutStore.TryCommit( cached, 2, third, out _ ), "layout cache: a torn save is still caught by its read-back" );
				torn = -1;
				data.Rows[Slot( cached, 1 )] = "garbage";
				check( DrnLayoutStore.TryRead( cached, out var reread, out _ ) && reread == 2 && DrnLayoutStore.TryCommit( cached, 2, third, out var after ) && after == 3,
					"layout cache: after a failed save the disk is read again, and the retry lands" );
				DropClaim();
				data.Rows.Remove( Slot( cached, 0 ) );
				data.Rows.Remove( Slot( cached, 1 ) );
				check( DrnLayoutStore.TryRead( cached, out var unheld, out _ ) && unheld == 0, "layout cache: without the claim the disk is what counts" );
				check( DrnWriterLock.TryHold( out _ ) && DrnLayoutStore.TryRead( cached, out var retaken, out _ ) && retaken == 0,
					"layout cache: a claim taken again does not revive what was remembered under the old one" );
			}
			finally { DropClaim(); }
		}
		finally
		{
			data.OnWrite = write;
			data.AllowDirectories = directories;
			Application.IsDedicatedServer = dedicated;
			foreach ( var path in paths )
			{
				if ( previousRows.TryGetValue( path, out var previous ) ) data.Rows[path] = previous;
				else data.Rows.Remove( path );
			}
		}

		// The host's callers: a failed commit answers "Save unconfirmed" and never adopts the unsaved layout or revision.
		var host = source( "GameManager.Loadouts.Server" );
		var stale = host.IndexOf( "if(expected!=current){Send(current,layout,\"Layout changed on another device\");return;}", StringComparison.Ordinal );
		check( stale >= 0 && stale < host.IndexOf( "if(operation==\"use\")", StringComparison.Ordinal )
			&& stale < host.IndexOf( "var edited=layout.Edit(", StringComparison.Ordinal ),
			"U2-34: a stale request returns the current layout before using a shortcut or applying edits" );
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
