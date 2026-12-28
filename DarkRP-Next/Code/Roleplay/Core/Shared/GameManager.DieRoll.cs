public sealed partial class GameManager
{
	private static bool ValidRoll( int face, int sides ) =>
		sides is 4 or 6 or 8 or 10 or 12 or 20 or 100 && face >= 1 && face <= sides;

#if SERVER
	private void SendDieRoll( Connection recipient, Guid senderId, int face, int sides = 6 )
	{
		if ( !ValidRoll( face, sides ) || !ProfileReady( recipient ) || recipient.Id == senderId ) return;
		using ( Rpc.FilterInclude( recipient ) )
			ReceiveDieRoll( recipient.Id, senderId, face, sides );
	}
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveDieRoll( Guid recipient, Guid senderId, int face, int sides = 6 )
	{
#if !SERVER
		if ( !ValidRoll( face, sides ) || senderId == recipient || !HasLocalRecipient( recipient )
			|| Connection.Find( senderId ) is not { IsActive: true } ) return;

		var key = sides == 6 ? "drn.social.roll.nearby" : "drn.social.roll.sized";
		var phrase = Game.Language.GetPhrase( key );
		var text = phrase?.Contains( "{face}" ) == true && (sides == 6 || phrase.Contains( "{sides}" ))
			? phrase.Replace( "{face}", face.ToString() ).Replace( "{sides}", sides.ToString() )
			: sides == 6 ? $"Someone nearby rolled a {face}." : $"Someone nearby rolled {face} on a d{sides}.";
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, text, false );
#endif
	}
}
