namespace DarkRPNext;

/// <summary>
/// The staff page's way to the prop safety rules. It sits outside the modules so that staff administration does not
/// depend on building protection. Permission, range checks and the audit record are done by the caller.
/// </summary>
public sealed partial class DrnStaffAdmin
{
	partial void SafeguardRules( ref DrnStaffRule[] rows )
	{
		var rules = DrnSafeguardBridge.Rules( Scene );
		if ( rules.Count > 0 ) rows = rules.Select( r => new DrnStaffRule( r.Key, r.Value ) ).ToArray();
	}

	partial void SafeguardSet( string key, int value, ref bool ok ) => ok = DrnSafeguardBridge.SetRule( Scene, key, value );
}
