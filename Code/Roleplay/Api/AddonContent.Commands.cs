// Staff command for the addon content list (Rp.Addons). The host checks drn.admin.view and answers in the private reply.
public sealed partial class GameManager
{
	[ConCmd( "rp_addons", Help = "Staff: list addon content the server can see. rp_addons [kind] (job, product, vehicle, noticeboard, law, proposal, property, agenda)" )]
	public static void AddonsCommand( string kind = "" ) => Current?.RequestAddonList( kind ?? "" );

	[Rpc.Host]
	private void RequestAddonList( string kind )
	{
#if SERVER
		if ( kind is not { Length: <= 16 } ) return;
		AddonListOnHost( Rpc.Caller, kind.Trim().ToLowerInvariant() );
#endif
	}
}
