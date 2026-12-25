// Stand-ins for what the copied budget members touch outside the files compiled as they are.
using DarkRPNext;

public static class Log { public static void Info( string line ) { } }

namespace DarkRPNext { internal enum BankPostResult { Unavailable, Refused, Applied, Repeated } }

namespace Sandbox
{
public static class FileSystem
{
	public static Disk Data { get; } = new();
	public sealed class Disk : DrnStandins.ByteFiles
	{
		public bool Fail;
		public override bool DirectoryExists( string path ) => true;
		public override string ReadAllText( string path ) => System.Text.Encoding.UTF8.GetString( Files[path] );
		public override Stream OpenWrite( string path, FileMode mode = FileMode.Create ) => Fail ? throw new IOException( "disk full" ) : base.OpenWrite( path, mode );
	}
}

}

internal static partial class Businesses { internal static GameManager Host; }

public sealed partial class GameManager
{
	internal sealed record Account( string DisplayName );
	internal sealed class Book
	{
		internal BusinessRecord Get( string id ) => null;
		internal bool IsGovernmentHeaded( BusinessRecord business ) => false;
		internal void Log( string id, DrnBusinessLogKind kind, int amount, long account, string name, string text, long unix ) { }
	}
	internal sealed class Config { internal CityBudgetPolicy Current; }

	internal readonly Config cityBudgetConfig = new();
	private readonly Book businessBook = new();
	private CityBudgetRecord cityBudgetRecord;
	private (int Tax, IReadOnlyList<(string Target, int PerTick)> Lines, bool IsDefault, long Mayor)? cityBudgetSeen;
	internal long CityHead;
	private long BusinessUnix => 1;
	private Account OnlineAccount( long account ) => new( "Mayor" );
	private void AddBudgetChange( DrnCityBudgetChange change ) { }
	private string BudgetLineName( string target ) => target;
	private IEnumerable<(BusinessRecord Business, int Amount)> BudgetTargets( IReadOnlyList<(string Target, int PerTick)> lines ) => [];
	internal DrnBusinessRefusal Set( long mayor, int tax ) => SetCityBudget( mayor, tax, [] );
}
