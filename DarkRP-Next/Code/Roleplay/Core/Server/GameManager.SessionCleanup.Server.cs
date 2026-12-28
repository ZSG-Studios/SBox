public sealed partial class GameManager
{
	partial void LeaveChanges( Guid session );

	// Drop both sides of a pending transfer before evicting the profile.
	partial void ReleaseSessionState( Guid session )
	{
		paymentQuotes.Release( session );
		purchaseQuotes.Cancel( session );
		LeaveChanges( session );
	}
}
