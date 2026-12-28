public sealed partial class GameManager
{
	/// <summary>Read the operator-reviewed instructions for your current job.</summary>
	[ConCmd( "rp_agenda", Help = "Read the approved agenda for your current job." )]
	public static void ReadJobAgenda() => ReadLocalizedJobAgenda( false );

	/// <summary>Request the current job's approved instructions, falling back to English.</summary>
	public static void ReadLocalizedJobAgenda( bool french ) => Current?.RequestJobAgenda( french );

	[Rpc.Host]
	private void RequestJobAgenda( bool french )
	{
#if SERVER
		ShowJobAgenda( Rpc.Caller, french );
#endif
	}
}
