#if !SERVER
using System.Collections.Generic;

namespace DarkRPNext.Client;

public sealed partial class DrnPlayerHud
{
	// On duty for a business (Docs/Business-Plan.md): the role is the player's job while on duty, so the card's job
	// line reads "Clerk · Gun Store" with a work mark in the accent colour. Off duty it shows the city job as before.
	// The host pushes LocalBusinesses on change; the HUD asks once per game manager so a fresh join has it too.
	private static readonly System.WeakReference businessesAskedFor = new( null );

	internal static string DutyTitle( IReadOnlyList<DrnMyBusiness> mine )
	{
		if ( mine == null ) return null;
		foreach ( var business in mine )
		{
			if ( !business.OnDuty ) continue;
			var role = (business.RoleName ?? "").Trim();
			var name = (business.Name ?? "").Trim();
			if ( role.Length == 0 && name.Length == 0 ) return "On duty";
			return role.Length == 0 ? name : name.Length == 0 ? role : $"{role} · {name}";
		}
		return null;
	}

	private static string ReadDuty()
	{
		var manager = GameManager.Current;
		if ( manager == null ) return null;
		if ( !ReferenceEquals( businessesAskedFor.Target, manager ) )
		{
			businessesAskedFor.Target = manager;
			try { GameManager.RequestMyBusinesses(); }
			catch ( System.Exception ) { }
		}
		return DutyTitle( GameManager.LocalBusinesses );
	}
}
#endif
