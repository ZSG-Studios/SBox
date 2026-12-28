global using DarkRPNext.Client;
public struct SteamId( long value, SteamId.AccountTypes type )
{
	public enum AccountTypes { Individual, Other }
	public long Value = value;
	public AccountTypes AccountType = type;
}
public sealed class Connection
{
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId = new( 76561198000000001, SteamId.AccountTypes.Individual );
	public string DisplayName = "Tess";
}
public sealed class Components
{
	public Sandbox.Voice Voice;
	public T GetInDescendantsOrSelf<T>() where T : class => Voice as T;
}
public sealed class GameObject
{
	public bool IsDestroyed;
	public Player Owner;
	public Components Components = new();
	public Player FindPlayer() => Owner;
}
public sealed class Player
{
	public GameObject GameObject = new();
	public Player() => GameObject.Owner = this;
}
namespace Sandbox
{
	public sealed class Voice
	{
		public bool Active = true;
		public float LastPlayed = 10;
		public global::GameObject GameObject;
	}
}
public static class Extensions { public static bool IsValid( this Sandbox.Voice v ) => v is not null; }
public static class RealTime { public static double NowDouble; }
public static class Language { public static string SelectedCode = "en"; }
public static class Game { public static readonly LanguageInfo Language = new(); }
public sealed class LanguageInfo { public string SelectedCode = "en"; }
public sealed record Job( string Title, int Order );
namespace DarkRPNext.Client
{
	public static class DrnRosterJobs { private static readonly global::Job One = new( "Citizen", 0 ); public static global::Job For( global::Connection c ) => One; }
	public static class DrnTheme { public static int Revision; }
	public static class DrnRosterModel { public static bool InMyParty( long account, bool fallback ) => fallback; }
}
namespace DarkRPNext { public static partial class DrnComms { public static bool IsBlocked( long account ) => false; } }
public class PlateBase { protected virtual int BuildHash() => 0; public int Hash() => BuildHash(); }
public partial class Plate : PlateBase
{
	public Player Player;
	public Connection Shown;
	private bool InSight = true;
	private Connection CurrentOwner() => Shown;
	private static string DisplayName( Connection owner ) => owner.DisplayName;
}
