using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnBuildingUtility
{
	private System.Func<bool> gate;
	private System.Func<bool> Gate => gate ??= Current;

	private bool Current() => this.IsValid() && !IsDeleting && IsVisible && SpawnMenuHost.IsOpen
		&& SpawnMenuHost.GetActiveMode() is SpawnMenu && this.Scene == Game.ActiveScene;

	protected override int BuildHash() => Current() ? 1 : 0;

	private void Open( int page )
	{
#if !SERVER
		if ( !Current() || CityOverlay.ActiveOverlay( this.Scene ) != null || CityOverlay.ReportOpen( this.Scene ) ) return;
		Input.ReleaseAction( "spawnmenu" );
		Input.ReleaseAction( "inspectmenu" );
		Input.ReleaseAction( "attack1" );
		Input.ReleaseAction( "attack2" );
		InputFocus.Clear();
		Popup.CloseAll();
		DrnBuild.TryOpen( (DrnBuild.Page)page );
#endif
	}
}
