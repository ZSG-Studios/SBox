using DarkRPNext.Client;

public sealed partial class GameManager
{
	/// <summary>Host: a passing civic notice for every player that is not saved as an event message.</summary>
	private static void CityNotice( string text, DrnNotifyKind kind = DrnNotifyKind.Info ) =>
		DrnNotify.SendAll( kind, text, icon: "campaign", seconds: 7, chatter: kind == DrnNotifyKind.Info );
}
