global using Sandbox;
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( "FAILED: " + what );
		checks++;
	}

	var host = GameManager.Current = new GameManager();
	var player = new Connection();
	var data = new PlayerData();
	var pawn = new Player { PlayerData = data };
	host.sessions[player.Id] = new GameManager.Session { Owner = player };
	host.pawn = pawn;
	void Job( string id ) => host.job = id;
	// Another tint the player asks for, by the same path the Character page's request ends in.
	(bool Applied, DrnAppearanceRefusal? Refusal) Ask( int preset )
	{
		RealTime.NowDouble += 60;
		DrnAppearanceRefusal? refusal = null;
		var applied = host.Apply( player, pawn, preset, code => refusal = code );
		return (applied, refusal);
	}
	void Tick() { RealTime.NowDouble += 1.1; host.Advance(); }

	Job( "drn.citizen" );
	Check( host.RequiredUniform( player ) is null && Ask( 2 ).Applied && data.ClothingPreset == 2, "a citizen picks any tint" );

	// A city job.
	Job( CityJobs.Police );
	Check( host.RequiredUniform( player ) == 1, "police wear their uniform" );
	Tick();
	Check( data.ClothingPreset == 1, "it is put on when the job changes, without asking" );
	foreach ( var other in new[] { 2, 0, 5, 10 } )
		Check( Ask( other ) == (false, DrnAppearanceRefusal.UniformRequired) && data.ClothingPreset == 1, $"tint {other} is refused and the uniform stays" );
	data.ClothingPreset = 3;
	Tick();
	Check( data.ClothingPreset == 1, "a changed or respawned pawn is put back into it" );
	Job( "drn.citizen" );
	Tick();
	Check( data.ClothingPreset == 1 && Ask( 0 ).Applied && data.ClothingPreset == 0, "leaving the job frees the choice; nothing is forced after" );

	// A job whose brief asks for its uniform.
	JobBriefConfig.Required["pack.medic"] = 9;
	JobBriefConfig.Suggested["pack.cook"] = 3;
	Job( "pack.medic" );
	Tick();
	Check( data.ClothingPreset == 9 && Ask( 2 ).Refusal == DrnAppearanceRefusal.UniformRequired, "a brief with UniformRequired is enforced" );
	Job( "pack.cook" );
	Check( host.RequiredUniform( player ) is null && Ask( 2 ).Applied, "a suggested tint alone is not forced" );

	// When the server cannot wear the tint, nothing is enforced.
	foreach ( var module in new[] { "Appearance", "Jobs", "Characters" } )
	{
		RpConfig.Current = new RpSettings { Off = { module } };
		Job( CityJobs.Police );
		Check( host.RequiredUniform( player ) is null, $"{module} off: no uniform" );
	}
	RpConfig.Current = new RpSettings { Off = { "FullStrengthTints" } };
	Check( host.RequiredUniform( player ) is null, "a full-strength uniform is not forced where only light tints are allowed" );
	RpConfig.Current = new RpSettings { Hues = { 1 } };
	Check( host.RequiredUniform( player ) is null, "nor a colour the server has turned off" );
	RpConfig.Current = new RpSettings();

	// Only the live dedicated host does it.
	data.ClothingPreset = 2;
	pawn.Health = 0;
	Tick();
	Check( data.ClothingPreset == 2, "a dead pawn is left alone" );
	pawn.Health = 100;
	Application.IsDedicatedServer = false;
	Tick();
	Check( data.ClothingPreset == 2, "nothing is forced off the dedicated host" );
	Application.IsDedicatedServer = true;
	Tick();
	Check( data.ClothingPreset == 1, "and it is again on it" );

	Console.WriteLine( $"Passed {checks} uniform checks." );
} );

namespace Sandbox
{
	public sealed class SyncAttribute : Attribute { public SyncAttribute( SyncFlags flags ) { } }
	public enum SyncFlags { FromHost }
	public record struct Color( float r, float g, float b ) { public static Color White => new( 1, 1, 1 ); }
	public static class RealTime { public static double NowDouble = 100; }
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Game { public static bool IsOnMenu = false; }
	public sealed class Connection { public Guid Id = Guid.NewGuid(); public bool IsActive = true; }
}

public sealed partial class PlayerData { }

public sealed class Player
{
	public float Health = 100;
	public PlayerData PlayerData;
	public bool IsValid() => true;
}

public enum DrnAppearanceRefusal { None, Unavailable, Disabled, LightOnly, BasePaletteOnly, ColourOff, Cooldown, OutfitChanged, UniformRequired, Unchanged }

namespace DarkRPNext
{
	internal record struct JobApproval( string Id, string Title, int Seats );

	internal sealed class RpSettings
	{
		internal HashSet<string> Off = new();
		internal HashSet<int> Hues = new();   // hues turned off
		internal int AppearanceCooldownMilliseconds = 500;
		internal bool Enabled( string module ) => !Off.Contains( module );
		internal bool AllowsClothingHue( int preset ) => !Hues.Contains( Appearance.Hue( preset ) );
	}
	internal static class RpConfig { internal static RpSettings Current = new(); }

	internal sealed class JobBriefConfig
	{
		internal static readonly Dictionary<string, int> Required = new(), Suggested = new();
		internal bool TryReload( IReadOnlySet<string> approved, out string error ) { error = null; return true; }
		internal bool GetUniformRequired( string id ) => Required.ContainsKey( id );
		internal int? GetSuggestedTint( string id ) => Required.TryGetValue( id, out var t ) || Suggested.TryGetValue( id, out t ) ? t : null;
	}

	internal sealed class JobCatalogStartup
	{
		internal static JobCatalogStartup For( object scene ) => new();
		internal IReadOnlySet<string> ActiveJobIds() => new HashSet<string>();
	}
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public sealed class Session { public Connection Owner; public double NextAppearance; }
	public sealed class SceneStub { public bool IsEditor; }
	public sealed class AccountsStub { private readonly object profile = new(); public object Get( Guid id ) => profile; }

	public SceneStub Scene = new();
	public AccountsStub Accounts = new();
	public readonly Dictionary<Guid, Session> sessions = new();
	public Player pawn;
	public string job = "drn.citizen";
	private bool admitting = false;

	public bool Apply( Connection caller, Player target, int preset, Action<DrnAppearanceRefusal> refused ) =>
		ApplyAppearanceCore( caller, target, preset, false, null, null, ( code, _ ) => refused( code ) );
	public void Advance() => AdvanceJobUniforms();
	partial void AdvanceJobUniforms();

	private bool TryReadSessionJob( Connection owner, out string id ) { id = job; return true; }
	private bool ProfileReady( Connection c ) => true;
	private Player FindLivePlayer( Connection c ) => pawn;
	private bool IsCurrentPlayerData( PlayerData data, Connection owner ) => true;
	private bool CurrentAppearanceOwner( Connection caller, object session, Player target, object data ) => true;
	private void ReplyIfCurrent( Connection caller, string text, Func<bool> still ) { }
	private static bool AppearanceChangesEnabled( out bool lightOnly, out bool basePaletteOnly, out DarkRPNext.RpSettings settings )
	{
		lightOnly = basePaletteOnly = false;
		settings = DarkRPNext.RpConfig.Current;
		return true;
	}
	private static string AppearanceRestoreHint( bool french ) => "";
	private static string BasePaletteHint( bool french ) => "";
	private static string LightTintHint( bool french ) => "";
	private static bool ExtendedAppearanceTint( int preset ) => false;
	private static int AppearanceWaitMilliseconds( double deadline, double now ) => 0;
}
