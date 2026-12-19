// Engine stand-in for GovernmentConfig (GovernmentPolicy.Server.cs), which reads darkrp/government.json.
public static class FileSystem
{
	public static DataFiles Data { get; } = new();
}

public sealed class DataFiles
{
	public readonly Dictionary<string, string> Files = new();
	public bool FileExists( string path ) => Files.ContainsKey( path );
	public string ReadAllText( string path ) => Files[path];
}
