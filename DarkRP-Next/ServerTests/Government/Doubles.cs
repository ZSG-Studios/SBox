// Engine stand-in for Government policy and permit storage.
public static class FileSystem
{
	public static DataFiles Data { get; internal set; } = new();
}

public sealed class DataFiles
{
	public readonly Dictionary<string, string> Files = new();
	public readonly List<string> Reads = new();
	private readonly HashSet<string> directories = new();

	public bool FileExists( string path ) => Files.ContainsKey( path );
	public string ReadAllText( string path )
	{
		Reads.Add( path );
		return Files[path];
	}

	public bool DirectoryExists( string path ) => directories.Contains( path );
	public void CreateDirectory( string path ) => directories.Add( path );

	public void WriteAllText( string path, string text )
	{
		var separator = path.LastIndexOf( '/' );
		if ( separator >= 0 && !DirectoryExists( path[..separator] ) )
			throw new DirectoryNotFoundException( path );
		Files[path] = text;
	}
}
