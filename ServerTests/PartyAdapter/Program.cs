using DarkRPNext;

var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

const long A = 76561198000000001, B = 76561198000000002, C = 76561198000000003, T = 1000;
const DrnPartyPermission Five = DrnPartyPermission.Physgun | DrnPartyPermission.Tool | DrnPartyPermission.Use | DrnPartyPermission.Doors | DrnPartyPermission.Vehicles;
var folder = Path.Combine( Path.GetTempPath(), "drn-party-adapter-" + Guid.NewGuid().ToString( "N" ) );
var data = new DataFiles( folder );
var policy = PartyPolicy.Parse( "{}" );
// A new store and book on the same folder is what a restarted server does.
PartyBook Start() { var book = new PartyBook( Host.Store( data ) ); book.Load(); return book; }

try
{
	var first = Start();
	Check( first.Loaded && !first.All.Any() && first.Broken.Count == 0, "no folder yet: loads empty" );
	Check( first.Create( A, "Alice", "Day Crew", policy, T ) == DrnPartyRefusal.None
		&& first.SetGrant( A, C, "Cat", Five, policy ) == DrnPartyRefusal.None, "a party and a grant are saved" );
	var id = first.PartyOf( A ).Id;

	var second = Start();
	Check( second.PartyOf( A ) is { } party && party.Id == id && party.Name == "Day Crew" && second.Broken.Count == 0, "D-50: the party is read back from the files" );
	Check( second.Given( A, C, false ) == Five, "D-53: all five granted flags are read back" );
	Check( second.Given( A, B, false ) == DrnPartyPermission.None && second.Given( C, A, false ) == DrnPartyPermission.None, "nobody else gained a grant, and it is one-way" );

	for ( var i = 0; i < 6; i++ ) second.SetGrant( A, C, "Cat", i % 2 == 0 ? DrnPartyPermission.Use : DrnPartyPermission.Doors, policy );
	var grants = Path.Combine( folder, PartyStore.GrantRoot, A.ToString() );
	Check( Directory.GetFiles( grants, "*.json" ).Length == PartyStore.KeepRevisions, "old revisions are deleted from disk" );
	Check( Start().Given( A, C, false ) == DrnPartyPermission.Doors, "the newest revision wins after a restart" );

	Check( second.SetGrant( A, C, "Cat", DrnPartyPermission.None, policy ) == DrnPartyRefusal.None
		&& Start().Given( A, C, false ) == DrnPartyPermission.None, "a withdrawn grant stays withdrawn" );

	// A second writer may not overwrite a revision another one already saved.
	var one = Start();
	var two = Start();
	one.SetGrant( A, C, "Cat", DrnPartyPermission.Use, policy );
	var clash = two.SetGrant( A, C, "Cat", Five, policy );
	Check( clash != DrnPartyRefusal.None && Start().Given( A, C, false ) == DrnPartyPermission.Use, "an existing revision is never overwritten" );

	var newest = Directory.GetFiles( grants, "*.json" ).OrderBy( x => long.Parse( Path.GetFileNameWithoutExtension( x ) ) ).Last();
	File.WriteAllText( newest, "{\"Version\":1,\"Acc" );
	var torn = Start();
	Check( torn.Broken.Count == 1 && torn.Given( A, C, false ) == DrnPartyPermission.None && torn.PartyOf( A ) is not null,
		"a torn newest grant file is left out, with no rollback to an older grant" );
}
finally { if ( Directory.Exists( folder ) ) Directory.Delete( folder, true ); }

Console.WriteLine( failures == 0 ? "PartyAdapter passed" : $"PartyAdapter: {failures} failed" );
return failures;

/// <summary>The part of FileSystem.Data the callbacks use, on a real folder.</summary>
internal sealed class DataFiles( string root ) : DrnStandins.DiskFiles( root );
