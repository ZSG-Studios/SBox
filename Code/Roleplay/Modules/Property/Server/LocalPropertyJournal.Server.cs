#if SERVER
namespace DarkRPNext;

/// <summary>Server data adapter. Use one writer per installation.</summary>
internal sealed class LocalPropertyJournal( Func<Guid, PropertyActor> resolve ) : PropertyJournal( resolve )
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
