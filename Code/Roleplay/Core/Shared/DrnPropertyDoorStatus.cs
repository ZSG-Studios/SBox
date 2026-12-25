using Sandbox;

namespace DarkRPNext;

/// <summary>Display data only. Market requests still resolve their own target and title on the host.</summary>
internal sealed record DrnPropertySummary( GameObject GameObject, string DoorKey, string GroupId,
	PropertyDoorOwnership Ownership, string OwnerName, long OwnerSteamId, string PropertyTitle, int Price, bool Locked );

/// <summary>Downtown already owns Use and keys. This component only carries the host's published status.</summary>
public sealed class DrnPropertyDoorStatus : Component
{
	[Sync( SyncFlags.FromHost )] public string GroupId { get; private set; } = "";
	[Sync( SyncFlags.FromHost )] public PropertyDoorOwnership Ownership { get; private set; }
	[Sync( SyncFlags.FromHost )] public string OwnerName { get; private set; } = "";
	[Sync( SyncFlags.FromHost )] public long OwnerSteamId { get; private set; }
	[Sync( SyncFlags.FromHost )] public string PropertyTitle { get; private set; } = "";
	[Sync( SyncFlags.FromHost )] public int Price { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool Locked { get; private set; }

#if SERVER
	internal void PublishStatus( string groupId, PropertyDoorOwnership ownership, string ownerName,
		string title, int price, bool locked, long ownerSteamId = 0 )
	{
		if ( !Networking.IsHost || !Application.IsDedicatedServer || Scene != Game.ActiveScene ) return;
		var online = ownership == PropertyDoorOwnership.Owned && ownerSteamId > 0;
		ownerName = online ? ownerName ?? "" : "";
		title ??= "";
		GroupId = groupId ?? "";
		OwnerName = ownerName.Length > 64 ? ownerName[..64] : ownerName;
		OwnerSteamId = online ? ownerSteamId : 0;
		PropertyTitle = title.Length > 64 ? title[..64] : title;
		Price = ownership == PropertyDoorOwnership.ForSale && price > 0 ? price : 0;
		Locked = locked;
		Ownership = ownership;
	}
#endif
}
