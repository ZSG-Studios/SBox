#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

// Client statics that hold a pawn, a manager or panels let go when a game scene goes, so it can be collected. Each
// binds again on its next use. In one file of its own, so the offline suites that compile those classes need no engine
// type.
internal sealed class DrnSceneCleanup : GameObjectSystem
{
	public DrnSceneCleanup( Scene scene ) : base( scene ) { }

	public override void Dispose()
	{
		// An editor scene or prefab preview closing during play must not empty the live pages.
		if ( !Scene.IsEditor )
		{
			DrnInventoryBrowser.Reset();
			DrnItemDrops.ForgetScene();
			DrnTenancyClient.Forget();
			DrnHudChoices.ForgetScene();
			DrnSandboxTheme.Forget();
			DrnKeyCapture.End();
			DrnWireLinks.Cancel();
			DrnNotices.ForgetScene();
			DrnCityPage.ForgetScene();
			DrnJobsPage.ForgetScene();
			DrnAppearanceCard.ForgetScene();
			DrnReportsPage.ForgetScene();
			DrnReportLink.ForgetScene();
			DrnStaffLogsLink.ForgetScene();
		}
		base.Dispose();
	}
}
#endif
