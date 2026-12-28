using System.Reflection;
using System.Text;
using DarkRPNext;

internal sealed partial class SamplerStorage
{
	internal Func<Stream> OpenRow;
	// OnWrite and the Rows fallback serve LayoutStoreChecks (U2-35); LocalStoreChecks sets OpenRow and expects no write.
	internal Func<string, FileMode, Stream> OnWrite;
	public Stream OpenRead( string path ) => OpenRow is { } row ? row() : new MemoryStream( System.Text.Encoding.UTF8.GetBytes( Rows[path] ), false );
	public Stream OpenWrite( string path, FileMode mode ) => OnWrite is { } write ? write( path, mode ) : throw new InvalidOperationException( "Unexpected write" );
	public IEnumerable<string> FindDirectory( string path, string pattern, bool recursive ) =>
		throw new InvalidOperationException( "Unexpected roster scan" );
}

internal static class LocalStoreChecks
{
	private sealed class Row( byte[] bytes, bool seekable, int chunk ) : MemoryStream( bytes, false )
	{
		internal int Resets, ReadsBeforeRewind;
		internal bool Closed;
		public override bool CanSeek => seekable;
		public override long Position
		{
			get => seekable ? base.Position : throw new NotSupportedException();
			set
			{
				if ( !seekable || value != 0 ) throw new NotSupportedException();
				Resets++;
				base.Position = value;
			}
		}
		public override int Read( byte[] buffer, int offset, int count )
		{
			if ( Resets == 0 ) ReadsBeforeRewind++;
			return base.Read( buffer, offset, Math.Min( chunk, count ) );
		}
		public override int Read( Span<byte> buffer ) => base.Read( buffer[..Math.Min( chunk, buffer.Length )] );
		protected override void Dispose( bool disposing )
		{
			Closed = true;
			base.Dispose( disposing );
		}
	}

	internal static void Run( Action<bool,string> check )
	{
		const string path = "drn_profiles/811/0.json";
		var data = FileSystem.Data;
		// Exercise the sealed adapter directly so the JSON decoder cannot mask a byte or BOM mismatch.
		var read = typeof(LocalStore).GetMethod( "Read", BindingFlags.Instance | BindingFlags.NonPublic )
			.CreateDelegate<Func<string,string>>( new LocalStore() );
		check( read( path ) == null, "missing local row" );
		data.Rows.Add( path, "" );
		try
		{
			void Probe( byte[] bytes, int chunk, bool rewind, string label, bool bom = false )
			{
				foreach ( var seek in new[] { true, false } )
				{
					using var reference = new StreamReader( new Row( bytes, seek, chunk ), Encoding.UTF8, true );
					using var row = new Row( bytes, seek, chunk );
					var opens = 0;
					data.OpenRow = () => { opens++; return row; };
					check( read( path ) == reference.ReadToEnd() && opens == 1 && row.Closed
						&& (!seek || !bom || row.ReadsBeforeRewind == 1)
						&& row.Resets == (seek && rewind ? 1 : 0), $"LocalStore {label}, seekable {seek}" );
				}
			}
			byte[] ObjectRow( int size ) => Encoding.UTF8.GetBytes( "{\"v\":\"" + new string( 'x', size - 8 ) + "\"}" );
			Probe( ObjectRow( 4095 ), 17, false, "short reads below boundary" );
			Probe( ObjectRow( 4096 ), 4096, true, "exact boundary" );
			Probe( ObjectRow( 8193 ), 3000, true, "short reads overshoot probe and rewind" );
			Probe( Encoding.UTF8.GetBytes( "{\"v\":\"é🌊\"}" ), 1, false, "shorter multibyte row after long" );
			Probe( [], 1, true, "empty after reuse" );
			Probe( [123, 34, 255, 34, 125], 2, false, "malformed UTF-8 parity" );
			byte[] fragmented = [.. Encoding.UTF8.GetPreamble(), .. ObjectRow( 1011 )];
			foreach ( var chunk in new[] { 1, 5, 4096 } )
				Probe( fragmented, chunk, true, $"single BOM probe, chunk {chunk}", bom: true );
			foreach ( var encoding in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF32 } )
				Probe( [.. encoding.GetPreamble(), .. encoding.GetBytes( "{\"v\":\"été\"}" )], 5, true, encoding.WebName + " BOM", bom: true );
		}
		finally
		{
			data.OpenRow = null;
			data.Rows.Remove( path );
		}
	}
}
