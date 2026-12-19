using System.Text;

namespace DarkRPNext;

internal sealed class LocalStore : ProfileJournal
{
	protected override IEnumerable<string> PropertyAccountDirectories() =>
		FileSystem.Data.FindDirectory( "drn_profiles", "*", false );

	protected override IEnumerable<string> Files( string directory ) => FileSystem.Data.FindFile( directory, "*.json", false );

	// ProfileJournal serializes access to this writer. Reuse only scratch space,
	// never row contents. Leave room for a full second read after a short read.
	private const int ReadSize = 4096;
	private readonly byte[] buffer = new byte[ReadSize * 2];

	protected override string Read( string path )
	{
		var data = FileSystem.Data;
		if ( !data.FileExists( path ) ) return null;
		using var stream = data.OpenRead( path );
		if ( stream.CanSeek )
		{
			var used = 0;
			while ( used < ReadSize )
			{
				var count = stream.Read( buffer, used, ReadSize );
				if ( count == 0 )
				{
					if ( used > 0 )
						return Encoding.UTF8.GetString( buffer, 0, used );
					break;
				}
				// BOMs and other prefixes already require the standard reader.
				if ( used == 0 && buffer[0] != (byte)'{' ) break;
				used += count;
			}
			stream.Position = 0;
		}

		// Match FileSystem.Data.ReadAllText for BOMs, large or non-seekable rows.
		using var reader = new System.IO.StreamReader( stream, Encoding.UTF8, true );
		return reader.ReadToEnd();
	}

	protected override void Create( string path, byte[] contents )
	{
		// One writer per installation (H1-08): never write money or items while another server holds the data folder.
		if ( !DrnWriterLock.TryHold( out var refusal ) ) throw new InvalidOperationException( refusal );
		using var stream = FileSystem.Data.OpenWrite( path, System.IO.FileMode.CreateNew );
		stream.Write( contents, 0, contents.Length );
		stream.Flush();
	}
}
