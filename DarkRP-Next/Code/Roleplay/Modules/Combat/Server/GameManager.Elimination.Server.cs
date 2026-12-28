using DarkRPNext;

// U6-10 (Server APIs): the kill feed shows a player's character name when they have one.
public sealed partial class GameManager
{
	partial void ReadEliminationName( Connection connection, ref string name ) =>
		name = connection is not null && ProfileReady( connection ) ? characterNames.Get( connection.Id ) : null;
}
