#nullable enable
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// Host-written record of the title journal's tip (option A in Architecture.md, "Property purchase and release").
/// Append-only numbered rows; the newest readable row wins. It catches a title journal that was shortened,
/// rewritten or replaced on its own. It cannot catch the whole data folder restored from an old backup,
/// because this file is restored with it.
/// </summary>
internal abstract class PropertyCheckpoint
{
	protected const string DirectoryName = "drn_property/checkpoint";
	protected abstract IEnumerable<string> Files();
	protected abstract byte[]? Read( string path );
	protected abstract void Create( string path, byte[] bytes );

	internal sealed record Row( int Version, long Index, long Sequence, byte[] Tip, bool Attested );

	private long index;

	/// <summary>The newest readable row, or null when none was ever written. Throws only on storage errors.</summary>
	internal Row? Latest()
	{
		Row? latest = null;
		foreach ( var name in Files().OrderBy( name => name, StringComparer.Ordinal ) )
		{
			if ( !long.TryParse( name.EndsWith( ".json", StringComparison.Ordinal ) ? name[..^5] : "", out var number ) || number <= 0 ) continue;
			index = Math.Max( index, number );
			try
			{
				var bytes = Read( $"{DirectoryName}/{name}" );
				var row = bytes is null ? null : JsonSerializer.Deserialize<Row>( bytes );
				// A torn final write is skipped: the journal then only has to extend the previous checkpoint.
				if ( row is { Version: 1, Tip: not null } && row.Index == number && row.Sequence >= 0
					&& (row.Tip.Length == 32 || (row.Sequence == 0 && row.Tip.Length == 0)) ) latest = row;
			}
			catch ( JsonException ) { }
		}
		return latest;
	}

	/// <summary>Append one checkpoint row. Storage errors throw.</summary>
	internal Row Write( long sequence, byte[] tip, bool attested )
	{
		var row = new Row( 1, checked(index + 1), sequence, tip.ToArray(), attested );
		Create( $"{DirectoryName}/{row.Index:D19}.json", JsonSerializer.SerializeToUtf8Bytes( row ) );
		index = row.Index;
		return row;
	}
}

#if SERVER
internal sealed class LocalPropertyCheckpoint : PropertyCheckpoint
{
	protected override IEnumerable<string> Files() =>
		FileSystem.Data.DirectoryExists( DirectoryName ) ? FileSystem.Data.FindFile( DirectoryName, "*.json", false ) : [];

	protected override byte[]? Read( string path ) =>
		FileSystem.Data.FileExists( path ) ? FileSystem.Data.ReadAllBytes( path ).ToArray() : null;

	protected override void Create( string path, byte[] bytes )
	{
		FileSystem.Data.CreateDirectory( DirectoryName );
		using var stream = FileSystem.Data.OpenWrite( path, System.IO.FileMode.CreateNew );
		stream.Write( bytes, 0, bytes.Length );
		stream.Flush();
	}
}
#endif
