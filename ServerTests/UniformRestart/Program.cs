// The uniform is put on while the job is held, and nothing about it outlives the server: after a restart the player is a
// citizen (jobs are not saved) and may wear any colour again.
var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }
RpConfig.Current = new object();
var owner = new Connection();

var server = new GameManager();
var pawn = server.Join( owner, "drn.police", tint: 2 );
server.Tick();
Check( server.Required( owner ) == 1 && pawn.PlayerData.ClothingPreset == 1, "on duty the uniform is required and put on" );
pawn.PlayerData.ClothingPreset = 2;
server.Tick();
Check( pawn.PlayerData.ClothingPreset == 1, "another colour is put back" );

var restarted = new GameManager();
var after = restarted.Join( owner, "drn.citizen", tint: 2 );
restarted.Tick();
Check( restarted.Required( owner ) is null && after.PlayerData.ClothingPreset == 2, "after a restart nothing is required or changed" );

pawn = server.Join( owner, "drn.police", tint: 2 );
pawn.Health = 0;
server.Tick();
Check( pawn.PlayerData.ClothingPreset == 2, "a dead player is not dressed" );

Console.WriteLine( failures == 0 ? "UniformRestart passed" : $"UniformRestart: {failures} failed" );
return failures;
