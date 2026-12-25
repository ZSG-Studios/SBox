// One stand-in for the engine's file system (Sandbox.BaseFileSystem: FileSystem.Data and FileSystem.Mounted), so a new
// file call in the game needs one change here and not one in every suite. Use it from a suite's .csproj:
//   <Compile Include="../Shared/StandinFiles.cs" />
// and in its doubles, keeping the suite's own names:
//   public static class FileSystem { public static readonly DrnStandins.TextFiles Data = new(); }
// Pick TextFiles (Files holds strings), ByteFiles (Files holds bytes) or DiskFiles (a real folder). Every member is
// virtual: a suite that wants a failing disk, an odd listing order or a write log overrides just that member.
#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DrnStandins
{
	/// <summary>The whole surface over four things a store provides: its paths, and reading, writing and removing one.</summary>
	public abstract class StandinFiles
	{
		protected readonly HashSet<string> Folders = new( StringComparer.Ordinal );

		protected abstract IEnumerable<string> Paths { get; }
		/// <summary>The content, or null when there is no such file.</summary>
		protected abstract byte[] Load( string path );
		protected abstract void Save( string path, byte[] bytes );
		protected abstract bool Remove( string path );

		public virtual bool FileExists( string path ) => Load( path ) != null;
		public virtual bool DirectoryExists( string path ) => Folders.Contains( path ) || Paths.Any( p => p.StartsWith( Under( path ), StringComparison.Ordinal ) );
		public virtual void CreateDirectory( string path ) => Folders.Add( path.TrimEnd( '/' ) );

		/// <summary>Names relative to the folder, as the engine gives them: files directly in it unless recursive.</summary>
		public virtual IEnumerable<string> FindFile( string folder, string pattern = "*", bool recursive = false ) =>
			Below( folder, Paths ).Where( name => (recursive || !name.Contains( '/' )) && Matches( name, pattern ) ).ToArray();

		public virtual IEnumerable<string> FindDirectory( string folder, string pattern = "*", bool recursive = false )
		{
			var found = new List<string>();
			foreach ( var name in Below( folder, Paths.Concat( Folders.Select( f => f + "/" ) ) ) )
				for ( var at = name.IndexOf( '/' ); at > 0; at = recursive ? name.IndexOf( '/', at + 1 ) : -1 )
					if ( Matches( name[..at], pattern ) && !found.Contains( name[..at] ) ) found.Add( name[..at] );
			return found;
		}

		/// <summary>Null when there is no such file.</summary>
		public virtual string ReadAllText( string path ) => Load( path ) is { } bytes ? Encoding.UTF8.GetString( bytes ) : null;
		public virtual Span<byte> ReadAllBytes( string path ) => Load( path ) ?? throw new FileNotFoundException( path );
		public virtual void WriteAllText( string path, string text ) => Save( path, Encoding.UTF8.GetBytes( text ?? "" ) );
		public virtual void WriteAllBytes( string path, byte[] bytes ) => Save( path, bytes.ToArray() );
		public virtual long FileSize( string path ) => Load( path )?.LongLength ?? throw new FileNotFoundException( path );
		public virtual void DeleteFile( string path ) => Remove( path );

		public virtual void DeleteDirectory( string folder, bool recursive = false )
		{
			var inside = Paths.Where( p => p.StartsWith( Under( folder ), StringComparison.Ordinal ) ).ToArray();
			if ( inside.Length > 0 && !recursive ) throw new IOException( $"not empty: {folder}" );
			foreach ( var path in inside ) Remove( path );
			Folders.RemoveWhere( f => f == folder.TrimEnd( '/' ) || f.StartsWith( Under( folder ), StringComparison.Ordinal ) );
		}

		public virtual Stream OpenRead( string path, FileMode mode = FileMode.Open ) =>
			new MemoryStream( Load( path ) ?? throw new FileNotFoundException( path ), false );

		/// <summary>What is written is in the file after a Flush or a Dispose.</summary>
		public virtual Stream OpenWrite( string path, FileMode mode = FileMode.Create )
		{
			var old = Load( path );
			if ( mode == FileMode.CreateNew && old != null ) throw new IOException( $"exists: {path}" );
			var stream = new Writer( bytes => Save( path, bytes ) );
			if ( old != null && mode is FileMode.Append or FileMode.Open or FileMode.OpenOrCreate )
			{
				stream.Write( old, 0, old.Length );
				if ( mode != FileMode.Append ) stream.Position = 0;
			}
			else Save( path, Array.Empty<byte>() );
			return stream;
		}

		public virtual T ReadJson<T>( string path, T fallback = default ) => FileExists( path ) ? JsonSerializer.Deserialize<T>( ReadAllText( path ) ) : fallback;
		public virtual T ReadJsonOrDefault<T>( string path, T fallback = default )
		{
			try { return ReadJson( path, fallback ); }
			catch ( JsonException ) { return fallback; }
		}
		public virtual void WriteJson<T>( string path, T value ) => WriteAllText( path, JsonSerializer.Serialize( value ) );

		private static string Under( string folder ) => folder.TrimEnd( '/' ) is { Length: > 0 } f && f != "." ? f + "/" : "";
		private static IEnumerable<string> Below( string folder, IEnumerable<string> paths )
		{
			var under = Under( folder.TrimStart( '/' ) );
			return paths.Where( p => p.Length > under.Length && p.StartsWith( under, StringComparison.Ordinal ) ).Select( p => p[under.Length..] );
		}
		private static bool Matches( string name, string pattern ) =>
			pattern is null or "" or "*" || FileSystemName.MatchesSimpleExpression( pattern, name.AsSpan( name.LastIndexOf( '/' ) + 1 ) );

		private sealed class Writer( Action<byte[]> commit ) : MemoryStream
		{
			private bool closed;
			public override void Flush() { base.Flush(); if ( !closed ) commit( ToArray() ); }
			protected override void Dispose( bool disposing )
			{
				if ( !closed ) commit( ToArray() );
				closed = true;
				base.Dispose( disposing );
			}
		}
	}

	/// <summary>Files in memory as text: Files["drn_x.json"] = "{}".</summary>
	public class TextFiles : StandinFiles
	{
		public Dictionary<string, string> Files { get; } = new( StringComparer.Ordinal );
		protected override IEnumerable<string> Paths => Files.Keys;
		protected override byte[] Load( string path ) => Files.TryGetValue( path, out var text ) ? Encoding.UTF8.GetBytes( text ?? "" ) : null;
		protected override void Save( string path, byte[] bytes ) => Files[path] = Encoding.UTF8.GetString( bytes );
		protected override bool Remove( string path ) => Files.Remove( path );
		public override bool FileExists( string path ) => Files.ContainsKey( path );
		public override string ReadAllText( string path ) => Files.GetValueOrDefault( path );
		public override void WriteAllText( string path, string text ) => Files[path] = text;
	}

	/// <summary>Files in memory as bytes.</summary>
	public class ByteFiles : StandinFiles
	{
		public Dictionary<string, byte[]> Files { get; } = new( StringComparer.Ordinal );
		protected override IEnumerable<string> Paths => Files.Keys;
		protected override byte[] Load( string path ) => Files.GetValueOrDefault( path );
		protected override void Save( string path, byte[] bytes ) => Files[path] = bytes;
		protected override bool Remove( string path ) => Files.Remove( path );
		public override bool FileExists( string path ) => Files.ContainsKey( path );
	}

	/// <summary>A real folder, for checks of what survives a restart.</summary>
	public class DiskFiles( string root ) : StandinFiles
	{
		public string Root => root;
		public string At( string path ) => Path.Combine( root, path );
		protected override IEnumerable<string> Paths => Directory.Exists( root )
			? Directory.EnumerateFiles( root, "*", SearchOption.AllDirectories ).Select( p => Path.GetRelativePath( root, p ).Replace( '\\', '/' ) )
			: Array.Empty<string>();
		protected override byte[] Load( string path ) => File.Exists( At( path ) ) ? File.ReadAllBytes( At( path ) ) : null;
		protected override void Save( string path, byte[] bytes ) => File.WriteAllBytes( At( path ), bytes );
		protected override bool Remove( string path ) { var there = File.Exists( At( path ) ); if ( there ) File.Delete( At( path ) ); return there; }
		public override bool FileExists( string path ) => File.Exists( At( path ) );
		public override bool DirectoryExists( string path ) => Directory.Exists( At( path ) );
		public override void CreateDirectory( string path ) => Directory.CreateDirectory( At( path ) );
		public override Stream OpenWrite( string path, FileMode mode = FileMode.Create ) => new FileStream( At( path ), mode, mode == FileMode.Append ? FileAccess.Write : FileAccess.ReadWrite );
		public override void DeleteDirectory( string folder, bool recursive = false ) => Directory.Delete( At( folder ), recursive );
	}
}
