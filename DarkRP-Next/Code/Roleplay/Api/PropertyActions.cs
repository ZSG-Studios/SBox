#if !SERVER
namespace DarkRPNext.Api;

/// <summary>Independent rights on a marked property door.</summary>
public enum PropertyAccessRight { Use = 1, Lock = 2 }

/// <summary>Proposed direction of a single access change.</summary>
public enum PropertyAccessChange { Grant = 1, Revoke = 2 }

/// <summary>Client requests for the door under the local player's crosshair.</summary>
public static partial class PropertyActions
{
	/// <summary>Request an inspection of the targeted property without changing its title or rights.</summary>
	public static void RequestInspection() => GameManager.InspectProperty();

	/// <summary>Request a preview only. True means the arguments passed local checks.
	/// The host verifies the target, ownership and recipient. A new preview can replace an earlier one.</summary>
	public static bool TryPreviewAccess( string steamId64, PropertyAccessRight right, PropertyAccessChange change )
	{
		if ( !IsIndividualAccount( steamId64 )
			|| right is not (PropertyAccessRight.Use or PropertyAccessRight.Lock)
			|| change is not (PropertyAccessChange.Grant or PropertyAccessChange.Revoke) ) return false;

		GameManager.PreviewAccess( steamId64, right == PropertyAccessRight.Use ? "use" : "lock",
			change == PropertyAccessChange.Grant ? "grant" : "revoke" );
		return true;
	}

	internal static bool IsIndividualAccount( string value )
	{
		// Match the canonical public individual SteamID64 range used by ModerationRoles.
		const long individualBase = 0x0110000100000000L;
		if ( value is null || value.Length != 17 ) return false;
		long account = 0;
		foreach ( var digit in value )
		{
			if ( digit is < '0' or > '9' ) return false;
			account = account * 10 + (digit - '0');
		}
		return account > individualBase && account <= individualBase + uint.MaxValue;
	}
}
#endif
