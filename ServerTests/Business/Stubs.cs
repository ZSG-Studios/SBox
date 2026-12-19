namespace Sandbox { public static class FileSystem { public static Mem Data { get; } = new(); } public class Mem { public Dictionary<string,string> Files = new(); public bool FileExists(string p) => Files.ContainsKey(p); public string ReadAllText(string p) => Files[p]; } }
namespace DarkRPNext { internal enum BankPostResult { Unavailable, Refused, Applied, Repeated } }
