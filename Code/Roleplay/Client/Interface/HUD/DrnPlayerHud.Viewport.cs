#if !SERVER
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

public sealed partial class DrnPlayerHud
{
	// Measure the root panel this card is laid out in, never Screen: the root is what decides the
	// layout, including under the editor's rp_dev_viewport window preview.
	partial void MeasureViewport( ref Viewport? viewport )
	{
		var root = Panel.IsValid() ? Panel.FindRootPanel() : null;
		var box = root.IsValid() ? root.Box.Rect : default;
		viewport = new Viewport( box.Width, box.Height, Panel.IsValid() ? Panel.ScaleFromScreen : 0f );
	}
}
#endif
