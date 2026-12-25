namespace DarkRPNext { }
namespace DarkRPNext.Api { }

public sealed class Connection { public Guid Id = Guid.NewGuid(); }
public sealed class PlayerData { public int ClothingPreset; }
public sealed class Player
{
	public float Health = 100;
	public PlayerData PlayerData = new();
	public bool IsValid() => true;
}
public sealed class Scene { public bool IsEditor => false; }
public static class Application { public static bool IsDedicatedServer => true; }
public static class Networking { public static bool IsHost => true; }
public static class RealTime { public static double NowDouble = 100; }
public static class RpConfig { public static object Current; }
public sealed record Tinted( int Id, int Tint );
public static class CityJobs { public static Tinted Find( string job ) => job == "drn.police" ? new( 0, 1 ) : null; }
public sealed class JobCatalogStartup
{
	public static JobCatalogStartup For( Scene scene ) => null;
	public string[] ActiveJobIds() => null;
}
public sealed class JobBriefConfig
{
	public bool TryReload( string[] approved, out string error ) { error = ""; return false; }
	public bool GetUniformRequired( string job ) => false;
	public int? GetSuggestedTint( string job ) => null;
}

public sealed partial class GameManager
{
	private sealed record Session( Connection Owner );
	private readonly Scene Scene = new();
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly Dictionary<Guid, string> jobs = new();
	private readonly Dictionary<Guid, Player> pawns = new();

	partial void AdvanceJobUniforms();
	private static Tinted AllowedUniformTint( object settings, int? tint ) => tint is int id ? new( id, id ) : null;
	private bool TryReadSessionJob( Connection owner, out string job ) => jobs.TryGetValue( owner.Id, out job );
	private bool ProfileReady( Connection owner ) => sessions.ContainsKey( owner.Id );
	private Player FindLivePlayer( Connection owner ) => pawns[owner.Id];
	private bool IsCurrentPlayerData( PlayerData data, Connection owner ) => true;

	public Player Join( Connection owner, string job, int tint )
	{
		sessions[owner.Id] = new( owner );
		jobs[owner.Id] = job;
		return pawns[owner.Id] = new Player { PlayerData = { ClothingPreset = tint } };
	}
	public int? Required( Connection owner ) => RequiredUniform( owner );
	public void Tick() { RealTime.NowDouble += 2; AdvanceJobUniforms(); }
}
