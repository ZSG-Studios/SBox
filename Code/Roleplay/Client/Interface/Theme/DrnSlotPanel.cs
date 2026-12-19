using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Base for Theme components that show the caller's markup (ChildContent, Actions, Header, Toolbar).
/// Child content written between the tags is built by the caller and always follows its state. A named
/// fragment (Actions, Header, Toolbar) is built by this panel instead, and the engine never re-sets an
/// unchanged fragment (seen in the editor 2026-12-18: OnParametersSet doesn't run again), so a button or
/// count that appears later never drew. Panels showing a named fragment therefore rebuild ten times a
/// second (<see cref="Refresh"/>, in their BuildHash) and hand nested slot panels <see cref="Builds"/> as
/// their Revision. A caller can still pass a changing <see cref="Revision"/> to rebuild at once.
/// </summary>
public class DrnSlotPanel : DrnThemedPanel
{
	/// <summary>Optional: bump to rebuild the slots at once.</summary>
	[Parameter] public int Revision { get; set; }

	/// <summary>True while this panel shows a named fragment it builds itself.</summary>
	protected virtual bool HasNamedSlots => false;

	/// <summary>Changes ten times a second while <see cref="HasNamedSlots"/> and the panel is visible (hidden
	/// panels and a closed menu cost nothing; showing again rebuilds once). Add it to BuildHash.</summary>
	protected int Refresh => HasNamedSlots && IsVisible ? (int)(RealTime.Now * 10) : 0;

	/// <summary>Counts this panel's builds; pass it on as a nested slot panel's Revision.</summary>
	protected int Builds { get; private set; }

	protected override void OnParametersSet()
	{
		base.OnParametersSet();
		StateHasChanged();
	}

	protected override void OnAfterTreeRender( bool firstTime )
	{
		base.OnAfterTreeRender( firstTime );
		Builds++;
	}
}
