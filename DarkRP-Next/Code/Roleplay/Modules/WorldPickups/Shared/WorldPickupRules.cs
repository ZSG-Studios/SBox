namespace DarkRPNext;

/// <summary>Only world drops are managed by the game. Safeguard owns player-made props.</summary>
public sealed record WorldPickupRules
{
	public static WorldPickupRules Defaults { get; } = new();
	public bool Enabled { get; init; } = true;

	// World pickups (dropped cash and other IDrnSafePickup objects)
	/// <summary>Registered pickups are non-solid to players, harmless, speed-capped, merged, capped per area and despawned.</summary>
	public bool Pickups { get; init; } = true;
	/// <summary>Seconds a pickup lies in the world before it is removed. 0 never removes it for age.</summary>
	public int PickupLifetime { get; init; } = 300;
	/// <summary>Pickups of the same kind that come to rest this close (units) merge into the older one. 0 never merges.</summary>
	public int PickupMergeRadius { get; init; } = 64;
	/// <summary>The radius (units) of the area <see cref="PickupsPerArea"/> counts in. 0 turns the area cap off.</summary>
	public int PickupAreaRadius { get; init; } = 512;
	/// <summary>Most pickups in one area; beyond it the newest merge into older ones, else the oldest go. 0 = no limit.</summary>
	public int PickupsPerArea { get; init; } = 10;
	/// <summary>Most pickups on the server; beyond it the oldest go. 0 = no limit.</summary>
	public int MaxPickupsTotal { get; init; } = 200;
	/// <summary>Highest speed (units per second) of a pickup. 0 = no limit.</summary>
	public int PickupMaxSpeed { get; init; } = 400;

	internal bool PickupsOn => Enabled && Pickups;
}
