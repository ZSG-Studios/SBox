namespace Sandbox { public static class FileSystem { public static Mem Data { get; } = new(); } public class Mem : DrnStandins.TextFiles { public override string ReadAllText(string p) => Files[p]; } }
namespace DarkRPNext { internal enum BankPostResult { Unavailable, Refused, Applied, Repeated } }
