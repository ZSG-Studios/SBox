public sealed partial class GameManager
{
	/// <summary>Preview an owner-only grant or revocation on the targeted property.</summary>
	[ConCmd( "rp_access", Help = "Aim at a door and use rp_access <SteamID64> <use|lock> <grant|revoke>." )]
	public static void PreviewAccess( string recipient = "", string right = "", string change = "" )
		=> Current?.RequestPropertyAccess( recipient, right, change );

	/// <summary>Apply the exact pending change while still looking at the same door.</summary>
	[ConCmd( "rp_access_confirm", Help = "Confirm a pending property access change within 30 seconds." )]
	public static void ConfirmAccess( string code = "" ) => Current?.ConfirmPropertyAccess( code );

	[Rpc.Host]
	private void RequestPropertyAccess( string recipient, string right, string change )
	{
#if SERVER
		PrepareAccess( Rpc.Caller, recipient, right, change );
#endif
	}

	[Rpc.Host]
	private void ConfirmPropertyAccess( string code )
	{
#if SERVER
		ApplyAccess( Rpc.Caller, code );
#endif
	}
}
