#if SERVER
using Sandbox;

namespace DarkRPNext;

/// <summary>Dedicated storage only. No startup registration or profile writes.</summary>
internal sealed class PropertyFundsStore : PropertyFundsJournal
{
	protected override bool Available => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu;

	protected override IEnumerable<string> Files() => FileSystem.Data.FindFile( DirectoryName, "*", false );
	protected override byte[] Read( string path ) => FileSystem.Data.ReadAllBytes( path ).ToArray();

	protected override void Create( string path, byte[] bytes )
	{
		if ( !Available ) throw new InvalidOperationException( "Property funding unavailable." );
		using var stream = FileSystem.Data.OpenWrite( path, System.IO.FileMode.CreateNew );
		stream.Write( bytes, 0, bytes.Length );
		stream.Flush();
	}
}
#endif
