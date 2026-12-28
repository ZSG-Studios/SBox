using DarkRPNext;

/// <summary>Host side of the addon command path (H2-17): pace, dispatch through DrnCommandRegistry, reply privately.</summary>
public sealed partial class GameManager
{
	internal const int AddonCommandBurst = 4;
	internal const double AddonCommandRefillSeconds = 0.25;

	private readonly Dictionary<Guid, (double Tokens, double At)> addonCommandBudgets = new();

	private void RunAddonCommand( Connection caller, string name, string[] arguments, Guid ticket )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null ) return;
		Reply( caller, DrnCommandRegistry.Dispatch( caller, name, arguments, TakeAddonCommandBudget ) );
	}

	private bool TakeAddonCommandBudget( Connection actor )
	{
		if ( actor is null || actor.Id == Guid.Empty ) return false;
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) ) return false;
		var (tokens, at) = addonCommandBudgets.TryGetValue( actor.Id, out var budget ) ? budget : (AddonCommandBurst, now);
		if ( now < at ) at = now;
		tokens = Math.Min( AddonCommandBurst, tokens + (now - at) / AddonCommandRefillSeconds );
		if ( tokens < 1 )
		{
			addonCommandBudgets[actor.Id] = (tokens, now);
			return false;
		}
		addonCommandBudgets[actor.Id] = (tokens - 1, now);
		if ( addonCommandBudgets.Count > 512 )
			foreach ( var id in addonCommandBudgets.Keys.Where( id => Connection.Find( id ) is null ).ToArray() ) addonCommandBudgets.Remove( id );
		return true;
	}
}
