#if !SERVER
using System;

namespace DarkRPNext.Client;

// GameManager's Medical offer and replies exist only on the client (Modules/Medical/Shared/GameManager.Medical.cs).
public partial class DrnCareOffer
{
	private Action<Guid, DrnMedicalAction, DrnMedicalRefusal, string> onResult;

	partial void Listen( bool on )
	{
		onResult ??= ( request, _, refusal, text ) =>
			Answer( request, refusal != DrnMedicalRefusal.None, string.IsNullOrWhiteSpace( text ) ? DrnMedicalText.Reason( refusal ) : text );
		GameManager.MedicalResultReply -= onResult;
		if ( on ) GameManager.MedicalResultReply += onResult;
	}

	partial void Read() => Take( GameManager.LocalMedicalOffer );

	partial void Keys( ref string accept, ref string decline )
	{
		accept = DrnControls.Label( DrnControl.MedicalAccept );
		decline = DrnControls.Label( DrnControl.MedicalDecline );
	}

	// The keys count only while the offer shows, no answer is in flight and no menu, dialog or reader is above play.
	partial void Poll()
	{
		if ( !Ready || Game.IsMainMenuVisible || DrnUsePrompt.OtherUiOwnsHint( Game.ActiveScene ) || GameManager.LocalMedicalOffer is not { } o ) return;
		var accept = DrnControls.Pressed( DrnControl.MedicalAccept );
		var decline = !accept && DrnControls.Pressed( DrnControl.MedicalDecline );
		if ( accept || decline ) GameManager.RequestMedicalOfferAnswer( o.Id, accept, Begin() );
	}
}
#endif
