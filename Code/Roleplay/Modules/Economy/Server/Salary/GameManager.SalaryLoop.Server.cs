public sealed partial class GameManager
{
	internal void RunSalaries() => AdvanceSalaries();
}

namespace DarkRPNext
{
	/// <summary>Gives the salary tick its turn every frame, ahead of the pay clock. The tick keeps its own pace and pays
	/// only on a dedicated host whose salary file sets PayAutomatically.</summary>
	internal sealed class DrnSalarySystem : GameObjectSystem
	{
		public DrnSalarySystem( Scene scene ) : base( scene ) =>
			Listen( Stage.FinishUpdate, -1, Pay, "DarkRP Next salaries" );

		private void Pay()
		{
			if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.RunSalaries();
		}
	}
}
