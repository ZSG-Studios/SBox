// Stand-in for Sandbox.FileSystem: PartyConfig (Configuration/PartyPolicy.cs) reads darkrp/parties.json through it.
namespace Sandbox
{
	public static class FileSystem { public static Mem Data { get; } = new(); }
	public class Mem : DrnStandins.TextFiles
	{
		public override string ReadAllText( string path ) => Files[path];
	}
}
