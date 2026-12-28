var failures = 0;
void Check( bool ok, string name ) { Console.WriteLine( (ok ? "ok   " : "FAIL ") + name ); if ( !ok ) failures++; }

var game = new GameManager();
var backend = new Backend { manager = game };
DrnMedicalRefusal Pay( int fee ) => backend.Pay( "drn.hospital", null, Connection.Local, fee, Guid.NewGuid() );

game.devCash = 340;
game.Dev.Wallet = 2500;
Check( Pay( 50 ) == DrnMedicalRefusal.None && game.devCash == 290 && game.Dev.Wallet == 2500, "a fee under the cash held leaves the bank alone" );
game.devCash = 100;
Check( Pay( 150 ) == DrnMedicalRefusal.None && game.devCash == 0 && game.Dev.Wallet == 2450, "the bank pays only what the cash does not cover" );
Check( Pay( 2451 ) == DrnMedicalRefusal.NotEnoughMoney && game.Dev.Wallet == 2450, "more than cash and bank together is refused" );
game.devCash = 200;
game.Dev.Wallet = 0;
Check( Pay( 150 ) == DrnMedicalRefusal.None && game.devCash == 50, "cash alone is enough with an empty bank" );

Console.WriteLine( failures == 0 ? "MedicalDevPay passed" : $"MedicalDevPay: {failures} failed" );
return failures == 0 ? 0 : 1;
