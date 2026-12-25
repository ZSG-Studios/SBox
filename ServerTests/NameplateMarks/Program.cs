var failures = 0;
void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }

var owner = new Connection();
var plate = new Plate { Shown = owner, Player = new global::Player() };
var pawn = plate.Player.GameObject;
var voice = new Sandbox.Voice { GameObject = pawn };
pawn.Components.Voice = voice;
string Marks() => string.Join( "+", plate.Marks( owner ) );
RealTime.NowDouble = 100;

voice.LastPlayed = 10;
Check( Marks() == "", "silent: no mark" );
var quiet = plate.Hash();
voice.LastPlayed = 0.1f;
Check( Marks() == "graphic_eq", "talking: the speaking mark" );
Check( plate.Hash() != quiet, "talking changes the plate's build hash, so it redraws" );
voice.LastPlayed = 0.6f;
Check( Marks() == "" && plate.Hash() == quiet, "half a second after the last audio the mark is gone" );

voice.LastPlayed = 0.1f;
voice.Active = false;
Check( Marks() == "", "a switched-off voice component shows nothing" );
voice.Active = true;
voice.GameObject = new GameObject { Owner = new global::Player() };
Check( Marks() == "", "another pawn's voice under the same root shows nothing" );
voice.GameObject = pawn;
pawn.Components.Voice = null;
Check( Marks() == "", "no voice component: no mark" );
pawn.Components.Voice = voice;
owner.SteamId = new SteamId( 1, SteamId.AccountTypes.Other );
Check( Marks() == "", "not an individual account: no speaking mark" );
owner.SteamId = new SteamId( 76561198000000001, SteamId.AccountTypes.Individual );

voice.LastPlayed = 10;
quiet = plate.Hash();
DarkRPNext.DrnComms.MarkSpoke( owner.Id, 4 );
Check( Marks() == "chat_bubble" && plate.Hash() != quiet, "just spoke: the chat mark, and the plate redraws" );
voice.LastPlayed = 0.1f;
Check( Marks() == "graphic_eq+chat_bubble", "talking and just spoke show both" );
voice.LastPlayed = 10;
RealTime.NowDouble = 103.9;
Check( Marks() == "chat_bubble", "still there inside the pulse" );
RealTime.NowDouble = 104;
Check( Marks() == "" && plate.Hash() == quiet, "gone when the pulse ends, and the plate redraws" );

Console.WriteLine( failures == 0 ? "NameplateMarks passed" : $"NameplateMarks: {failures} failed" );
return failures;
