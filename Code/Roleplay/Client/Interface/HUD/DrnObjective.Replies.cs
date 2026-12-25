#if !SERVER
using System;

namespace DarkRPNext.Client;

// GameManager.CurrentObjective and ObjectiveReply exist only on the client (Core/Shared/GameManager.Objective.cs).
public partial class DrnObjective
{
	private Action<Guid, string, string> onReply;

	partial void Listen( bool on )
	{
		onReply ??= ( _, _, _ ) => Answered();
		GameManager.ObjectiveReply -= onReply;
		if ( on ) GameManager.ObjectiveReply += onReply;
	}

	partial void Read( ref string current ) => current = GameManager.CurrentObjective.Text;

	partial void Ask() => GameManager.RequestObjective( Guid.NewGuid() );
}
#endif
