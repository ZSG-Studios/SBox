// Copy of Configuration/SandboxDouble.cs whose settings file may be overwritten, which a live change does.
namespace Sandbox;

public readonly record struct Vector3( float X, float Y, float Z );

[Flags]
public enum ConVarFlags { Server = 1, Admin = 2 }
public sealed class ConCmdAttribute( string name, ConVarFlags flags ) : Attribute
{
	public string Name => name;
	public ConVarFlags Flags => flags;
	public string Help { get; set; }
}
public record Connection( bool IsHost )
{
	public Guid Id { get; } = Guid.NewGuid();
	public static List<Connection> All { get; } = new();
}
public static class RealTime
{
	public static double Now { get; set; }
}
public readonly record struct RealTimeSince( double Start )
{
	public static implicit operator RealTimeSince( float elapsed ) => new( RealTime.Now - elapsed );
	public static implicit operator float( RealTimeSince since ) => (float)(RealTime.Now - since.Start);
}
public static class Rpc
{
	internal static Connection Included { get; private set; }

	public static IDisposable FilterInclude( Connection caller )
	{
		var previous = Included;
		Included = caller;
		return new FilterScope( previous );
	}

	private sealed class FilterScope( Connection previous ) : IDisposable
	{
		public void Dispose() => Included = previous;
	}
}
public static class Log
{
	public static readonly List<string> Messages = new();
	public static void Warning( string text ) => Messages.Add( "Warning " + text );
	public static void Info( string text ) => Messages.Add( text );
}
public static class FileSystem
{
	public static MemoryData Data { get; } = new();
}
public class MemoryData
{
	public string Content;
	public readonly Dictionary<string, string> Files = new();
	public Dictionary<string, string> Maps => Files;
	public string FailPath;
	public int Reads;
	public Action NextRead { get; set; }
	public int Writes;
	public int Probes;
	public readonly HashSet<string> ProbedPaths = new();
	public bool Fail, DenyDefaultWrite, FailWrite;
	private string directory;
	public Action AfterProbe { get; set; }
	public Action AfterDirectory { get; set; }
	public bool FileExists( string path )
	{
		Probes++;
		ProbedPaths.Add( path );
		var exists = path == "darkrp/settings.json" ? Content != null : Files.ContainsKey( path );
		var callback = AfterProbe;
		AfterProbe = null;
		callback?.Invoke();
		return exists;
	}
	public void CreateDirectory( string path )
	{
		Writes++;
		directory = path;
		var callback = AfterDirectory;
		AfterDirectory = null;
		callback?.Invoke();
	}
	public Action BeforeCreate { get; set; }
	public Stream OpenWrite( string path, FileMode mode )
	{
		var callback = BeforeCreate;
		BeforeCreate = null;
		callback?.Invoke();
		if ( mode != FileMode.CreateNew || Content != null ) throw new IOException( "Expected exclusive settings creation" );
		WriteAllText( path, "" );
		return new SettingsStream( this );
	}
	public int? InterruptWriteAt { get; set; }
	private sealed class SettingsStream( MemoryData data ) : MemoryStream
	{
		public override void Write( byte[] buffer, int offset, int count )
		{
			if ( data.InterruptWriteAt is not int limit ) { base.Write( buffer, offset, count ); return; }
			base.Write( buffer, offset, Math.Min( limit, count ) );
			throw new IOException( "qa_private_partial" );
		}
		public override void Flush() => data.Content = System.Text.Encoding.UTF8.GetString( ToArray() );
		protected override void Dispose( bool disposing )
		{
			if ( disposing ) Flush();
			base.Dispose( disposing );
		}
	}
	public void WriteAllText( string path, string text )
	{
		Writes++;
		if ( DenyDefaultWrite ) throw new IOException( "qa_private_storage_path" );
		if ( path != "darkrp/settings.json" || FailWrite )
			throw new IOException( "Unexpected write" );
		Content = text;
	}
	public string ReadAllText( string path )
	{
		Reads++;
		var exists = FileExists( path );
		var callback = NextRead;
		NextRead = null;
		callback?.Invoke();
		if ( Fail || path == FailPath || !exists ) throw new IOException( "Read failed" );
		return path == "darkrp/settings.json" ? Content : Files[path];
	}
}

public abstract class GameResource { }
public enum AssetTypeFlags { NoEmbedding }
public sealed class AssetTypeAttribute : Attribute
{
	public string Name { get; set; }
	public string Extension { get; set; }
	public AssetTypeFlags Flags { get; set; }
}
public struct RealTimeUntil // Settings 85d4dfd4: AddonSettingsCatalog re-reads at most every 10 s
{
	private double end;
	public static implicit operator RealTimeUntil( float seconds ) => new() { end = Now + seconds };
	public static implicit operator bool( RealTimeUntil until ) => Now >= until.end;
	private static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
}
public static class ResourceLibrary
{
	public static IEnumerable<GameResource> Mounted { get; set; } = Array.Empty<GameResource>();
	public static int Discoveries { get; private set; }

	public static IEnumerable<T> GetAll<T>() where T : GameResource
	{
		Discoveries++;
		return Mounted?.OfType<T>();
	}
}

public static class Networking { public static bool IsHost { get; set; } = true; }
public static class Application { public static bool IsDedicatedServer => true; }
public static class Game
{
	public static Scene ActiveScene { get; } = new();
	public static bool IsOnMenu => false;
}
public class Scene
{
	public bool IsValid() => true;
	public bool IsDestroyed { get; set; }
	public bool IsEditor { get; set; }
}
public interface ISceneStartup { void OnHostInitialize(); }
public abstract class GameObjectSystem<T> where T : GameObjectSystem<T>
{
	private static T current;
	protected Scene Scene { get; }
	protected GameObjectSystem( Scene scene )
	{
		Scene = scene;
		current = (T)this;
	}
	public static T Get( Scene scene ) => current;
}
