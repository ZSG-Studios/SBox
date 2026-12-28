#if SERVER
using Sandbox;

namespace DarkRPNext;

/// <summary>Dedicated data adapter. Construct only from trusted host code.</summary>
internal sealed class PropertyIntentStore : PropertyIntentJournal
{
	protected override IEnumerable<string> Files() => FileSystem.Data.FindFile( DirectoryName, "*", false );
	protected override byte[] Read( string path ) => FileSystem.Data.ReadAllBytes( path ).ToArray();

	protected override void Create( string path, byte[] bytes )
	{
		using var stream = FileSystem.Data.OpenWrite( path, System.IO.FileMode.CreateNew );
		stream.Write( bytes, 0, bytes.Length );
		stream.Flush();
	}
}
#endif
