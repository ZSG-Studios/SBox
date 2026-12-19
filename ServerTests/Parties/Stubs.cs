// Stand-in for Sandbox.FileSystem: PartyConfig (Configuration/PartyPolicy.cs) reads darkrp/parties.json through it.
namespace Sandbox
{
	public static class FileSystem { public static Mem Data { get; } = new(); }
	public class Mem
	{
		public Dictionary<string, string> Files = new();
		public bool FileExists( string p ) => Files.ContainsKey( p );
		public string ReadAllText( string p ) => Files[p];
	}
}
