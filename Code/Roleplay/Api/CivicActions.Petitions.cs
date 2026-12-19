#if !SERVER
namespace DarkRPNext.Api;

public static partial class CivicActions
{
	/// <summary>Request the current advisory wording and progress. True means local dispatch only.</summary>
	public static bool TryReadPetition( string id, bool french )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanReadCivicInfo() ) return false;
		GameManager.ReadPetition( id, french );
		return true;
	}

	/// <summary>Request support after reviewing the petition. Only the host can confirm acceptance.</summary>
	public static bool TrySupportPetition( string id, bool french )
	{
		if ( !AddonMetadata.ValidId( id ) ) return false;
		GameManager.SupportPetition( id, french );
		return true;
	}

	/// <summary>Ask which advisory petition the caller currently supports without withdrawing it.</summary>
	public static void RequestMyPetition( bool french ) => GameManager.ReadMyPetition( french );

	/// <summary>True means the focused local recipient dispatched the read.</summary>
	public static bool TryRequestMyPetition( bool french ) =>
		TryReadCivicInfo( () => RequestMyPetition( french ) );

	/// <summary>Ask to withdraw the caller's current support, regardless of the displayed proposal.</summary>
	public static void WithdrawPetition( bool french ) => GameManager.WithdrawPetition( french );
}
#endif
