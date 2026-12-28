/// <summary>A pending trusted-builder grant, sent only to the player who asked. Confirm it with
/// <c>GameManager.ConfirmBuilder( Code )</c> within <c>Seconds</c>.</summary>
/// <param name="Code">Offer code, "N" format (32 hex digits).</param>
/// <param name="Account">Recipient SteamID64.</param>
/// <param name="Action">"axis", "collisions" or "keypad".</param>
/// <param name="Seconds">Seconds to confirm (30).</param>
/// <param name="ShareSeconds">How long the right lasts once granted.</param>
public sealed record BuilderOfferReply( string Code, long Account, string Action, int Seconds, int ShareSeconds );

public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Raised on the actor's client when <c>rp_builder &lt;id&gt; &lt;action&gt; grant</c> produced an offer.</summary>
	public static event System.Action<BuilderOfferReply> BuilderOffered;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBuilderOffer( System.Guid recipient, System.Guid code, long account, string action, int seconds, int shareSeconds )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || code == System.Guid.Empty || account <= 0
			|| action is not ("axis" or "collisions" or "keypad") || seconds is < 1 or > 30 ) return;
		BuilderOffered?.Invoke( new BuilderOfferReply( code.ToString( "N" ), account, action, seconds, System.Math.Max( 0, shareSeconds ) ) );
#endif
	}

	/// <summary>Preview one scene-wide builder permission or revoke it immediately.</summary>
	[ConCmd( "rp_builder", Help = "rp_builder <SteamID64> <axis|collisions|keypad> <grant|revoke>, or rp_builder clear." )]
	public static void ManageBuilder( string account = "", string action = "", string change = "" ) =>
		Current?.RequestBuilder( account, action, change );

	[ConCmd( "rp_builder_confirm", Help = "Confirm the specific builder grant shown in the private preview." )]
	public static void ConfirmBuilder( string code = "" ) => Current?.RequestBuilderConfirmation( code );

	/// <summary>The builder access screen's requests: the same checks as rp_builder, answered without command hints.</summary>
	internal static void ScreenManageBuilder( string account, string action, string change ) =>
		Current?.RequestScreenBuilder( account, action, change );

	internal static void ScreenConfirmBuilder( string code ) => Current?.RequestScreenBuilderConfirmation( code );

	/// <summary>Withdraw everything the caller has shared: trusted-builder rights and every prop share.</summary>
	internal static void ScreenClearShares() => Current?.RequestScreenClearShares();

	[Rpc.Host]
	private void RequestScreenClearShares()
	{
#if SERVER
		using var screen = ScreenReplies();
		ClearAllShares( Rpc.Caller );
#endif
	}

	[Rpc.Host]
	private void RequestScreenBuilder( string account, string action, string change )
	{
#if SERVER
		using var screen = ScreenReplies();
		ManageBuilderAccess( Rpc.Caller, account, action, change );
#endif
	}

	[Rpc.Host]
	private void RequestScreenBuilderConfirmation( string code )
	{
#if SERVER
		using var screen = ScreenReplies();
		ApplyBuilderAccess( Rpc.Caller, code );
#endif
	}

	[Rpc.Host]
	private void RequestBuilder( string account, string action, string change )
	{
#if SERVER
		ManageBuilderAccess( Rpc.Caller, account, action, change );
#endif
	}

	[Rpc.Host]
	private void RequestBuilderConfirmation( string code )
	{
#if SERVER
		ApplyBuilderAccess( Rpc.Caller, code );
#endif
	}
}
