// P-07: who the job-door rule lets through, from darkrp/job-doors.json as written by a server owner.
global using DarkRPNext;
global using Sandbox;

return GuardedRunner.Run( () =>
{
	var count = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }

	var scene = new Scene();
	var game = GameManager.Current = new GameManager { Scene = scene };
	var cop = new Connection( "drn.police" );
	var medic = new Connection( "drn.medic" );
	var citizen = new Connection( "drn.citizen" );
	var notReady = new Connection( null );
	var host = new Connection( "drn.citizen" ) { IsHost = true };
	GameObject Door( string key = null, string group = null, string downtownKey = null )
	{
		var door = new GameObject { Group = group };
		if ( key is not null ) door.Add( new PropertyDoorMarker { DoorKey = key } );
		if ( downtownKey is not null ) door.Add( new DowntownDoor { JobDoorKey = downtownKey } );
		return door;
	}
	bool Allows( Connection who, GameObject door ) => DrnJobDoors.Allows( scene, who, door, out var why ) && why is null;
	bool Refuses( Connection who, GameObject door ) => !DrnJobDoors.Allows( scene, who, door, out var why ) && why == DrnJobDoors.Refusal;

	var cell = Door( key: "police-cell", group: "police-station" );
	Check( Allows( citizen, cell ), "with no file every door is open" );

	FileSystem.Data.Content = "{\"police-station\":[\"drn.police\",\"drn.medic\"],\"police-cell\":[\"drn.police\"],\"police-lobby\":[],\"downtown-roller001\":[\"drn.medic\"]}";
	GameManager.ReloadJobDoorsCommand( citizen );
	Check( Allows( citizen, cell ), "only the host can reload" );
	GameManager.ReloadJobDoorsCommand( host );

	Check( Allows( cop, cell ) && Refuses( medic, cell ) && Refuses( citizen, cell ), "a listed door key decides alone, over its group" );
	var office = Door( key: "police-office", group: "police-station" );
	Check( Allows( cop, office ) && Allows( medic, office ) && Refuses( citizen, office ), "an unlisted key uses its group" );
	var lobby = Door( key: "police-lobby", group: "police-station" );
	Check( Allows( citizen, lobby ) && Allows( null, lobby ), "an empty list opens one door inside a restricted group" );
	Check( Allows( citizen, Door( key: "shop-front", group: "shops" ) ) && Allows( citizen, Door() ), "unlisted doors stay open" );
	var roller = Door( downtownKey: "downtown-roller001" );
	Check( Allows( medic, roller ) && Refuses( cop, roller ), "a downtown door is matched by its own key" );
	Check( Refuses( notReady, cell ) && Refuses( null, cell ), "no readable job is refused at a restricted door" );
	cop.Job = "drn.citizen";
	Check( Refuses( cop, cell ), "leaving the job takes the door away at the next use" );
	cop.Job = "drn.police";

	string Text( GameObject door ) => game.Refusal( citizen, door );
	Check( Text( cell ) == "Police only." && Text( office ) == "Police or Medic only.", "the refusal names the listed jobs" );

	Networking.IsHost = false;
	Check( Allows( citizen, cell ), "off the host there is nothing to gate" );
	Networking.IsHost = true;
	scene.IsEditor = true;
	Check( Allows( citizen, cell ), "nor in the editor scene" );
	scene.IsEditor = false;

	FileSystem.Data.Content = "{\"police-cell\":[\"police\"]}";
	GameManager.ReloadJobDoorsCommand( host );
	Check( Log.Lines.Any( l => l.StartsWith( "Warning Invalid darkrp/job-doors.json" ) ) && Refuses( citizen, cell ) && Allows( cop, cell ), "a bad file keeps the last good list" );
	FileSystem.Data.Content = null;
	GameManager.ReloadJobDoorsCommand( host );
	Check( Allows( citizen, cell ), "removing the file opens the doors" );

	Console.WriteLine( $"JobDoorGate passed {count} checks" );
} );

// Stand-ins: scene objects, the job a session holds and the property title lookup.
public enum DrnDoorRefusal : byte { JobOnly, Locked }
public sealed class PropertyDoorMarker { public string DoorKey; }
public sealed class DowntownDoor { public string JobDoorKey; }
public enum PropertyLookupStatus { Missing, Found }
public sealed class PropertyGroupDouble { public string GroupId; }
public sealed class PropertyDoorDouble { public PropertyGroupDouble Group; }
public sealed class PropertyTitleDouble { public PropertyDoorDouble Door; }
public sealed class PropertyTitleLookup
{
	public static PropertyTitleLookup Get( Sandbox.Scene scene ) => new();
	public PropertyLookupStatus Lookup( Sandbox.GameObject door, out PropertyTitleDouble title )
	{
		title = door.Group is null ? null : new() { Door = new() { Group = new() { GroupId = door.Group } } };
		return title is null ? PropertyLookupStatus.Missing : PropertyLookupStatus.Found;
	}
}
public sealed partial class GameManager
{
	public static GameManager Current;
	public Sandbox.Scene Scene;
	private bool TryReadSessionJob( Sandbox.Connection caller, out string job ) { job = caller.Job; return job is not null; }
	private static string DoorRefusalDefault( DrnDoorRefusal reason ) => "default";
	private static string JobNoticeLabel( string id ) => char.ToUpperInvariant( id[4] ) + id[5..];
	public string Refusal( Sandbox.Connection who, Sandbox.GameObject door ) => DoorRefusalText( who, door, DrnDoorRefusal.JobOnly );
}

namespace Sandbox
{
	public sealed class Connection( string job ) { public string Job = job; public bool IsHost; }
	public sealed class Scene { public bool IsEditor; public bool IsValid() => true; }
	public sealed class GameObject
	{
		private readonly List<object> parts = new();
		public string Group;
		public void Add( object part ) => parts.Add( part );
		public T GetComponent<T>() where T : class => parts.OfType<T>().FirstOrDefault();
		public bool IsValid() => true;
	}
	public static class Networking { public static bool IsHost = true; }
	public static class Application { public static bool IsDedicatedServer = true; }
	[Flags] public enum ConVarFlags { Server = 1, Admin = 2 }
	public sealed class ConCmdAttribute : Attribute { public ConCmdAttribute( string name, ConVarFlags flags ) { } public string Help { get; set; } }
	public static class Log { public static readonly List<string> Lines = new(); public static void Info( string s ) => Lines.Add( s ); public static void Warning( string s ) => Lines.Add( "Warning " + s ); }
	public static class FileSystem { public static FileDouble Data { get; } = new(); }
	public sealed class FileDouble
	{
		public string Content;
		public bool FileExists( string path ) => Content is not null;
		public string ReadAllText( string path ) => Content;
	}
}
