#if !SERVER
using DarkRPNext.Client;

public sealed partial class GameManager
{
	partial void OpenStaffComposer( Action<string> submit ) => StaffComposer.Open( this, submit );

	partial void PresentStaffMessage( string text ) => StaffInbox.Receive( this, text );
}
#endif
