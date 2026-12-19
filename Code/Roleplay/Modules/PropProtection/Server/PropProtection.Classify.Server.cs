namespace DarkRPNext;

internal sealed partial class PropProtection
{
	/// <summary>Set by BuildAccess: true for a city-locked fixture (DrnCityLock.IsCity). Unset in the isolated suites.</summary>
	internal static Func<GameObject, bool> IsCity { get; set; }

	/// <summary>Host: the object class of <paramref name="target"/>'s root (Plan.md "Prop protection").</summary>
	internal Api.PropClass Classify( GameObject target )
	{
		if ( !target.IsValid() || target.IsDestroyed ) return Api.PropClass.Unowned;
		var root = target.Root.IsValid() ? target.Root : target;
		if ( root.Tags.Has( "world" ) || root.GetComponent<Terrain>( true ).IsValid() ) return Api.PropClass.World;
		if ( root.Tags.Has( "player" ) || root.GetComponent<Player>( true ).IsValid() || target.FindPlayer().IsValid() )
			return Api.PropClass.Player;
		if ( root.GetComponent<MapInstance>( true ).IsValid() || root.GetComponent<PropertyDoorMarker>( true ).IsValid() )
			return Api.PropClass.Property;
		if ( IsCity?.Invoke( root ) == true ) return Api.PropClass.Server;
		if ( Policy( root ) is { } policy )
		{
			if ( departed.Offline( policy.Owner ) ) return Api.PropClass.Disconnected;
			return policy.Shared ? Api.PropClass.Shared : Api.PropClass.Individual;
		}
		return root.GetComponent<Ownable>( true ).IsValid() ? Api.PropClass.Untracked : Api.PropClass.Unowned;
	}
}
