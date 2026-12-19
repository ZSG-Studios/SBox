namespace DarkRPNext.Client;

// DrnBuild and the introduction overlay open only in client builds.
public partial class DrnHelpPage
{
	private void OpenBuildGuide()
	{
#if !SERVER
		buildRefused = !DrnBuild.TryOpen( DrnBuild.Page.Guide );
		StateHasChanged();
#endif
	}

	private void ReplayIntroduction()
	{
#if !SERVER
		introRefused = !DrnIntro.Replay();
		StateHasChanged();
#endif
	}
}
