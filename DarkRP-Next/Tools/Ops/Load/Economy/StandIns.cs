// Engine names the compiled server code uses, for this engine-free harness. FileSystem.Data maps onto a real
// folder (the run's data root), so the production LocalStore writes exactly the layout a server writes, and
// Tools/Ops/Test-DrnData can check it afterwards. It counts reads, listings and writes for the report.
global using Vector3 = Sandbox.Vector3;
global using Log = Sandbox.Log;
using System.Text;

namespace Sandbox
{
	public readonly record struct Vector3( float x, float y, float z )
	{
		public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
		public float LengthSquared => x * x + y * y + z * z;
	}

	// Addon settings (Configuration/AddonSettingsResource.cs, 85d4dfd4 on): the same minimal shapes as QA's
	// ServerTests/Configuration/SandboxDouble.cs. No addon resources are mounted in the harness.
	public abstract class GameResource { }
	public enum AssetTypeFlags { NoEmbedding }
	public sealed class AssetTypeAttribute : Attribute
	{
		public string Name { get; set; }
		public string Extension { get; set; }
		public AssetTypeFlags Flags { get; set; }
	}
	public static class ResourceLibrary
	{
		public static IEnumerable<T> GetAll<T>() where T : GameResource => Array.Empty<T>();
	}
	// Engine log, for production files that log (AddonSettingsResource.cs). Kept quiet: the harness reports its own results.
	public static class Log
	{
		public static int Lines;
		public static void Info( object message ) => Lines++;
		public static void Warning( object message ) => Lines++;
		public static void Error( object message ) => Lines++;
	}
	// Engine clock (DrnWriterLock's heartbeat).
	public static class RealTime
	{
		public static double NowDouble => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
	}
	// AddonSettingsCatalog's refresh timer: true once the time has passed; assigning seconds sets it from now.
	public readonly struct RealTimeUntil
	{
		private readonly double deadline;
		private RealTimeUntil( double deadline ) => this.deadline = deadline;
		private static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
		public static implicit operator bool( RealTimeUntil until ) => Now >= until.deadline;
		public static implicit operator RealTimeUntil( float seconds ) => new( Now + seconds );
	}
}

internal static class Application { internal static bool IsDedicatedServer = true; }
internal static class Game { internal static bool IsOnMenu; }
internal static class Networking { internal static bool IsHost = true; }

internal static class FileSystem
{
	internal static DiskData Data { get; set; } = new( Path.Combine( Path.GetTempPath(), "drn-ops", "load-unset" ) );
}

internal sealed class DiskData( string root )
{
	internal readonly string Root = root;
	internal long Reads, Listings, Writes, BytesWritten, BytesRead;
	// Live-backup evidence: when the current operation opened its first file for writing and closed its last one.
	internal readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
	internal double FirstWriteOpenMs = -1, LastWriteCloseMs = -1;
	// Where an operation's time goes: directory listings, and writes (file open to close).
	internal double ListingMs, WriteMs;
	private string Full( string path ) => Path.Combine( Root, path.Replace( '/', Path.DirectorySeparatorChar ) );

	internal long Probes; internal double ProbeMs;   // FileExists, DirectoryExists, CreateDirectory
	private T Probe<T>( Func<T> work ) { Probes++; var t0 = Clock.Elapsed.TotalMilliseconds; var r = work(); ProbeMs += Clock.Elapsed.TotalMilliseconds - t0; return r; }
	public bool FileExists( string path ) => Probe( () => File.Exists( Full( path ) ) );
	public bool DirectoryExists( string path ) => Probe( () => Directory.Exists( Full( path ) ) );
	public void CreateDirectory( string path ) => Probe( () => Directory.CreateDirectory( Full( path ) ) );

	// The engine returns names relative to the folder, without recursion here.
	public IEnumerable<string> FindFile( string directory, string pattern = "*", bool recursive = false )
	{
		Listings++;
		var t0 = Clock.Elapsed.TotalMilliseconds;
		var dir = Full( directory );
		var names = Directory.Exists( dir ) ? Directory.EnumerateFiles( dir, pattern ).Select( Path.GetFileName ).ToArray() : [];
		ListingMs += Clock.Elapsed.TotalMilliseconds - t0;
		return names;
	}

	public IEnumerable<string> FindDirectory( string directory, string pattern = "*", bool recursive = false )
	{
		Listings++;
		var t0 = Clock.Elapsed.TotalMilliseconds;
		var dir = Full( directory );
		var names = Directory.Exists( dir ) ? Directory.EnumerateDirectories( dir, pattern ).Select( Path.GetFileName ).ToArray() : [];
		ListingMs += Clock.Elapsed.TotalMilliseconds - t0;
		return names;
	}

	public string ReadAllText( string path )
	{
		Reads++;
		var t0 = Clock.Elapsed.TotalMilliseconds;
		var text = File.ReadAllText( Full( path ), Encoding.UTF8 );
		ReadMs += Clock.Elapsed.TotalMilliseconds - t0;
		BytesRead += text.Length;
		return text;
	}

	internal double ReadMs;   // time inside whole-file reads (OpenRead streams are not timed)

	// DrnWriterLock's claim file (H1-08). Counted as a write.
	public void WriteAllText( string path, string contents )
	{
		Writes++;
		var full = Full( path );
		Directory.CreateDirectory( Path.GetDirectoryName( full ) );
		File.WriteAllText( full, contents );
	}

	public byte[] ReadAllBytes( string path )
	{
		Reads++;
		var t0 = Clock.Elapsed.TotalMilliseconds;
		var bytes = File.ReadAllBytes( Full( path ) );
		ReadMs += Clock.Elapsed.TotalMilliseconds - t0;
		BytesRead += bytes.Length;
		return bytes;
	}

	public Stream OpenRead( string path )
	{
		Reads++;
		var t0 = Clock.Elapsed.TotalMilliseconds;
		var inner = new FileStream( Full( path ), FileMode.Open, FileAccess.Read, FileShare.Read );
		ReadOpenMs += Clock.Elapsed.TotalMilliseconds - t0;
		return new TimedReadStream( inner, this, t0 );
	}

	internal double ReadOpenMs;   // part of ReadMs spent opening the file (where an on-access scanner would sit)

	// Times a read from open to close, so production's OpenRead rows count as read time, not "other".
	private sealed class TimedReadStream( FileStream inner, DiskData owner, double opened ) : Stream
	{
		public override bool CanRead => true;
		public override bool CanSeek => inner.CanSeek;
		public override bool CanWrite => false;
		public override long Length => inner.Length;
		public override long Position { get => inner.Position; set => inner.Position = value; }
		public override void Flush() { }
		public override int Read( byte[] buffer, int offset, int count ) { var n = inner.Read( buffer, offset, count ); owner.BytesRead += n; return n; }
		public override long Seek( long offset, SeekOrigin origin ) => inner.Seek( offset, origin );
		public override void SetLength( long value ) => throw new NotSupportedException();
		public override void Write( byte[] buffer, int offset, int count ) => throw new NotSupportedException();
		protected override void Dispose( bool disposing ) { if ( disposing ) { inner.Dispose(); owner.ReadMs += owner.Clock.Elapsed.TotalMilliseconds - opened; } base.Dispose( disposing ); }
	}

	public Stream OpenWrite( string path, FileMode mode = FileMode.Create )
	{
		Writes++;
		var opened = Clock.Elapsed.TotalMilliseconds;
		if ( FirstWriteOpenMs < 0 ) FirstWriteOpenMs = opened;
		var full = Full( path );
		Directory.CreateDirectory( Path.GetDirectoryName( full ) );
		return new CountingStream( new FileStream( full, mode, FileAccess.Write ), this, opened );
	}

	private sealed class CountingStream( Stream inner, DiskData owner, double opened ) : Stream
	{
		public override bool CanRead => false;
		public override bool CanSeek => false;
		public override bool CanWrite => true;
		public override long Length => inner.Length;
		public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
		public override void Flush() => inner.Flush();
		public override int Read( byte[] buffer, int offset, int count ) => throw new NotSupportedException();
		public override long Seek( long offset, SeekOrigin origin ) => throw new NotSupportedException();
		public override void SetLength( long value ) => throw new NotSupportedException();
		public override void Write( byte[] buffer, int offset, int count ) { owner.BytesWritten += count; inner.Write( buffer, offset, count ); }
		protected override void Dispose( bool disposing ) { if ( disposing ) { inner.Dispose(); owner.LastWriteCloseMs = owner.Clock.Elapsed.TotalMilliseconds; owner.WriteMs += owner.LastWriteCloseMs - opened; } base.Dispose( disposing ); }
	}
}
