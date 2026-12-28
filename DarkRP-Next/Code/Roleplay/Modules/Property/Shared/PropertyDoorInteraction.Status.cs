namespace DarkRPNext;

/// <summary>Who holds a property door's title, as last published by the host.</summary>
public enum PropertyDoorOwnership
{
	/// <summary>No published status: property disabled, the door is not bound, or titles are unavailable.</summary>
	Unknown,
	/// <summary>No owner. <see cref="PropertyDoorInteraction.Price"/> is the listed price, or 0 when none is listed.</summary>
	ForSale,
	/// <summary>A player holds the title. <see cref="PropertyDoorInteraction.OwnerName"/> is empty when they are offline.</summary>
	Owned,
	/// <summary>The city holds the title.</summary>
	City,
}

// Read-only door summary for HUD and world hints. Only the host writes it (PropertyDoorStatus.Server.cs);
// clients only read. It grants nothing: every use, lock and purchase is still checked on the host.
public sealed partial class PropertyDoorInteraction
{
	/// <summary>Who holds the title.</summary>
	[Sync( SyncFlags.FromHost )] public PropertyDoorOwnership Ownership { get; private set; }

	/// <summary>Display name of the owner while they are online; empty otherwise.</summary>
	[Sync( SyncFlags.FromHost )] public string OwnerName { get; private set; } = "";

	/// <summary>
	/// Steam ID of the owner while they are online, else 0. Compare with <c>Connection.Local.SteamId</c> to find
	/// your own doors. Offline owners are never identified.
	/// </summary>
	[Sync( SyncFlags.FromHost )] public long OwnerSteamId { get; private set; }

	/// <summary>English property title from the property group, or empty.</summary>
	[Sync( SyncFlags.FromHost )] public string PropertyTitle { get; private set; } = "";

	/// <summary>Listed price in whole dollars, or 0 when none is listed.</summary>
	[Sync( SyncFlags.FromHost )] public int Price { get; private set; }

	/// <summary>The door's lock state as the host sees it.</summary>
	[Sync( SyncFlags.FromHost )] public bool Locked { get; private set; }

	/// <summary>Host only. Writes only values that changed, so unchanged doors send nothing.</summary>
	internal void PublishStatus( PropertyDoorOwnership ownership, string ownerName, string title, int price, bool locked,
		long ownerSteamId = 0 )
	{
		if ( !Networking.IsHost ) return;
		var owned = ownership == PropertyDoorOwnership.Owned;
		ownerName = owned ? ownerName ?? "" : "";
		ownerSteamId = owned && ownerSteamId > 0 ? ownerSteamId : 0;
		if ( OwnerSteamId != ownerSteamId ) OwnerSteamId = ownerSteamId;
		title ??= "";
		if ( ownerName.Length > 64 ) ownerName = ownerName[..64];
		if ( title.Length > 64 ) title = title[..64];
		if ( Ownership != ownership ) Ownership = ownership;
		if ( OwnerName != ownerName ) OwnerName = ownerName;
		if ( PropertyTitle != title ) PropertyTitle = title;
		if ( Price != price ) Price = price;
		if ( Locked != locked ) Locked = locked;
	}
}
