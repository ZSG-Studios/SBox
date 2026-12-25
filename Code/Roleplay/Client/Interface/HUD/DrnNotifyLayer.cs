#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>The screen-filling root of the notification layer (DrnHudMount mounts DrnNotices in it).</summary>
internal sealed class DrnNotifyLayer : PanelComponent
{
	protected override void OnStart()
	{
		Panel.Style.Width = Length.Percent( 100 );
		Panel.Style.Height = Length.Percent( 100 );
		Panel.Style.PointerEvents = PointerEvents.None;
	}
}
#endif
