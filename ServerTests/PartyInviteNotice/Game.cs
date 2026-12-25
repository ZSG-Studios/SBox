namespace DarkRPNext
{
	public enum DrnControl { PartyMenu }
	public static class DrnControls
	{
		public static string Key = "Off";
		public static string Label( DrnControl control ) => Key;
	}
	public sealed record DrnPartyInvite( string PartyId, string PartyName, string FromName, long ExpiresUnix );
	public sealed class DrnPartyState { public List<DrnPartyInvite> Invites = new(); }
}
namespace DarkRPNext.Client
{
	using DarkRPNext;

	public static class GameManager
	{
		public static DrnPartyState LocalPartyState;
		public static event Action LocalPartyChanged;
		public static void Changed() => LocalPartyChanged?.Invoke();
	}
	internal sealed partial class DrnHudMount
	{
		public static void Hear() => HearPartyInvites();
	}
}
