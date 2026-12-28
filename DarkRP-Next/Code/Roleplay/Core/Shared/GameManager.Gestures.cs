using DarkRPNext.Api;

public sealed partial class GameManager
{
#if SERVER
	private void SendGesture( Connection recipient, Guid senderId, string action )
	{
		if ( !ProfileReady( recipient ) || !CivilianGestures.IsSupported( action ) ) return;
		using ( Rpc.FilterInclude( recipient ) )
			ReceiveGesture( recipient.Id, senderId, action );
	}
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGesture( Guid recipient, Guid senderId, string action )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || senderId == recipient
			|| Connection.Find( senderId ) is not { IsActive: true }
			|| CivilianGestures.GetPhraseKey( action ) is not { } key ) return;

		var text = Game.Language.GetPhrase( key );
		if ( string.IsNullOrEmpty( text ) || text == key )
			text = $"Someone nearby {CivilianGestures.GetFallback( action )}.";
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, text, false );
#endif
	}
}