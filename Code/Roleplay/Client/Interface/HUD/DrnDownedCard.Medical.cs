#if !SERVER
using System;

namespace DarkRPNext.Client;

// GameManager's Medical state and replies exist only on the client (Modules/Medical/Shared/GameManager.Medical.cs).
public partial class DrnDownedCard
{
	private Action<Guid, DrnMedicalAction, DrnMedicalRefusal, string> onResult;

	partial void Listen( bool on )
	{
		onResult ??= ( request, _, refusal, text ) =>
			Answer( request, refusal != DrnMedicalRefusal.None, string.IsNullOrWhiteSpace( text ) ? DrnMedicalText.Reason( refusal ) : text );
		GameManager.MedicalResultReply -= onResult;
		if ( on ) GameManager.MedicalResultReply += onResult;
	}

	partial void Read() => Take( GameManager.LocalDowned );

	partial void Send( int action, Guid request )
	{
		switch ( action )
		{
			case 0: GameManager.RequestEmsCall( request ); break;
			case 1: GameManager.RequestEmsCancel( request ); break;
			default: GameManager.RequestMedicalGiveUp( request ); break;
		}
	}
}
#endif
