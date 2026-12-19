#if !SERVER
using System;

namespace DarkRPNext.Client;

// GameManager's party state exists only on the client (Modules/Parties/Shared/GameManager.Parties.cs).
public partial class DrnPartyCard
{
	private Action onChanged;

	partial void Listen( bool on )
	{
		onChanged ??= Answered;
		GameManager.LocalPartyChanged -= onChanged;
		if ( on ) GameManager.LocalPartyChanged += onChanged;
	}

	partial void Read( ref DrnPartyView current, ref bool known )
	{
		known = GameManager.LocalPartyState is not null;
		current = GameManager.LocalParty;
	}

	partial void Ask() => GameManager.RequestPartyState();
}
#endif
