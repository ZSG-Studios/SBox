// U5-20: worn armour stays worn after a rejoin, a death, a restart and a failed save.
using DarkRPNext;

var passed = 0;
var failed = 0;
void Check( bool ok, string name )
{
	if ( ok ) passed++;
	else { failed++; Console.WriteLine( $"FAIL {name}" ); }
}

// An account that already wears a 50-point vest.
long Wearer( long account )
{
	var worn = DrnEquipmentState.Empty.Equip( "armor", "qa.vest", Guid.Empty, 1, _ => 50, Guid.NewGuid, out _ );
	DrnEquipmentStore.TryCommit( account, 0, worn.Encode(), out _ );
	return account;
}
int Stored( long account ) => DrnEquipmentStore.TryRead( account, out _, out var raw )
	&& DrnEquipmentState.Decode( raw )?.InSlot( "armor" ) is { } unit ? unit.Condition : -1;

var game = new GameManager();
var rejoin = Wearer( 2001 );
var (me, pawn) = game.Join( rejoin );
Check( pawn.Armour == 50, "the saved vest is on at spawn" );
game.Hurt( pawn, 30 );
game.Leave( me );
Check( Stored( rejoin ) == 20, "disconnecting saves what the vest had left" );
(me, pawn) = game.Join( rejoin );
Check( pawn.Armour == 20, "a rejoin gives back the worn vest, not a fresh one" );

game.Hurt( pawn, 8 );
game.Die( pawn );
Check( Stored( rejoin ) == 12, "death saves what was left" );
pawn = game.Spawn( me );
Check( pawn.Armour == 12, "the next life gets the worn vest" );

game.Hurt( pawn, 7 );
game.Stop();
Check( Stored( rejoin ) == 5, "a server stop saves a connected player's wear" );
var restarted = new GameManager();
Check( restarted.Join( rejoin ).Pawn.Armour == 5, "after a restart the vest is still worn" );

// Armour worn right through.
var empty = Wearer( 2002 );
var (other, body) = game.Join( empty );
game.Hurt( body, 50 );
game.Leave( other );
Check( Stored( empty ) == 0 && new GameManager().Join( empty ).Pawn.Armour == 0, "a spent vest stays spent after rejoin and restart" );

// The disk fails as the player leaves.
var failing = Wearer( 2003 );
var (third, hurt) = game.Join( failing );
game.Hurt( hurt, 40 );
FileSystem.Data.FailWrites = true;
game.Leave( third );
Check( Stored( failing ) == 50, "with the disk failing the old record is all there is" );
FileSystem.Data.FailWrites = false;
Check( game.Join( failing ).Pawn.Armour == 10, "the same host still remembers the wear at rejoin" );

var later = Wearer( 2004 );
var (fourth, last) = game.Join( later );
game.Hurt( last, 25 );
FileSystem.Data.FailWrites = true;
game.Leave( fourth );
FileSystem.Data.FailWrites = false;
game.Stop();
Check( Stored( later ) == 25 && new GameManager().Join( later ).Pawn.Armour == 25, "a stop writes the loss the disconnect could not" );

Console.WriteLine( $"ArmorRejoin: {passed} passed, {failed} failed" );
return failed == 0 ? 0 : 1;
