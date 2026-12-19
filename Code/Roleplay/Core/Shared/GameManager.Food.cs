public sealed partial class GameManager
{
	/// <summary>Compare one unit of each held food at the same fullness.</summary>
	internal static void CompareHeldFood( string first, string second, bool french ) =>
		Current?.RequestHeldFoodComparison( first, second, french );

	[Rpc.Host]
	private void RequestHeldFoodComparison( string first, string second, bool french )
	{
#if SERVER
		ReadHeldFoodComparison( Rpc.Caller, first, second, french );
#endif
	}
}