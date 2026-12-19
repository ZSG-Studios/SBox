using DarkRPNext;

/// <summary>
/// Keeps PlayerData.PublicBusinessName / PublicBusinessRole in step with business duty (Scoreboard's roster labels). Set on
/// duty, cleared off duty; a reconcile every 2 s also clears players who left, were fired or went off duty without an event,
/// and follows renamed businesses and roles.
/// </summary>
public sealed partial class GameManager
{
	private double nextBusinessLabels;
	// The business each account last went on duty for (from Businesses.DutyChanged).
	private static readonly Dictionary<long, string> dutyLabels = new();

	private void OnBusinessDutyLabel( string id, long account, bool on )
	{
		if ( on ) dutyLabels[account] = id;
		else if ( dutyLabels.TryGetValue( account, out var held ) && held == id ) dutyLabels.Remove( account );
		nextBusinessLabels = 0;
		ReconcileBusinessLabels();
	}

	private static (string Name, string Role)? BusinessLabel( string id, long account )
	{
		if ( Businesses.Get( id ) is not { } record || account <= 0 ) return null;
		var roleId = record.Members?.FirstOrDefault( m => m.Account == account )?.RoleId;
		var role = roleId is not null ? record.Roles?.FirstOrDefault( r => r.Id == roleId )
			: record.Owner == account ? record.Roles?.Where( r => r.Rank == 0 ).FirstOrDefault() : null;
		return role is null ? null : (record.Name ?? "", role.Name ?? "");
	}

	private void ReconcileBusinessLabels()
	{
		var now = RealTime.NowDouble;
		if ( now < nextBusinessLabels || !Application.IsDedicatedServer || !Networking.IsHost ) return;
		nextBusinessLabels = now + 2;
		foreach ( var data in Scene.GetAll<PlayerData>() )
		{
			if ( !data.IsValid() || data.Network.Owner is not { } owner ) continue;
			var account = owner.SteamId.Value;
			(string Name, string Role)? label = null;
			if ( dutyLabels.TryGetValue( account, out var id ) )
			{
				if ( Businesses.IsOnDuty( owner, id ) ) label = BusinessLabel( id, account );
				else dutyLabels.Remove( account );
			}
			data.SetPublicBusiness( label?.Name ?? "", label?.Role ?? "" );
		}
	}
}
