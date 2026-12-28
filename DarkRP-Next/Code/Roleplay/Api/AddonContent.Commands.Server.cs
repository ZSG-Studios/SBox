using System.Linq;
using DarkRPNext.Api;

// Host side of rp_addons: staff with drn.admin.view get the list in their private reply, at most 60 lines.
public sealed partial class GameManager
{
	private const int AddonListLines = 60;

	private void AddonListOnHost( Connection caller, string kind )
	{
		if ( caller is null || !Rp.Server.HasStaffCapability( caller, "drn.admin.view" ) ) return;
		if ( kind.Length > 0 && !Rp.Addons.Kinds.Contains( kind ) )
		{
			Reply( caller, $"Unknown kind \"{kind}\". Use one of: {string.Join( ", ", Rp.Addons.Kinds )}." );
			return;
		}

		var rows = kind.Length > 0 ? Rp.Addons.GetAll( kind ) : Rp.Addons.GetAll();
		if ( rows.Count == 0 )
		{
			Reply( caller, kind.Length > 0 ? $"No {kind} content is loaded." : "No addon content is loaded." );
			return;
		}

		var lines = rows.Take( AddonListLines ).Select( row => row.Error is not null
			? $"{row.Kind} · rejected: {row.Error}"
			: $"{row.Kind} · {row.Id} · {row.Name} · {(row.Source == AddonContentSource.Compiled ? "compiled" : row.Pack ?? "mounted")}" ).ToList();
		if ( rows.Count > AddonListLines ) lines.Add( $"…and {rows.Count - AddonListLines} more. Narrow it with rp_addons <kind>." );
		Reply( caller, string.Join( "\n", lines ) );
	}
}
