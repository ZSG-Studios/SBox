public sealed partial class GameManager
{
	/// <summary>Check my own use and lock rights at the aimed property.</summary>
	[ConCmd( "rp_my_rights", Help = "Aim at a marked door to check your own property rights." )]
	public static void InspectMyPropertyRights() => Current?.RequestMyPropertyRights();

	[Rpc.Host]
	private void RequestMyPropertyRights()
	{
#if SERVER
		ShowMyPropertyRights( Rpc.Caller );
#endif
	}
}
