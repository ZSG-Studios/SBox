using DarkRPNext;

public sealed partial class GameManager
{
	[ConVar( "drn_business_absent_seconds", ConVarFlags.Server, Help = "Seconds a store clerk may be away from the premises before their shift ends. 0 turns the rule off." )]
	public static int BusinessAbsentSeconds { get; set; } = BusinessAbsence.DefaultSeconds;

	private readonly BusinessAbsence businessAbsence = new();

	/// <summary>
	/// True when a store clerk has left the premises for too long. Only stores: medics, police, couriers and drivers work
	/// away from theirs.
	/// </summary>
	private bool LeftTheStore( BusinessRecord record, long account, Player pawn, double real )
	{
		if ( record is null || businessConfig.Current.Type( record.Type )?.Group != DrnBusinessGroup.Store
			|| !businessBook.TryGetSite( record.Id, out var site ) ) return false;
		var radius = site.Radius > 0 ? site.Radius : businessConfig.Current.DutyRadius;
		var far = pawn.WorldPosition.Distance( new Vector3( (float)site.X, (float)site.Y, (float)site.Z ) ) > radius;
		return businessAbsence.Gone( record.Id, account, far, real, BusinessAbsentSeconds );
	}
}
