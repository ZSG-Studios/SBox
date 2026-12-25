using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>A card's time bar. It sets its own width, so the stack is rebuilt only when the cards change.</summary>
public sealed class DrnNotifyBar : Panel
{
	public DrnNotifyCard Card { get; set; }

	public override void Tick()
	{
		base.Tick();
		if ( Card is not { Seconds: > 0 } card ) return;
		var left = Math.Clamp( (float)((card.Until - RealTime.NowDouble) / card.Seconds), 0f, 1f );
		Style.Width = Length.Percent( left * 100f );
	}
}
