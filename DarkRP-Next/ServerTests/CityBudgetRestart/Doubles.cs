public enum DrnBusinessRefusal { None, Unavailable }
public sealed record DrnCityBudgetChange( long At );
public static class DrnBusinessWire
{
	public static DrnCityBudgetChange Diff( long at, long mayor, string name, bool reset, int oldTax, IReadOnlyList<(string Target, int PerTick)> oldLines,
		int tax, IReadOnlyList<(string Target, int PerTick)> lines, Func<string, string> naming ) => new( at );
}
public sealed class BudgetRules
{
	public int SalesTaxPercent = 3;
	public IReadOnlyList<(string Target, int PerTick)> DefaultLines = new[] { ("drn.police", 10) };
	public bool ResetOnNewMayor = true;
}
public sealed class BudgetConfig { public BudgetRules Current = new(); }
public static class Log { public static int Warnings; public static void Warning( string s ) => Warnings++; }
public static class FileSystem { public static DataFiles Data; }

public sealed partial class GameManager
{
	private const string CityBudgetRoot = "drn_city_budget";
	private const int CityBudgetLogRows = 20;
	private CityBudgetRecord cityBudgetRecord;
	private readonly List<DrnCityBudgetChange> cityBudgetChanges = new();
	private readonly BudgetConfig cityBudgetConfig = new();
	private static long BusinessUnix => 1000;
	private string BudgetLineName( string target ) => target;
	public void Load() => LoadCityBudget();
	internal CityBudgetRecord Budget => cityBudgetRecord;
	public int Changes => cityBudgetChanges.Count;
}

/// <summary>The part of FileSystem.Data the copied code uses, on a real folder.</summary>
public sealed class DataFiles( string root ) : DrnStandins.DiskFiles( root );
